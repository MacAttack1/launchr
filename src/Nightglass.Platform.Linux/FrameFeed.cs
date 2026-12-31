using System.Runtime.InteropServices;
using Nightglass.Core.Performance;
namespace Nightglass.Platform.Linux;

/// <summary>
/// Frame times of the game in front. gamescope writes them to a message queue, meant for MangoHud. LAUNCHR's session does
/// not run MangoHud, so that the overlay is the only reader.
/// </summary>
public sealed unsafe class FrameFeed(Action<string> log) : IFrameFeed
{
    [DllImport("libc", SetLastError = true)] static extern int ftok(string path, int id);
    [DllImport("libc", SetLastError = true)] static extern int msgget(int key, int flags);
    [DllImport("libc", SetLastError = true)] static extern nint msgrcv(int queue, void* message, nint size, nint type, int flags);
    volatile int _wanted;
    CancellationTokenSource? _open;
    public event Action<int, double[]>? Arrived;
    public event Action<SensorReading>? Sensed { add { } remove { } } // the sample has all of it here
    public FeedState State { get; private set; }

    public void Watch(int processId)
    {
        _wanted = processId;
        if (_open is not null) return;
        var stop = _open = new();
        new Thread(() => Run(stop.Token)) { IsBackground = true, Name = "Frame times" }.Start();
    }
    public void Stop() { _open?.Cancel(); _open = null; State = FeedState.Connecting; }

    void Run(CancellationToken stop)
    {
        // gamescope asks for the key of a file that is not there, which gives the same number on both sides.
        var queue = Environment.GetEnvironmentVariable("GAMESCOPE_WAYLAND_DISPLAY") is { Length: > 0 } ? msgget(ftok("mangoapp", 65), 0x1B6 | 0x200) : -1;
        if (queue < 0) { State = FeedState.NoCounter; log("No frame times on this window system"); return; }
        State = FeedState.Ready;
        var message = stackalloc byte[1024];
        var times = new List<double>();
        while (msgrcv(queue, message, 1016, 1, 0x800 | 0x1000) >= 0) { } // old ones
        while (!stop.IsCancellationRequested)
        {
            nint n;
            while ((n = msgrcv(queue, message, 1016, 1, 0x800 | 0x1000)) >= 0)
                if (n >= 16 && *(ulong*)(message + 16) is > 0 and < 10_000_000_000 and var time) times.Add(time / 1e6); // after the type, a version and a process
            if (times.Count > 0) { if (_wanted > 0) Arrived?.Invoke(_wanted, [.. times]); times.Clear(); }
            stop.WaitHandle.WaitOne(250);
        }
    }
}
