namespace Nightglass.Core.Library;

/// <summary>
/// Decides when a game has started and ended. Stores start games through helper processes that exit early,
/// so what counts is whether any process runs from the game's folder.
/// </summary>
public sealed class GameSessionTracker(DateTimeOffset launchedAt, TimeSpan? startLimit = null, TimeSpan? exitGrace = null)
{
    readonly TimeSpan _startLimit = startLimit ?? TimeSpan.FromMinutes(3);
    readonly TimeSpan _exitGrace = exitGrace ?? TimeSpan.FromSeconds(6);
    DateTimeOffset? _startedAt, _lastSeen;

    public enum Status { Waiting, Running, Ended, NeverStarted }
    public Status Current { get; private set; } = Status.Waiting;
    public TimeSpan Played => _startedAt is { } s && _lastSeen is { } l ? l - s : TimeSpan.Zero;

    public Status Observe(bool processAlive, DateTimeOffset now)
    {
        if (Current is Status.Ended or Status.NeverStarted) return Current;
        if (processAlive) { _startedAt ??= now; _lastSeen = now; return Current = Status.Running; }
        // The grace period covers games whose own launcher closes before the game appears.
        if (_startedAt is not null) { if (now - _lastSeen > _exitGrace) Current = Status.Ended; }
        else if (now - launchedAt > _startLimit) Current = Status.NeverStarted;
        return Current;
    }
}
