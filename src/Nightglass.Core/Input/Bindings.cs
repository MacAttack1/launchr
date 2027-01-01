using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Core.Input;

public enum PressKind { Tap, Hold }

/// <summary>
/// Buttons are plain strings so any device fits: "pad:guide", "key:AC", "usage:FF31:0076:5A...".
/// Several buttons in one binding form a chord.
/// </summary>
/// <param name="Key">For <see cref="SystemAction.PressKey"/>: the Windows key code, in two hexadecimal digits.</param>
public sealed record Binding(SystemAction Action, string[] Buttons, PressKind Press = PressKind.Tap, string? Key = null);

public sealed record BindingSet(List<Binding> Bindings, int HoldMilliseconds = 700, int Version = 1)
{
    const int Newest = 2;
    public static BindingSet Load(string path) => JsonStore.Load(path, Default).Renewed();

    /// <summary>
    /// A set that was saved before the main menu existed gets it on the guide button, which opened the quick menu until then.
    /// Buttons that the user chose for something else keep that.
    /// </summary>
    public BindingSet Renewed()
    {
        if (Version >= Newest) return this;
        var all = Bindings.ToList();
        var guide = all.FindIndex(b => b is { Action: SystemAction.QuickMenu, Press: PressKind.Tap, Buttons: [KnownPads.Guide] });
        if (guide >= 0) all[guide] = all[guide] with { Action = SystemAction.MainMenu };
        foreach (var b in Default().Bindings.Where(b => b.Action is SystemAction.QuickMenu or SystemAction.PressKey && b.Press == PressKind.Tap && b.Buttons[0].StartsWith("pad:", StringComparison.Ordinal)))
            if (!all.Any(o => o.Press == b.Press && o.Buttons.ToHashSet().SetEquals(b.Buttons))) all.Add(b);
        if (Machine.Linux) all.RemoveAll(Together);
        return this with { Bindings = all, Version = Newest };
    }

    /// <summary>
    /// Holding the guide button does nothing on Linux, because going to the desktop ends everything that runs there. And Guide
    /// with A is the second button itself there, see <see cref="QuickCombo"/>.
    /// </summary>
    public static BindingSet Default()
    {
        var set = Usual();
        if (Machine.Linux) set.Bindings.RemoveAll(b => b is { Action: SystemAction.ToggleMode, Press: PressKind.Hold } || Together(b));
        return set;
    }
    static bool Together(Binding b) => b is { Action: SystemAction.QuickMenu, Buttons: [KnownPads.Guide, "pad:a"] };
    static BindingSet Usual() => new(
    [
        new(SystemAction.MainMenu, [KnownPads.Guide]),
        new(SystemAction.QuickMenu, [KnownPads.Quick]),
        new(SystemAction.QuickMenu, [KnownPads.Guide, "pad:a"]), // the same on controllers without a second button
        // No keyboard has these keys any more, so Windows, Steam and games can be told what they do and nothing happens until then.
        new(SystemAction.PressKey, [KnownPads.BackLeft], Key: "7C"), // F13
        new(SystemAction.PressKey, [KnownPads.BackRight], Key: "7D"), // F14
        new(SystemAction.ToggleMode, ["pad:guide"], PressKind.Hold),
        new(SystemAction.PowerMenu, ["pad:guide", "pad:start"]),
        new(SystemAction.PerformanceOverlay, ["pad:guide", "pad:y"]),
        // For controllers whose guide button Windows does not report. Held, so games are not disturbed.
        new(SystemAction.QuickMenu, ["pad:back", "pad:start"], PressKind.Hold),
        // Emergency keyboard route. Works in every mode.
        new(SystemAction.ToggleMode, ["key:11", "key:12", "key:10", "key:44"]), // Ctrl+Alt+Shift+D
        new(SystemAction.QuickMenu, ["key:11", "key:12", "key:10", "key:51"]), // Ctrl+Alt+Shift+Q
    ], Version: Newest);
}
