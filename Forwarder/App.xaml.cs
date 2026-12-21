using System.IO;
using System.Reflection;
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
    private System.Drawing.Icon? offlineIcon;
    private System.Drawing.Icon? errorIcon;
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
            UserData.Migrate();
            var path = UserData.DirectoryPath;
            var gamePassphrases = GameTelemetryPassphrase.Create(() => settings);
            settings = new FleetLinkWindow(path, $"FleetLink Forwarder - {Environment.MachineName}", token => LocalFrames.ReadAsync(gamePassphrases, token),
                embedded: true, showOrderAcknowledgement: false)
            {
                Title = $"Blip by SettWorx · {BuildLabel()}",
                Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/FleetLink.ico"))
            };
            MainWindow = settings;
            settings.EnableTelemetryPassphraseRetry(gamePassphrases.RetryPrompt);
            trayIcon = LoadTrayIcon("FleetLink.ico");
            if (e.Args.Contains("--smoke-test", StringComparer.Ordinal))
            {
                settings.Show();
                var panel = GetFleetPanel();
                panel.ContentRendered += async (_, _) => await QuitAsync();
                panel.Show();
                return;
            }
            offlineIcon = LoadTrayIcon("FleetLink-Offline.ico");
            errorIcon = LoadTrayIcon("FleetLink-Error.ico");
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open Blip", null, (_, _) => ShowSettings());
            menu.Items.Add("About Blip", null, (_, _) =>
                System.Windows.MessageBox.Show($"Blip by SettWorx\nBuild {BuildLabel()}", "About Blip"));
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
                Text = "Blip",
                Icon = trayIcon,
                Visible = true,
                ContextMenuStrip = menu
            };
            tray.DoubleClick += (_, _) => ShowSettings();
            settings.SharingStatusChanged += RefreshTrayStatus;
            RefreshTrayStatus();
            settings.UpdateAvailable += () =>
                tray.ShowBalloonTip(5000, "FleetLink plugin update", "Open Blip to install it.", Forms.ToolTipIcon.Info);
            settings.FleetsAvailable += names =>
                tray.ShowBalloonTip(5000, "FleetLink · live fleets", names, Forms.ToolTipIcon.Info);
            InitializeUpdates(menu);
            ShowSettings();
        }
        catch (Exception error)
        {
            if (!e.Args.Contains("--smoke-test", StringComparer.Ordinal))
                System.Windows.MessageBox.Show(error.Message, "Blip startup");
            Shutdown(1);
        }
    }

    private static System.Drawing.Icon LoadTrayIcon(string name)
    {
        using var stream = GetResourceStream(new Uri($"Assets/{name}", UriKind.Relative))?.Stream
            ?? throw new InvalidOperationException($"Blip icon {name} is missing.");
        using var icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
        return (System.Drawing.Icon)icon.Clone();
    }

    private void RefreshTrayStatus()
    {
        if (exiting || tray is null || settings is null) return;
        var (icon, label) = settings.SharingState switch
        {
            HostSharingState.Sharing => (trayIcon, "sharing"),
            HostSharingState.Attention => (errorIcon, "sharing needs attention"),
            _ => (offlineIcon, "telemetry disconnected")
        };
        tray.Icon = icon;
        tray.Text = $"Blip · {label}";
    }

    private static string BuildLabel()
    {
        var assembly = typeof(App).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString() ?? "unknown";
        var build = version.Split('+', 2);
        return build.Length == 2 && build[1].Length >= 8 ? $"{build[0]} ({build[1][..8]})" : version;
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
        updateLifetime.Cancel();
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
        offlineIcon?.Dispose();
        errorIcon?.Dispose();
        updateLifetime.Dispose();
        instance?.Dispose();
        base.OnExit(e);
    }
}
