using System.Windows;
using FleetLink.Contracts;
using FleetLink.Desktop;

namespace FleetLink.Forwarder;

internal partial class FleetPanel : Window
{
    private readonly FleetLinkWindow settings;
    private bool acknowledging;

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
                Squad = string.IsNullOrWhiteSpace(fleet.SquadName) ? null : $"Squad · {fleet.SquadName}",
                SharingNotice = fleet.SharingRequirementNotice,
                HasNoOrders = fleet.Orders.Count == 0,
                Orders = fleet.Orders.OrderBy(order => ScopePriority(order.Scope)).ThenByDescending(order => order.IssuedAt)
                    .Select(order => new OrderRow(fleet.Id, order)).ToArray(),
                Telemetry = fleet.Telemetry.Count == 0 ? "No fleet telemetry available"
                    : string.Join(Environment.NewLine, fleet.Telemetry.Select(FormatMember)),
            })
            .ToArray();

        Fleets.ItemsSource = fleets;
        EmptyState.Visibility = fleets.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyState.Text = string.IsNullOrWhiteSpace(settings.FleetDiscoveryStatus)
            ? "Join a live fleet in FleetLink to see its orders and shared telemetry."
            : settings.FleetDiscoveryStatus;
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

    private static string FormatMember(FleetMemberTelemetry member)
    {
        var details = new[]
        {
            member.Name.ReplaceLineEndings(" "),
            member.Ship?.ReplaceLineEndings(" "),
            member.Speed is double speed ? $"{speed:0} m/s" : null,
            member.Heading is double heading ? $"{heading:000}°" : null,
            member.Health is double health ? $"HP {health:P0}" : null,
        };

        return string.Join(" · ", details.Where(detail => !string.IsNullOrWhiteSpace(detail)));
    }
}
