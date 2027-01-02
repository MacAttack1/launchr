using Nightglass.Contracts;
namespace Nightglass.Core.Input;

/// <summary>
/// Turns raw button up/down events from every device into system actions. Rules: a chord beats a single
/// button, a hold fires once at the threshold, and a tap fires on release so that it can still become a hold.
/// </summary>
public sealed class InputRouter
{
    readonly Lock _gate = new();
    readonly HashSet<string> _down = [];
    readonly HashSet<Binding> _fired = [];
    BindingSet _set;
    DateTimeOffset _lastPress;
    bool _consumed;

    public InputRouter(BindingSet set) => _set = set;
    /// <summary>The device has menu buttons of its own, so View and Menu are left to the games.</summary>
    public bool OwnButtons { get; set; }
    public event Action<SystemAction>? Triggered;
    /// <summary>A button that stands for a key went down or up. The key stays down for as long as the button does.</summary>
    public event Action<string, bool>? KeyMoved;
    readonly Dictionary<string, string> _keys = [];
    void LetGo(Func<string, bool> which) { foreach (var b in _keys.Keys.Where(which).ToList()) if (_keys.Remove(b, out var key)) KeyMoved?.Invoke(key, false); }

    public void Load(BindingSet set) { lock (_gate) { LetGo(_ => true); _set = set; _down.Clear(); _fired.Clear(); _consumed = false; } }

    public void Press(string button, DateTimeOffset now)
    {
        SystemAction? action = null;
        lock (_gate)
        {
            if (!_down.Add(button)) return; // keyboard auto-repeat
            _lastPress = now;
            if (_set.Bindings.FirstOrDefault(b => b is { Action: SystemAction.PressKey, Key: not null, Buttons: [var only] } && only == button) is { } k) { _keys[button] = k.Key!; KeyMoved?.Invoke(k.Key!, true); return; }
            // A multi-button tap chord fires as soon as it is complete.
            if (_set.Bindings.FirstOrDefault(b => b.Press == PressKind.Tap && b.Buttons.Length > 1 && IsExactly(b)) is { } chord)
            {
                _consumed = true;
                action = chord.Action;
            }
        }
        if (action is { } a) Triggered?.Invoke(a);
    }

    public void Release(string button, DateTimeOffset now)
    {
        SystemAction? action = null;
        lock (_gate)
        {
            if (!_down.Contains(button)) return;
            LetGo(b => b == button);
            if (!_consumed && _down.Count == 1)
                action = _set.Bindings.FirstOrDefault(b => b.Press == PressKind.Tap && b.Action != SystemAction.PressKey && b.Buttons is [var only] && only == button)?.Action;
            _down.Remove(button);
            if (_down.Count == 0) { _consumed = false; _fired.Clear(); }
            else _consumed = true; // letting go of part of a chord is not a tap of the rest
        }
        if (action is { } a) Triggered?.Invoke(a);
    }

    /// <summary>Call regularly (about 60 times a second) so holds can fire.</summary>
    public void Tick(DateTimeOffset now)
    {
        SystemAction? action = null;
        lock (_gate)
        {
            if (_consumed || _down.Count == 0 || (now - _lastPress).TotalMilliseconds < _set.HoldMilliseconds) return;
            if (_set.Bindings.FirstOrDefault(b => b.Press == PressKind.Hold && IsExactly(b) && !(OwnButtons && b.Buttons.Length > 1 && b.Buttons.All(BindingSet.ViewAndMenu.Contains))) is { } hold && _fired.Add(hold))
            {
                _consumed = true;
                action = hold.Action;
            }
        }
        if (action is { } a) Triggered?.Invoke(a);
    }

    /// <summary>Forget held buttons, for example when a controller disconnects.</summary>
    public void ReleaseAll(string prefix) { lock (_gate) { LetGo(b => b.StartsWith(prefix, StringComparison.Ordinal)); _down.RemoveWhere(b => b.StartsWith(prefix, StringComparison.Ordinal)); if (_down.Count == 0) _consumed = false; } }

    bool IsExactly(Binding b) => b.Buttons.Length == _down.Count && b.Buttons.All(_down.Contains);
}
