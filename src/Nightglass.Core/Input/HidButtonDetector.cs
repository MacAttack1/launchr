namespace Nightglass.Core.Input;

/// <summary>
/// Turns raw reports from vendor-specific HID devices into button presses without knowing the device.
/// Devices that stream constantly (motion sensors, touchpads) are ignored while they stream.
/// </summary>
public sealed class HidButtonDetector
{
    static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(120);
    readonly Dictionary<string, (DateTimeOffset Last, string? Down)> _devices = [];

    /// <param name="device">Stable device identity, for example "0B05:1ABE:FF31:0076".</param>
    public (string? Released, string? Pressed) OnReport(string device, ReadOnlySpan<byte> report, DateTimeOffset now)
    {
        var (last, down) = _devices.GetValueOrDefault(device);
        // Byte 0 is the report ID. A report with nothing after it means "all buttons up".
        var idle = report.Length < 2 || report[1..].IndexOfAnyExcept((byte)0) < 0;
        var button = idle ? null : $"hid:{device}:{Convert.ToHexString(report[..Math.Min(report.Length, 16)])}";
        var streaming = now - last < Quiet && button is not null && button != down;
        if (streaming) button = null;
        _devices[device] = (now, button);
        return button == down ? (null, null) : (down, button);
    }
}
