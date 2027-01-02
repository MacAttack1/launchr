namespace Nightglass.Core.Input;

/// <summary>
/// On Linux handhelds every controller looks like an Xbox one, which has no second button beside the screen. The system sends
/// that button as Guide and, a moment later, A. This makes one button of the two again, so that it can be given any action.
/// It is Legion R on a Legion Go S, the dots on a Steam Deck, and Guide and A together on a controller.
/// </summary>
/// <param name="forget">Takes back the guide button that was handed on already, without letting it act.</param>
public sealed class QuickCombo(Action<string> down, Action<string> up, Action forget)
{
    bool _first, _second, _used;
    static bool First(string button) => button is KnownPads.Guide or KnownPads.LegionL;
    public void Down(string button)
    {
        if (First(button)) (_first, _used) = (true, false);
        if (button == "pad:a" && _first && !_second) { _used = _second = true; forget(); down(KnownPads.LegionR); } else down(button);
    }
    public void Up(string button)
    {
        if (button == "pad:a" && _second) { _second = false; up(KnownPads.LegionR); return; }
        if (First(button)) { _first = false; if (_used) { _used = false; return; } } // it was only half of the other button
        up(button);
    }
    public void Lost() { _first = _second = _used = false; forget(); }
}
