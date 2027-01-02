namespace Nightglass.Core.Input;

/// <summary>
/// Extra buttons of handhelds whose reports are known. These devices send a report many times a second, with the sticks and the
/// motion sensor in it, so <see cref="HidButtonDetector"/> cannot tell a button press from a movement.
/// </summary>
public static class KnownPads
{
    /// <summary>
    /// The sign button of an Xbox controller, and the buttons that such a controller does not have. Beside the screen of a Legion Go S, Legion L
    /// is the upper one on the left and Legion R the upper one on the right. Below them are View and Menu, which belong to the games.
    /// </summary>
    public const string Guide = "pad:guide", LegionL = "pad:legion", LegionR = "pad:quick", BackLeft = "pad:y1", BackRight = "pad:y2";
    /// <summary>Two more on the back of a Steam Deck.</summary>
    public const string LowerLeft = "pad:l5", LowerRight = "pad:r5";
    /// <summary>What stands on the button of the quick menu. The Linux programs set it, where other devices have such a button too.</summary>
    public static string QuickName { get; set; } = "Legion L";

    // Legion Go S, in both of its controller modes. Byte 0 holds the two upper buttons beside the screen, byte 2 the two on the back,
    // as the open drivers for it read them (Handheld Daemon, Handheld Companion).
    static readonly (int Byte, int Mask, string Button)[] LegionGoS = [(0, 1, LegionL), (0, 2, LegionR), (2, 1, BackLeft), (2, 2, BackRight)];

    /// <summary>True for the part of the controller that reports its buttons. Another part with the same numbers takes settings, and its answers must not count as buttons.</summary>
    /// <param name="path">The device's name in Windows, in which "MI_" gives the part.</param>
    public static bool Reads(uint vendor, uint product, ushort page, ushort usage, string path) =>
        vendor == 0x1A86 && product is (0xE310 or 0xE311) && (page, usage) == (0xFFA0, 1) && !path.Contains("MI_03", StringComparison.OrdinalIgnoreCase);

    /// <summary>The buttons that are down. Null when this is not a report of the whole controller.</summary>
    /// <param name="report">As Windows gives it: the number of the report first, which is 0 here.</param>
    public static IReadOnlyList<string>? Read(ReadOnlySpan<byte> report)
    {
        if (report.Length == 65) { if (report[0] != 0) return null; report = report[1..]; }
        if (report.Length != 64) return null;
        var down = new List<string>();
        foreach (var (at, mask, button) in LegionGoS) if ((report[at] & mask) != 0) down.Add(button);
        return down;
    }
}

/// <summary>
/// Windows may report the button with the maker's sign a second time, as the guide button of an Xbox controller. On a device whose own
/// buttons are known, the guide button therefore waits a moment, and counts only when it is not one of those, as on a controller that is connected to it.
/// </summary>
public sealed class GuideFilter(Action<string> down, Action<string> up)
{
    const int Wait = 60;
    long? _since; bool _passed;
    long _own = long.MinValue / 2;
    /// <summary>The device's own buttons are known.</summary>
    public bool Active { get; set; }
    /// <summary>One of the device's own two sign buttons is down now. May come from another thread.</summary>
    public void Own(long now) => Interlocked.Exchange(ref _own, now);

    public void Down(string button, long now)
    {
        if (button != KnownPads.Guide || !Active) { if (button == KnownPads.Guide) _passed = true; down(button); return; }
        _since = now;
    }
    public void Up(string button, long now)
    {
        if (button != KnownPads.Guide) { up(button); return; }
        if (_since is { } s && Interlocked.Read(ref _own) < s - Wait) { down(button); up(button); } else if (_passed) up(button);
        _since = null; _passed = false;
    }
    public void Tick(long now)
    {
        if (_since is not { } s || now - s < Wait) return;
        if (Interlocked.Read(ref _own) < s - Wait) { _passed = true; down(KnownPads.Guide); }
        _since = null;
    }
}
