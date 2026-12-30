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
    public static BindingSet Default() => new(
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
