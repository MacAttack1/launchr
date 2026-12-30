using System.IO.Pipes;
using System.Text;
using Nightglass.Core.Performance;
namespace Nightglass.Platform.Windows;

/// <summary>Asks Nightglass's service for a program's frame times, for as long as the overlay is open.</summary>
public sealed class FrameFeed(Action<string> log) : IFrameFeed
{
    readonly Lock _gate = new();
    CancellationTokenSource? _open;
    int _wanted;
    public event Action<int, double[]>? Arrived;
    public event Action<SensorReading>? Sensed;
    public FeedState State { get; private set; }

    public void Watch(int processId)
    {
        lock (_gate)
        {
            _wanted = processId;
            if (_open is not null) return;
            _open = new(); State = FeedState.Connecting;
            var ct = _open.Token;
            _ = Task.Run(() => RunAsync(ct));
        }
    }
    public void Stop() { lock (_gate) { _open?.Cancel(); _open = null; } }

    async Task RunAsync(CancellationToken ct)
    {
        var told = false;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeClientStream(".", FrameProtocol.Pipe, PipeAccessRights.ReadWrite, PipeOptions.Asynchronous, System.Security.Principal.TokenImpersonationLevel.Identification, HandleInheritability.None);
                await pipe.ConnectAsync(TimeSpan.FromSeconds(5), ct);
                using var over = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var asking = AskAsync(pipe, over.Token);
                using var reader = new StreamReader(pipe, Encoding.ASCII, leaveOpen: true);
                try
                {
                    while (await reader.ReadLineAsync(over.Token) is { } line)
                    {
                        if (line.StartsWith('!')) { if (State != FeedState.NoCounter) log("Frame times: " + line[1..]); State = FeedState.NoCounter; continue; }
                        if (SensorReading.Read(line) is { } r) { Sensed?.Invoke(r); continue; }
                        if (FrameProtocol.Read(line) is not { } a) continue;
                        State = FeedState.Ready; told = false;
                        if (a.ProcessId == Volatile.Read(ref _wanted) && a.Times.Length > 0) Arrived?.Invoke(a.ProcessId, a.Times);
                    }
                }
                finally { over.Cancel(); await asking; }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { if (!told) log("Frame times are not available: " + e.Message); told = true; }
            State = FeedState.NoService;
            try { await Task.Delay(5000, ct); } catch (OperationCanceledException) { return; }
        }
    }
    async Task AskAsync(NamedPipeClientStream pipe, CancellationToken ct)
    {
        var asked = 0;
        try
        {
            while (true)
            {
                var now = Volatile.Read(ref _wanted);
                if (now != asked && now > 0) { await pipe.WriteAsync(Encoding.ASCII.GetBytes(now + "\n"), ct); asked = now; }
                await Task.Delay(200, ct);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
    }
}
