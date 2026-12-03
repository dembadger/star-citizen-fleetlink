using System.IO;
using System.Windows;
using System.Windows.Controls;
using FleetLink.Core;

namespace FleetLink.Desktop;

public partial class MainWindow : Window
{
    private readonly PairingClient client = new();
    private readonly PairingStore store = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FleetLinkForwarder", "pair.dat"));
    private Service? service;
    private PairedMember? member;
    private bool busy;
    private bool closing;
    private CancellationTokenSource? sharingCancellation;
    private Task? sharingTask;
    private string sharingStopReason = "paused";

    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await Run(async () =>
        {
            member = store.Load();
            if (member is null) return;
            Address.Text = member.Service.Server.GetLeftPart(UriPartial.Authority);
            Display();
            await Refresh();
        });
        Closing += StopBeforeClosing;
        Closed += (_, _) => client.Dispose();
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (Environment.GetCommandLineArgs().Contains("--smoke-test", StringComparer.Ordinal))
            Application.Current.Shutdown();
    }

    private async Task Run(Func<Task> work)
    {
        if (busy) return;
        busy = true;
        Form.IsEnabled = false;
        try { await work(); }
        catch (Exception error) { Status.Text = error.Message; }
        finally { Form.IsEnabled = true; busy = false; }
    }

    private void Display()
    {
        var shown = member?.Service ?? service;
        Identity.Text = shown is null ? "" : $"{shown.Name}  ·  {shown.Api.Authority}";
        Address.IsReadOnly = member != null;
        Find.Visibility = member is null ? Visibility.Visible : Visibility.Collapsed;
        Remove.Visibility = member is null ? Visibility.Collapsed : Visibility.Visible;
        PairForm.Visibility = member is null && service != null ? Visibility.Visible : Visibility.Collapsed;
        Instructions.Text = shown?.Instructions ?? "";
        SharingControls.Visibility = member is null ? Visibility.Collapsed : Visibility.Visible;
        if (member != null) Status.Text = $"Saved pairing for {member.UserName}.";
    }

    private void AddressChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded || member != null) return;
        service = null;
        Code.Clear();
        Status.Text = "";
        Display();
    }

    private async Task Refresh()
    {
        var fresh = await client.DiscoverAsync(Address.Text);
        if (member != null && !PairingClient.SameOrigin(fresh.Api, member.Service.Api))
            throw new InvalidDataException("The service API host changed. Unpair the original service before pairing again.");
        if (member != null) member = member with { Service = fresh };
        service = fresh;
        Display();
    }

    private async void Discover(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        Status.Text = "Finding service…";
        service = null;
        Display();
        await Refresh();
        Status.Text = "";
        Code.Focus();
    });

    private async void Pair(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        if (service is null || member != null) return;
        var input = Code.Password;
        Code.Clear();
        PairedMember paired;
        try { paired = await client.PairAsync(service, input, $"FleetLink Forwarder - {Environment.MachineName}"); }
        catch (Exception error)
        {
            service = null;
            Display();
            try { await Refresh(); } catch { /* Find server allows discovery to be retried. */ }
            Status.Text = error.Message;
            return;
        }
        member = paired;
        Display();
        try { store.Save(paired); }
        catch
        {
            Status.Text = "Paired for this session only. Windows could not save the credential. Unpair here or on the website.";
        }
    });

    private async void Unpair(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        if (member is null) return;
        await StopSharingAsync("paused");
        var removed = await client.UnpairAsync(member);
        store.Clear();
        member = null;
        service = null;
        Display();
        Status.Text = removed ? "Unpaired. Find a server to pair again." : "Pairing was revoked. Find the server to pair again.";
    });

    private async void ToggleSharing(object sender, RoutedEventArgs e)
    {
        if (member is null) return;
        if (sharingCancellation is not null)
        {
            await Run(() => StopSharingAsync("paused"));
            return;
        }

        var paired = member;
        var cancellation = new CancellationTokenSource();
        sharingStopReason = "paused";
        sharingCancellation = cancellation;
        Share.Content = "Pause sharing";
        SharingStatus.Text = "Waiting for local game or simulator telemetry…";
        var progress = new Progress<ForwardingState>(state =>
        {
            if (sharingCancellation == cancellation) ShowForwardingState(state);
        });
        var forwarder = new TelemetryForwarder(client);
        sharingTask = Task.Run(() => forwarder.RunAsync(paired, LocalTelemetry.ReadAsync(cancellation.Token),
            progress, () => sharingStopReason, cancellation.Token));
        try { await sharingTask; }
        catch (Exception)
        {
            if (!cancellation.IsCancellationRequested)
                SharingStatus.Text = "Sharing stopped unexpectedly. Start sharing to retry.";
        }
        finally
        {
            sharingCancellation = null;
            sharingTask = null;
            cancellation.Dispose();
            Share.Content = "Start sharing";
        }
    }

    private void ShowForwardingState(ForwardingState state)
    {
        SharingStatus.Text = state switch
        {
            ForwardingState.WaitingForTelemetry => "Waiting for local game or simulator telemetry…",
            ForwardingState.Connecting => "Local telemetry received. Connecting to FleetLink…",
            ForwardingState.Sharing => "Sharing telemetry",
            ForwardingState.AnotherSource => "Another app is sharing for this member. Waiting to retry…",
            ForwardingState.Retrying => "FleetLink connection interrupted. Retrying…",
            ForwardingState.Disabled => "The FleetLink server has disabled frame sharing.",
            ForwardingState.Revoked => "Pairing revoked. Pair this PC again.",
            _ => "Sharing paused"
        };
        if (state != ForwardingState.Revoked) return;
        try
        {
            store.Clear();
            member = null;
            service = null;
            Display();
            Status.Text = "Pairing revoked. Find the server to pair again.";
        }
        catch (IOException)
        {
            Status.Text = "Pairing revoked. Use Unpair this PC to clear the saved pairing.";
        }
        catch (UnauthorizedAccessException)
        {
            Status.Text = "Pairing revoked. Windows could not clear the saved pairing.";
        }
    }

    private async Task StopSharingAsync(string reason)
    {
        if (sharingCancellation is null || sharingTask is null) return;
        sharingStopReason = reason;
        sharingCancellation.Cancel();
        await sharingTask;
        SharingStatus.Text = "Sharing paused";
    }

    private async void StopBeforeClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (closing) return;
        e.Cancel = busy || sharingTask is not null;
        if (busy || sharingTask is null) return;
        try { await StopSharingAsync("quit"); }
        catch (Exception) { /* The forwarding loop has already stopped. */ }
        closing = true;
        Close();
    }
}
