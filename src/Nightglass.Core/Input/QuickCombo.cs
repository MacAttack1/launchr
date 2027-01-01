namespace Nightglass.Core.Input;

/// <summary>
/// On Linux handhelds every controller looks like an Xbox one, which has no second button beside the screen. The system sends
/// that button as Guide and, a moment later, A. This makes one button of the two again, so that it can be given any action.
/// </summary>
/// <param name="forget">Takes back the guide button that was handed on already, without letting it act.</param>
public sealed class QuickCombo(Action<string> down, Action<string> up, Action forget)
{
    bool _guide, _quick, _used;
    public void Down(string button)
    {
        if (button == KnownPads.Guide) (_guide, _used) = (true, false);
        if (button == "pad:a" && _guide && !_quick) { _quick = _used = true; forget(); down(KnownPads.Quick); } else down(button);
    }
    public void Up(string button)
    {
        if (button == "pad:a" && _quick) { _quick = false; up(KnownPads.Quick); return; }
        if (button == KnownPads.Guide) { _guide = false; if (_used) { _used = false; return; } } // it was only half of the other button
        up(button);
    }
    public void Lost() { _guide = _quick = _used = false; forget(); }
}
