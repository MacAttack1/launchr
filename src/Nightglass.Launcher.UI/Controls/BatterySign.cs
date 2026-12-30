using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Nightglass.Core.Device;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>
/// The battery with its real level. A bolt lies on it while it charges. A device without a battery, or a virtual machine that
/// reports none, shows it with a plug, so that the sign is in the same place on every device.
/// </summary>
public sealed class BatterySign : Control
{
    readonly BatteryInfo? _b;
    /// <summary>For places with a colour of their own.</summary>
    public IBrush? Ink { get; init; }
    static readonly Geometry Bolt = StreamGeometry.Parse("M17.6 3.2L11 12.6H15.4L13.4 20.8L20.6 10.6H16Z"), Plug = StreamGeometry.Parse("M12.2 6.4V9M17.4 6.4V9M10.4 9H19.2V11.2A4.4 4.4 0 0 1 10.4 11.2ZM14.8 15.6V17.8");
    public BatterySign(BatteryInfo? battery, double height = 24) { _b = battery; Height = height; Width = height * 33 / 24; VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center; AutomationProperties.SetName(this, Say(battery)); }

    public static string Say(BatteryInfo? b) => b is null ? T("Plugged in") : b.Charging ? T("{0}%, charging", b.Percent) : b.Remaining is { } r ? T("{0}%, {1} h {2} min left", b.Percent, r.Hours, r.Minutes) : $"{b.Percent}%";

    public override void Render(DrawingContext c)
    {
        var ink = Ink ?? Ui.Brush("Canvas");
        using var _ = c.PushTransform(Matrix.CreateScale(Height / 24, Height / 24));
        c.DrawRectangle(null, new Pen(ink, 2), new Rect(2, 4.5, 26, 15), 4.5, 4.5);
        c.DrawRectangle(ink, null, new Rect(29.6, 9, 2.4, 6), 1.2, 1.2);
        if (_b is null) { c.DrawGeometry(null, new Pen(ink, 1.9, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), Plug); return; }
        var full = Math.Clamp(_b.Percent / 100.0, 0, 1);
        c.DrawRectangle(_b is { Percent: <= 15, Charging: false } ? Ui.Brush("Flare") : _b.Charging && Ink is null ? Ui.Brush("Signal") : ink, null, new Rect(4.8, 7.3, Math.Max(2, 20.4 * full), 9.4), 2, 2);
        if (_b.Charging) c.DrawGeometry(ink, new Pen(Ui.Brush("Deep"), 2.2, lineJoin: PenLineJoin.Round), Bolt);
        if (_b.Charging) c.DrawGeometry(ink, null, Bolt);
    }
}
