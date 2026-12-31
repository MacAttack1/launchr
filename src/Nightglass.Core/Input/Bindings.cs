using Nightglass.Contracts;
namespace Nightglass.Core.Input;

public enum PressKind { Tap, Hold }

/// <summary>
/// Buttons are plain strings so any device fits: "pad:guide", "key:AC", "usage:FF31:0076:5A...".
/// Several buttons in one binding form a chord.
/// </summary>
public sealed record Binding(SystemAction Action, string[] Buttons, PressKind Press = PressKind.Tap);

public sealed record BindingSet(List<Binding> Bindings, int HoldMilliseconds = 700)
{
    /// <summary>
    /// Holding the guide button does nothing on Linux, because going to the desktop ends everything that runs there. The
    /// button with the dots on a Steam Deck, and the second one on a Legion Go S, arrive as guide and A together.
    /// </summary>
    public static BindingSet Default()
    {
        var set = Windows();
        if (!Infrastructure.Machine.Linux) return set;
        set.Bindings.RemoveAll(b => b is { Action: SystemAction.ToggleMode, Press: PressKind.Hold });
        set.Bindings.Insert(1, new(SystemAction.QuickMenu, ["pad:guide", "pad:a"]));
        return set;
    }
    static BindingSet Windows() => new(
    [
        new(SystemAction.QuickMenu, ["pad:guide"]),
        new(SystemAction.ToggleMode, ["pad:guide"], PressKind.Hold),
        new(SystemAction.PowerMenu, ["pad:guide", "pad:start"]),
        new(SystemAction.PerformanceOverlay, ["pad:guide", "pad:y"]),
        // For controllers whose guide button Windows does not report. Held, so games are not disturbed.
        new(SystemAction.QuickMenu, ["pad:back", "pad:start"], PressKind.Hold),
        // Emergency keyboard route. Works in every mode.
        new(SystemAction.ToggleMode, ["key:11", "key:12", "key:10", "key:44"]), // Ctrl+Alt+Shift+D
        new(SystemAction.QuickMenu, ["key:11", "key:12", "key:10", "key:51"]), // Ctrl+Alt+Shift+Q
    ]);
}
