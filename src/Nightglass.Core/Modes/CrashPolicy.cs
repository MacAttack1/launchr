namespace Nightglass.Core.Modes;

/// <summary>Decides whether a launcher that exited unexpectedly is restarted or given up on.</summary>
public sealed class CrashPolicy(TimeProvider time, int maxRestarts = 3, TimeSpan? window = null)
{
    readonly TimeSpan _window = window ?? TimeSpan.FromMinutes(2);
    readonly Queue<DateTimeOffset> _crashes = new();

    /// <summary>Delay before the restart, or null when the caller should fall back to the desktop.</summary>
    public TimeSpan? OnCrash()
    {
        var now = time.GetUtcNow();
        while (_crashes.TryPeek(out var first) && now - first > _window) _crashes.Dequeue();
        _crashes.Enqueue(now);
        if (_crashes.Count > maxRestarts) { _crashes.Clear(); return null; }
        return TimeSpan.FromMilliseconds(250 * Math.Pow(2, _crashes.Count - 1));
    }
}
