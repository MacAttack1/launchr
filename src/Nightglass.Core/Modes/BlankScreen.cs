namespace Nightglass.Core.Modes;

/// <summary>Rules for noticing that the launcher runs but the screen stays black, and for avoiding it.</summary>
public static class BlankScreen
{
    /// <summary>The launcher ends with this code to ask for a restart without GPU drawing. It is not a crash.</summary>
    public const int ExitCode = 75;

    /// <summary>Nightglass's background is dark teal, so a screen that is pure black everywhere means nothing was drawn.</summary>
    public static bool IsBlank(IReadOnlyCollection<uint> pixels) => pixels.Count > 0 && pixels.All(p => (p & 0xFFFFFF) == 0);

    static readonly string[] Basic = ["Microsoft Basic", "VirtualBox", "VBox", "VMware SVGA", "Hyper-V", "QXL", "Red Hat VirtIO", "Remote Display"];
    /// <summary>True when no real GPU is present: virtual machines, or a PC whose graphics driver is not installed yet.</summary>
    public static bool NeedsBasicDrawing(IReadOnlyCollection<string> adapters) =>
        adapters.Count > 0 && adapters.All(a => Basic.Any(b => a.Contains(b, StringComparison.OrdinalIgnoreCase)));
}
