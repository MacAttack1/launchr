namespace Nightglass.Launcher.UI;

/// <summary>Turns controller buttons and the left stick into navigation, repeating while a direction is held.</summary>
public sealed class NavRepeater(Action<Nav> send)
{
    static readonly TimeSpan First = TimeSpan.FromMilliseconds(380), Next = TimeSpan.FromMilliseconds(95);
    readonly HashSet<Nav> _pad = [];
    Nav? _stick, _held;
    DateTimeOffset _due;
    /// <summary>LB and RB switch pages when let go, and show all areas when held.</summary>
    static readonly TimeSpan Hold = TimeSpan.FromMilliseconds(420);
    Nav? _shoulder;
    DateTimeOffset? _since;

    static Nav? Map(string b) => b switch
    {
        "pad:up" => Nav.Up, "pad:down" => Nav.Down, "pad:left" => Nav.Left, "pad:right" => Nav.Right, "pad:a" => Nav.Accept, "pad:b" => Nav.Back,
        "pad:x" => Nav.Details, "pad:y" => Nav.Favorite, "pad:lb" => Nav.PreviousTab, "pad:rb" => Nav.NextTab, "pad:start" => Nav.Menu, _ => null
    };
    static bool Direction(Nav n) => n is Nav.Up or Nav.Down or Nav.Left or Nav.Right;

    public void Press(string button) { if (Map(button) is not { } n) return; if (Direction(n)) _pad.Add(n); else if (n is Nav.PreviousTab or Nav.NextTab) (_shoulder, _since) = (n, null); else send(n); }
    public void Release(string button) { if (Map(button) is not { } n) return; _pad.Remove(n); if (_shoulder == n) { _shoulder = null; send(n); } }
    public void Reset() { _pad.Clear(); _stick = _held = _shoulder = null; }

    public void Tick(double x, double y, DateTimeOffset now)
    {
        if (_shoulder is not null && now - (_since ??= now) >= Hold) { _shoulder = null; send(Nav.Areas); }
        // Enter at 0.6 and leave at 0.4, so a stick resting near the edge does not chatter.
        var limit = _stick is null ? 0.6 : 0.4;
        _stick = Math.Max(Math.Abs(x), Math.Abs(y)) < limit ? null : Math.Abs(x) > Math.Abs(y) ? x > 0 ? Nav.Right : Nav.Left : y > 0 ? Nav.Up : Nav.Down;
        Nav? current = _pad.Count > 0 ? _pad.First() : _stick;
        if (current is null) { _held = null; return; }
        if (current != _held) { _held = current; _due = now + First; send(current.Value); }
        else if (now >= _due) { _due = now + Next; send(current.Value); }
    }
}
