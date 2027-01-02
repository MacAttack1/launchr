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
    const int Newest = 4;
    public static BindingSet Load(string path) => JsonStore.Load(path, Default).Renewed();

    /// <summary>
    /// A set that was saved before the main menu existed gets it on the guide button, which opened the quick menu until then.
    /// Version 2 knew Legion L only as the guide button. Version 3 had the two menus the other way round.
    /// Buttons that the user chose for something else keep that.
    /// </summary>
    public BindingSet Renewed()
    {
        if (Version >= Newest) return this;
        var all = Bindings.ToList();
        int At(string button, PressKind press) => all.FindIndex(b => b.Press == press && b.Buttons is [var only] && only == button);
        if (Version == 3)
        {
            var (left, right) = (At(KnownPads.LegionL, PressKind.Tap), At(KnownPads.LegionR, PressKind.Tap));
            if (left < 0 || right < 0 || (all[left].Action, all[right].Action) != (SystemAction.QuickMenu, SystemAction.MainMenu)) return this with { Version = Newest };
            (all[left], all[right]) = (all[left] with { Action = SystemAction.MainMenu }, all[right] with { Action = SystemAction.QuickMenu });
            // Held, the button of the main menu changes the mode.
            if (At(KnownPads.LegionR, PressKind.Hold) is var held and >= 0 && all[held].Action == SystemAction.ToggleMode && At(KnownPads.LegionL, PressKind.Hold) < 0) all[held] = all[held] with { Buttons = [KnownPads.LegionL] };
            return this with { Bindings = all, Version = Newest };
        }
        if (Version == 2)
        {
            foreach (var b in all.Where(b => b.Buttons is [KnownPads.Guide] or [KnownPads.Guide, "pad:start" or "pad:y"]).ToList()) all.Add(b with { Buttons = [KnownPads.LegionL, .. b.Buttons.Skip(1)] });
            return this with { Bindings = all, Version = Newest };
        }
        var guide = all.FindIndex(b => b is { Action: SystemAction.QuickMenu, Press: PressKind.Tap, Buttons: [KnownPads.Guide] });
        if (guide >= 0) all[guide] = all[guide] with { Action = SystemAction.MainMenu };
        foreach (var b in Default().Bindings.Where(b => b.Buttons.Any(k => k is KnownPads.LegionL or KnownPads.LegionR or KnownPads.BackLeft or KnownPads.BackRight) || b is { Action: SystemAction.QuickMenu, Press: PressKind.Tap } && b.Buttons[0] == KnownPads.Guide))
            if (!all.Any(o => o.Press == b.Press && o.Buttons.ToHashSet().SetEquals(b.Buttons))) all.Add(b);
        if (Machine.Linux) all.RemoveAll(Together);
        return this with { Bindings = all, Version = Newest };
    }

    /// <summary>Not used on a device with menu buttons of its own, where these two belong to the games alone.</summary>
    public static readonly string[] ViewAndMenu = ["pad:back", "pad:start"];

    /// <summary>
    /// Holding a button does not go to the desktop on Linux, because that ends everything that runs there. And Guide with A is
    /// the second button itself there, see <see cref="QuickCombo"/>.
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
        new(SystemAction.MainMenu, [KnownPads.LegionL]),
        new(SystemAction.QuickMenu, [KnownPads.LegionR]),
        new(SystemAction.QuickMenu, [KnownPads.Guide, "pad:a"]), // the same on controllers without a second button
        // No keyboard has these keys any more, so Windows, Steam and games can be told what they do and nothing happens until then.
        new(SystemAction.PressKey, [KnownPads.BackLeft], Key: "7C"), // F13
        new(SystemAction.PressKey, [KnownPads.BackRight], Key: "7D"), // F14
        new(SystemAction.ToggleMode, ["pad:guide"], PressKind.Hold),
        new(SystemAction.ToggleMode, [KnownPads.LegionL], PressKind.Hold),
        new(SystemAction.PowerMenu, ["pad:guide", "pad:start"]),
        new(SystemAction.PowerMenu, [KnownPads.LegionL, "pad:start"]),
        new(SystemAction.PerformanceOverlay, [KnownPads.LegionL, "pad:y"]),
        new(SystemAction.PerformanceOverlay, ["pad:guide", "pad:y"]),
        // For controllers whose guide button Windows does not report. Held, so games are not disturbed.
        new(SystemAction.QuickMenu, ViewAndMenu, PressKind.Hold),
        // Emergency keyboard route. Works in every mode.
        new(SystemAction.ToggleMode, ["key:11", "key:12", "key:10", "key:44"]), // Ctrl+Alt+Shift+D
        new(SystemAction.QuickMenu, ["key:11", "key:12", "key:10", "key:51"]), // Ctrl+Alt+Shift+Q
    ], Version: Newest);
}
