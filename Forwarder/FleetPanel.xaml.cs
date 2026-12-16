using System.Windows;
using FleetLink.Contracts;
using FleetLink.Desktop;

namespace FleetLink.Forwarder;

internal partial class FleetPanel : Window
{
    private readonly FleetLinkWindow settings;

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
                Order = fleet.Order?.Text ?? "No fleet order",
                OrderStatus = fleet.Order is null ? null
                    : fleet.Order.AcknowledgedAt.HasValue ? "Acknowledged" : "Awaiting acknowledgement",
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
