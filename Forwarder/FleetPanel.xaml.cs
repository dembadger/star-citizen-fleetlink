using System.Windows;
using FleetLink.Contracts;
using FleetLink.Desktop;

namespace FleetLink.Forwarder;

internal partial class FleetPanel : Window
{
    private readonly FleetLinkWindow settings;
    private bool acknowledging;
    private bool changingMembership;

    public FleetPanel(FleetLinkWindow settings)
    {
        InitializeComponent();
        this.settings = settings;
        settings.FleetListChanged += Refresh;
        Refresh();
    }

    protected override void OnClosed(EventArgs e)
    {
        settings.FleetListChanged -= Refresh;
        base.OnClosed(e);
    }

    private void Refresh()
    {
        var fleets = settings.AvailableFleets
            .Where(fleet => fleet.Membership == "joined")
            .Select(fleet => new
            {
                fleet.Name,
                Fleet = fleet,
                Squad = string.IsNullOrWhiteSpace(fleet.SquadName) ? null : $"Squad · {fleet.SquadName}",
                SharingNotice = fleet.SharingRequirementNotice,
                fleet.IsVip,
                HasNoOrders = fleet.Orders.Count == 0,
                Orders = fleet.Orders.OrderBy(order => ScopePriority(order.Scope)).ThenByDescending(order => order.IssuedAt)
                    .Select(order => new OrderRow(fleet.Id, order)).ToArray(),
                SquadReadings = fleet.Telemetry.Where(member => !member.IsVip).Select(member => new MemberRow(member)).ToArray(),
                VipReadings = fleet.Telemetry.Where(member => member.IsVip).Select(member => new MemberRow(member)).ToArray(),
                HasVipReadings = fleet.Telemetry.Any(member => member.IsVip),
                HasNoSquadReadings = fleet.Telemetry.All(member => member.IsVip),
            })
            .ToArray();

        Fleets.ItemsSource = fleets;
        DiscoveryView.Visibility = fleets.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        AvailableFleets.ItemsSource = fleets.Length == 0 ? settings.AvailableFleets : null;
        EmptyState.Text = settings.FleetDiscoveryStatus;
        if (fleets.Length == 0 && settings.AvailableFleets.Count == 0 && string.IsNullOrWhiteSpace(EmptyState.Text))
            EmptyState.Text = "Pair FleetLink to see live fleets.";
        EmptyState.Visibility = string.IsNullOrWhiteSpace(EmptyState.Text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void ChangeMembership(object sender, RoutedEventArgs e)
    {
        if (changingMembership || sender is not System.Windows.Controls.Button button) return;
        var fleet = button.DataContext as DiscoverableFleet ?? button.Tag as DiscoverableFleet;
        if (fleet is null) return;
        changingMembership = true;
        button.IsEnabled = false;
        try { await settings.ChangeFleetMembershipAsync(fleet.Id); }
        finally
        {
            changingMembership = false;
            button.IsEnabled = true;
            Refresh();
        }
    }

    private async void Acknowledge(object sender, RoutedEventArgs e)
    {
        if (acknowledging || sender is not System.Windows.Controls.Button { DataContext: OrderRow row } button) return;
        acknowledging = true;
        button.IsEnabled = false;
        OrderFeedback.Text = "";
        try
        {
            await settings.AcknowledgeFleetOrderAsync(row.FleetId, row.Order.Id);
            if (settings.AvailableFleets.Any(fleet => fleet.Id == row.FleetId &&
                fleet.Orders.Any(order => order.Id == row.Order.Id && order.CanAcknowledge)))
                OrderFeedback.Text = "Could not acknowledge the order. Try again.";
        }
        finally
        {
            acknowledging = false;
            button.IsEnabled = true;
        }
    }

    private static int ScopePriority(string scope) => scope switch
    {
        "fleet" => 0,
        "squad" => 1,
        _ => 2
    };

    private sealed record OrderRow(string FleetId, FleetOrder Order)
    {
        public string Text => Order.Text;
        public bool CanAcknowledge => Order.CanAcknowledge;
        public bool IsAcknowledged => Order.AcknowledgedAt.HasValue;
        public string Label => Order.Scope switch
        {
            "fleet" => "Fleet objective",
            "squad" => "Squad objective",
            _ => "Individual assignment"
        };
        public string Accent => Order.Scope switch
        {
            "fleet" => "#81E2E4",
            "squad" => "#8FC0F4",
            _ => "#A0B8C7"
        };
        public double Size => Order.Scope switch { "fleet" => 19, "squad" => 16, _ => 14 };
        public FontWeight Weight => Order.Scope == "fleet" ? FontWeights.SemiBold : FontWeights.Normal;
    }

    private sealed record MemberRow(FleetMemberTelemetry Member)
    {
        public string Text => Member.Format();
        public bool IsCritical => Member.IsCritical;
    }
}
