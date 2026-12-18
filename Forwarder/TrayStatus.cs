using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using FleetLink.Desktop;

namespace FleetLink.Forwarder;

/// <summary>
/// The tray icon at a glance: the FleetLink icon with a status dot (green sharing, amber
/// waiting or connecting, red needs a look, none when off), and a tooltip that says why.
/// </summary>
internal sealed class TrayStatus : IDisposable
{
    private readonly Dictionary<HostSharingState, Icon> icons = new();

    public TrayStatus(Icon baseIcon)
    {
        icons[HostSharingState.Off] = (Icon)baseIcon.Clone();
        icons[HostSharingState.Waiting] = WithDot(baseIcon, Color.FromArgb(0xE6, 0xB4, 0x3C));
        icons[HostSharingState.Connecting] = icons[HostSharingState.Waiting];
        icons[HostSharingState.Sharing] = WithDot(baseIcon, Color.FromArgb(0x3D, 0xC9, 0x6B));
        icons[HostSharingState.Attention] = WithDot(baseIcon, Color.FromArgb(0xE5, 0x48, 0x48));
    }

    public Icon IconFor(HostSharingState state) => icons[state];

    public static string Label(HostSharingState state) => state switch
    {
        HostSharingState.Sharing => "Sharing",
        HostSharingState.Waiting => "Waiting for the game",
        HostSharingState.Connecting => "Connecting",
        HostSharingState.Attention => "Needs attention",
        _ => "Not sharing"
    };

    /// <summary>NotifyIcon tooltips are capped at 127 characters.</summary>
    public static string Tooltip(HostSharingState state, string details, string? update)
    {
        var text = $"FleetLink Forwarder · {Label(state)}";
        if (details.Length > 0) text += "\n" + details;
        if (update is not null) text += $"\nUpdate {update} available";
        return text.Length <= 127 ? text : text[..126] + "…";
    }

    private static Icon WithDot(Icon baseIcon, Color color)
    {
        using var bitmap = baseIcon.ToBitmap();
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float size = bitmap.Width * 0.5f;
            var dot = new RectangleF(bitmap.Width - size - 0.5f, bitmap.Height - size - 0.5f, size, size);
            using var fill = new SolidBrush(color);
            using var ring = new Pen(Color.FromArgb(0x10, 0x14, 0x1C), Math.Max(1f, bitmap.Width / 16f));
            graphics.FillEllipse(fill, dot);
            graphics.DrawEllipse(ring, dot);
        }
        IntPtr handle = bitmap.GetHicon();
        try
        {
            using var temporary = Icon.FromHandle(handle);
            return (Icon)temporary.Clone();
        }
        finally { DestroyIcon(handle); }
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    public void Dispose()
    {
        foreach (var icon in icons.Values.Distinct()) icon.Dispose();
        icons.Clear();
    }
}
