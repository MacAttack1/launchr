namespace Nightglass.Core.Modes;

/// <summary>
/// The outermost safety net. If a signed-in user has neither Nightglass nor Explorer for long enough,
/// the user is looking at a black screen and needs a desktop.
/// </summary>
public sealed class WatchdogPolicy(TimeSpan? limit = null)
{
    readonly TimeSpan _limit = limit ?? TimeSpan.FromSeconds(20);
    (int Session, DateTimeOffset Since)? _empty;

    /// <summary>True when Explorer should be started in <paramref name="session"/> now.</summary>
    public bool Observe(int? session, bool sessionHostRunning, bool explorerRunning, DateTimeOffset now)
    {
        if (session is not { } id || sessionHostRunning || explorerRunning) { _empty = null; return false; }
        if (_empty is not { } e || e.Session != id) { _empty = (id, now); return false; }
        if (now - e.Since < _limit) return false;
        _empty = null;
        return true;
    }
}
