using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using FleetLink.Desktop;
using Forms = System.Windows.Forms;

namespace FleetLink.Forwarder;

public partial class App : System.Windows.Application
{
    private Mutex? instance;
    private Forms.NotifyIcon? tray;
    private FleetLinkWindow? settings;
    private FleetPanel? fleetPanel;
    private System.Drawing.Icon? trayIcon;
    private bool exiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        instance = new Mutex(true, "Local\\FleetLinkForwarder.Pairing", out var first);
        if (!first)
        {
            System.Windows.MessageBox.Show("FleetLink is already running. Open it from the system tray.");
            Shutdown();
            return;
        }

        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FleetLinkForwarder");
            var gamePassphrases = GameTelemetryPassphrase.Create(() => settings);
            settings = new FleetLinkWindow(path, $"FleetLink Forwarder - {Environment.MachineName}", token => LocalFrames.ReadAsync(gamePassphrases, token),
                embedded: true, showOrderAcknowledgement: false)
            {
                Title = "FleetLink Forwarder",
                Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/FleetLink.ico"))
            };
            MainWindow = settings;
            using var iconStream = GetResourceStream(new Uri("Assets/FleetLink.ico", UriKind.Relative))?.Stream
                ?? throw new InvalidOperationException("FleetLink icon resource is missing.");
            using var sourceIcon = new System.Drawing.Icon(iconStream, System.Windows.Forms.SystemInformation.SmallIconSize);
            trayIcon = (System.Drawing.Icon)sourceIcon.Clone();
            if (e.Args.Contains("--smoke-test", StringComparer.Ordinal))
            {
                settings.Show();
                var panel = GetFleetPanel();
                panel.ContentRendered += async (_, _) => await QuitAsync();
                panel.Show();
                return;
            }
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open FleetLink", null, (_, _) => ShowSettings());
            menu.Items.Add("Open fleet panel", null, (_, _) =>
            {
                var panel = GetFleetPanel();
                panel.Show();
                if (panel.WindowState == WindowState.Minimized) panel.WindowState = WindowState.Normal;
                panel.Activate();
            });
            menu.Items.Add("Quit", null, async (_, _) => await QuitAsync());
            tray = new Forms.NotifyIcon
            {
                Text = "FleetLink Forwarder",
                Icon = trayIcon,
                Visible = true,
                ContextMenuStrip = menu
            };
            tray.DoubleClick += (_, _) => ShowSettings();
            settings.UpdateAvailable += () =>
                tray.ShowBalloonTip(5000, "FleetLink plugin update", "Open FleetLink to install it.", Forms.ToolTipIcon.Info);
            settings.FleetsAvailable += names =>
                tray.ShowBalloonTip(5000, "FleetLink · live fleets", names, Forms.ToolTipIcon.Info);
            ShowSettings();
        }
        catch (Exception error)
        {
            if (!e.Args.Contains("--smoke-test", StringComparer.Ordinal))
                System.Windows.MessageBox.Show(error.Message, "FleetLink startup");
            Shutdown(1);
        }
    }

    private FleetPanel GetFleetPanel()
    {
        if (fleetPanel is not null) return fleetPanel;
        var panel = new FleetPanel(settings!) { Icon = settings!.Icon };
        panel.Closed += (_, _) => fleetPanel = null;
        fleetPanel = panel;
        return panel;
    }

    private void ShowSettings()
    {
        settings?.Show();
        settings?.Activate();
    }

    private async Task QuitAsync()
    {
        if (exiting) return;
        exiting = true;
        try { if (settings is not null) await settings.StopAsync(); }
        finally { Shutdown(); }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (tray is not null)
        {
            tray.Visible = false;
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
        }
        trayIcon?.Dispose();
        instance?.Dispose();
        base.OnExit(e);
    }
}
