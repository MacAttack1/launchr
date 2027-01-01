namespace Nightglass.Core.Input;

/// <summary>
/// Extra buttons of handhelds whose reports are known. These devices send a report many times a second, with the sticks and the
/// motion sensor in it, so <see cref="HidButtonDetector"/> cannot tell a button press from a movement.
/// </summary>
public static class KnownPads
{
    /// <summary>Names for the buttons that an Xbox controller does not have. The button with the maker's sign counts as the guide button.</summary>
    public const string Guide = "pad:guide", Quick = "pad:quick", BackLeft = "pad:y1", BackRight = "pad:y2";
    /// <summary>Two more on the back of a Steam Deck.</summary>
    public const string LowerLeft = "pad:l5", LowerRight = "pad:r5";
    /// <summary>What stands on the second button beside the screen. The Linux programs set it.</summary>
    public static string QuickName { get; set; } = "Legion R";

    // Legion Go S, in both of its controller modes. Byte 0 holds the two buttons beside the screen, byte 2 the two on the back,
    // as the open drivers for it read them (Handheld Daemon, Handheld Companion).
    static readonly (int Byte, int Mask, string Button)[] LegionGoS = [(0, 1, Guide), (0, 2, Quick), (2, 1, BackLeft), (2, 2, BackRight)];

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
