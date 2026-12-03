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
        Closing += (_, e) => e.Cancel = busy;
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
        var removed = await client.UnpairAsync(member);
        store.Clear();
        member = null;
        service = null;
        Display();
        Status.Text = removed ? "Unpaired. Find a server to pair again." : "Pairing was revoked. Find the server to pair again.";
    });
}
