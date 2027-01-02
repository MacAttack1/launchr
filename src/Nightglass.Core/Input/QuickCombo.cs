namespace Nightglass.Core.Input;

/// <summary>
/// On Linux handhelds every controller looks like an Xbox one, which has no second button beside the screen. The system sends
/// that button as Guide and, a moment later, A. This makes one button of the two again, so that it can be given any action.
/// With <see cref="KnownPads.LegionL"/> it is Legion R. Everywhere else it is the button of the quick menu: the dots on a
/// Steam Deck, or Guide and A on a controller.
/// </summary>
/// <param name="forget">Takes back the guide button that was handed on already, without letting it act.</param>
public sealed class QuickCombo(Action<string> down, Action<string> up, Action forget)
{
    string? _first, _second;
    bool _used;
    static bool First(string button) => button is KnownPads.Guide or KnownPads.LegionL;
    public void Down(string button)
    {
        if (First(button)) (_first, _used) = (button, false);
        if (button == "pad:a" && _first is not null && _second is null) { _used = true; _second = _first == KnownPads.LegionL ? KnownPads.LegionR : KnownPads.LegionL; forget(); down(_second); } else down(button);
    }
    public void Up(string button)
    {
        if (button == "pad:a" && _second is { } s) { _second = null; up(s); return; }
        if (First(button)) { _first = null; if (_used) { _used = false; return; } } // it was only half of the other button
        up(button);
    }
    public void Lost() { _first = _second = null; _used = false; forget(); }
}
