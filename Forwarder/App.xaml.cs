using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using FleetLink.Desktop;
using Forms = System.Windows.Forms;

namespace FleetLink.Forwarder;

public partial class App : System.Windows.Application
{
    private const string UpdatedArgument = "--updated";
    private const string ShowSignal = "Local\\FleetLinkForwarder.Show";
    private const string QuitSignal = "Local\\FleetLinkForwarder.Quit";
    private Mutex? instance;
    private EventWaitHandle? showRequests;
    private EventWaitHandle? quitRequests;
    private readonly List<RegisteredWaitHandle> signalWaits = new();
    private bool balloonIsUpdate;
    private Forms.NotifyIcon? tray;
    private FleetLinkWindow? settings;
    private FleetPanel? fleetPanel;
    private System.Drawing.Icon? trayIcon;
    private TrayStatus? trayStatus;
    private SelfUpdate? updates;
    private ForwarderRelease? release;
    private string? announcedRelease;
    private Forms.ToolStripMenuItem? installUpdate;
    private string settingsPath = "";
    private readonly CancellationTokenSource lifetime = new();
    private bool exiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        instance = new Mutex(true, "Local\\FleetLinkForwarder.Pairing", out var first);
        if (!first)
        {
            // Started by Windows at sign-in while already running: nothing to do. Started by hand:
            // offer to open or quit the running copy, which works even if its tray menu doesn't.
            if (!e.Args.Contains(StartWithWindows.BackgroundArgument, StringComparer.Ordinal)) ControlRunningCopy();
            Shutdown();
            return;
        }
        ListenForSignals();

        try
        {
            settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FleetLinkForwarder");
            var gamePassphrases = GameTelemetryPassphrase.Create(() => settings);
            settings = new FleetLinkWindow(settingsPath, $"FleetLink Forwarder - {Environment.MachineName}", token => LocalFrames.ReadAsync(gamePassphrases, token),
                embedded: true, showOrderAcknowledgement: false)
            {
                Title = $"FleetLink Forwarder · {BuildLabel()}",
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

            updates = new SelfUpdate(settingsPath);
            updates.CleanUp();
            try { StartWithWindows.Repair(); }
            catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
            trayStatus = new TrayStatus(trayIcon);

            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open FleetLink", null, (_, _) => ShowSettings());
            menu.Items.Add("Open fleet panel", null, (_, _) =>
            {
                var panel = GetFleetPanel();
                panel.Show();
                if (panel.WindowState == WindowState.Minimized) panel.WindowState = WindowState.Normal;
                panel.Activate();
            });
            menu.Items.Add(new Forms.ToolStripSeparator());
            var startup = new Forms.ToolStripMenuItem("Start with Windows") { CheckOnClick = true, Checked = StartWithWindows.IsEnabled };
            startup.Click += (_, _) =>
            {
                try { StartWithWindows.Set(startup.Checked); }
                catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException)
                {
                    System.Windows.MessageBox.Show($"Could not change Start with Windows: {error.Message}", "FleetLink Forwarder");
                }
                startup.Checked = StartWithWindows.IsEnabled;
            };
            menu.Items.Add(startup);
            installUpdate = new Forms.ToolStripMenuItem("Install update…", null, async (_, _) => await InstallUpdateAsync()) { Visible = false };
            menu.Items.Add(installUpdate);
            menu.Items.Add("About FleetLink Forwarder", null, (_, _) =>
                System.Windows.MessageBox.Show($"FleetLink Forwarder\nBuild {BuildLabel()}" +
                    (SelfUpdate.Feed is null ? "" : $"\nUpdates from {SelfUpdate.Feed.Host}"), "About FleetLink Forwarder"));
            var advanced = new Forms.ToolStripMenuItem("Advanced");
            advanced.DropDownItems.Add("Remove from this PC…", null, async (_, _) => await RemoveAsync());
            menu.Items.Add(advanced);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Quit", null, async (_, _) => await QuitAsync());
            tray = new Forms.NotifyIcon
            {
                Text = "FleetLink Forwarder",
                Icon = trayIcon,
                Visible = true,
                ContextMenuStrip = menu
            };
            tray.DoubleClick += (_, _) => ShowSettings();
            tray.BalloonTipClicked += async (_, _) =>
            {
                if (balloonIsUpdate) await InstallUpdateAsync();
                else ShowSettings();
            };
            settings.UpdateAvailable += () => ShowBalloon("FleetLink plugin update", "Open FleetLink to install it.");
            settings.FleetsAvailable += names => ShowBalloon("FleetLink · live fleets", names);
            settings.SharingStatusChanged += RefreshTray;
            RefreshTray();
            if (e.Args.Contains(UpdatedArgument, StringComparer.Ordinal))
                ShowBalloon("FleetLink Forwarder updated", $"Now running {SelfUpdate.CurrentVersion}.");
            if (SelfUpdate.Feed is not null) _ = CheckForUpdatesAsync();
            if (!e.Args.Contains(StartWithWindows.BackgroundArgument, StringComparer.Ordinal)) ShowSettings();
        }
        catch (Exception error)
        {
            if (!e.Args.Contains("--smoke-test", StringComparer.Ordinal))
                System.Windows.MessageBox.Show(error.Message, "FleetLink startup");
            Shutdown(1);
        }
    }

    /// <summary>A second launch asks the running copy to open or quit, through named events.</summary>
    private void ListenForSignals()
    {
        showRequests = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignal);
        quitRequests = new EventWaitHandle(false, EventResetMode.AutoReset, QuitSignal);
        signalWaits.Add(ThreadPool.RegisterWaitForSingleObject(showRequests, (_, _) => Dispatcher.InvokeAsync(ShowSettings), null, -1, false));
        signalWaits.Add(ThreadPool.RegisterWaitForSingleObject(quitRequests, (_, _) => Dispatcher.InvokeAsync(async () => await QuitAsync()), null, -1, false));
    }

    private void ControlRunningCopy()
    {
        var choice = System.Windows.MessageBox.Show(
            "FleetLink Forwarder is already running.\n\nYes: open its window\nNo: quit it (stops sharing)\nCancel: leave it running",
            "FleetLink Forwarder", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
        if (choice == MessageBoxResult.Cancel) return;
        bool signalled = EventWaitHandle.TryOpenExisting(choice == MessageBoxResult.Yes ? ShowSignal : QuitSignal, out var signal);
        using (signal) signal?.Set();
        if (choice == MessageBoxResult.Yes)
        {
            if (!signalled) System.Windows.MessageBox.Show("Open FleetLink from its tray icon.", "FleetLink Forwarder");
            return;
        }
        // Give it time to stop sharing cleanly; if it doesn't go, offer to end it.
        using var running = new Mutex(false, "Local\\FleetLinkForwarder.Pairing");
        bool exited = false;
        try { exited = signalled && running.WaitOne(TimeSpan.FromSeconds(15)); }
        catch (AbandonedMutexException) { exited = true; }
        if (exited) { try { running.ReleaseMutex(); } catch (ApplicationException) { } return; }
        var others = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Environment.ProcessPath))
            .Where(process => process.Id != Environment.ProcessId && process.SessionId == Process.GetCurrentProcess().SessionId).ToArray();
        if (others.Length == 0) return;
        if (System.Windows.MessageBox.Show("FleetLink didn't quit. End it now?", "FleetLink Forwarder",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        foreach (var process in others)
        {
            try { process.Kill(); }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            finally { process.Dispose(); }
        }
    }

    private void ShowBalloon(string title, string text, bool update = false)
    {
        if (tray is null) return;
        balloonIsUpdate = update;
        tray.ShowBalloonTip(update ? 8000 : 5000, title, text, Forms.ToolTipIcon.Info);
    }

    /// <summary>Tray icon dot and tooltip follow the sharing state.</summary>
    private void RefreshTray()
    {
        if (tray is null || trayStatus is null || settings is null || exiting) return;
        var state = settings.SharingState;
        tray.Icon = trayStatus.IconFor(state);
        tray.Text = TrayStatus.Tooltip(state, settings.SharingDetails, release?.Version);
    }

    private async Task CheckForUpdatesAsync()
    {
        using var timer = new PeriodicTimer(SelfUpdate.CheckInterval);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(15), lifetime.Token);
            do
            {
                try
                {
                    if (await updates!.CheckAsync(lifetime.Token) is not { } found) continue;
                    release = found;
                    installUpdate!.Text = $"Install update {found.Version}…";
                    installUpdate.Visible = true;
                    RefreshTray();
                    if (announcedRelease != found.Version)
                    {
                        announcedRelease = found.Version;
                        ShowBalloon("FleetLink Forwarder update",
                            $"Version {found.Version} is available. Click here, or right-click the tray icon and choose Install update.", update: true);
                    }
                }
                catch (Exception error) when (error is HttpRequestException or TaskCanceledException or IOException or
                    JsonException or KeyNotFoundException or InvalidOperationException or InvalidDataException)
                {
                    // Keep running this build when a check fails.
                }
            } while (await timer.WaitForNextTickAsync(lifetime.Token));
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    /// <summary>Only ever from the member's click: download, verify, then restart into the new build.</summary>
    private async Task InstallUpdateAsync()
    {
        if (release is not { } found || updates is null || installUpdate is null || exiting) return;
        if (System.Windows.MessageBox.Show(
                $"Download and install FleetLink Forwarder {found.Version}?\n\nIt downloads from {found.Url.Host}, checks the file against its published SHA-256, " +
                "then restarts FleetLink. Sharing resumes after the restart.",
                "Install update", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        installUpdate.Enabled = false;
        installUpdate.Text = "Downloading update…";
        string staged;
        try { staged = await updates.StageAsync(found, lifetime.Token); }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or IOException or
            UnauthorizedAccessException or InvalidDataException)
        {
            installUpdate.Text = $"Install update {found.Version}…";
            installUpdate.Enabled = true;
            System.Windows.MessageBox.Show($"The update could not be downloaded: {error.Message}", "Install update");
            return;
        }

        installUpdate.Text = "Installing update…";
        exiting = true;
        lifetime.Cancel();
        try { if (settings is not null) await settings.StopAsync(); }
        catch (Exception) { /* best effort: the restart follows either way */ }
        bool updated = true;
        try { updates.Apply(staged); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            updated = false;
            System.Windows.MessageBox.Show($"The update could not be installed in {AppContext.BaseDirectory}: {error.Message}\n\n" +
                "FleetLink will restart on the current version. You can download the new version from your fleet's website instead.", "Install update");
        }
        try { instance?.ReleaseMutex(); }
        catch (ApplicationException) { }
        instance?.Dispose();
        instance = null;
        var restart = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        restart.ArgumentList.Add(StartWithWindows.BackgroundArgument);
        if (updated) restart.ArgumentList.Add(UpdatedArgument);
        Process.Start(restart);
        Shutdown();
    }

    private async Task RemoveAsync()
    {
        if (settings is null || exiting) return;
        var server = settings.PairedServiceName;
        if (System.Windows.MessageBox.Show(
                "Remove FleetLink Forwarder from this PC?\n\n" +
                (server is null ? "" : $"• Unpairs this PC from {server}\n") +
                "• Turns off Start with Windows\n• Deletes its settings and its program files, then quits\n\n" +
                "The game telemetry passphrase is kept, because other FleetLink apps use it too.",
                "Remove from this PC", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;

        if (settings.IsPaired)
        {
            ShowSettings();
            await settings.UnpairAsync();
            if (settings.IsPaired && System.Windows.MessageBox.Show(
                    $"This PC could not be unpaired from {server ?? "the server"} (the FleetLink window says why). Remove it anyway?\n\n" +
                    "It will stay listed on the server until you unpair it there.",
                    "Remove from this PC", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        }
        try { StartWithWindows.Set(false); }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
        exiting = true;
        lifetime.Cancel();
        try { await settings.StopAsync(); }
        catch (Exception) { /* removing anyway */ }
        Removal.DeleteAfterExit(settingsPath, updates?.MovedAside() ?? []);
        Shutdown();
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
        lifetime.Cancel();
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
        foreach (var wait in signalWaits) wait.Unregister(null);
        showRequests?.Dispose();
        quitRequests?.Dispose();
        trayStatus?.Dispose();
        trayIcon?.Dispose();
        updates?.Dispose();
        instance?.Dispose();
        lifetime.Dispose();
        base.OnExit(e);
    }
}
