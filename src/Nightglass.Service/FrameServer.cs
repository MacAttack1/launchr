using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Performance;

/// <summary>
/// Tells the performance overlay how long a program's frames take. Windows reports frames only to administrators, so the service
/// runs Intel's PresentMon, and only while an overlay is open. PresentMon listens to Windows' own event log of frames: nothing is
/// loaded into a game. A second helper reads the temperatures. A caller can only name a process id, and only gets frame times
/// and measurements back.
/// </summary>
sealed class FrameServer
{
    const int MostClients = 4;
    readonly Log log;
    readonly FrameCollector _frames = new();
    readonly object _gate = new();
    readonly Helper _monitor, _sensors;
    int _listeners;
    PresentMonReader _reader = new();
    volatile string? _reading;

    public FrameServer(Log log)
    {
        this.log = log;
        // The display is tracked too: without it, PresentMon sees no games that draw with Vulkan or OpenGL. With the older set of
        // measurements each frame is reported at once, also when it never reaches the screen.
        _monitor = new(log, "PresentMon.exe", "--output_stdout --no_console_stats --v1_metrics --no_track_gpu --no_track_input --session_name NightglassFrames --stop_existing_session --exclude dwm.exe",
            line => { if (line.StartsWith("Application,", StringComparison.OrdinalIgnoreCase)) _reader = new(); if (_reader.Read(line) is { } f) _frames.Add(f); }, StopSession);
        _sensors = new(log, "Nightglass.Sensors.exe", "", line => { if (SensorReading.Read(line) is not null) _reading = line; }, () => _reading = null);
    }

    public async Task RunAsync(CancellationToken stop)
    {
        stop.Register(() => { lock (_gate) Halt(); });
        while (!stop.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = Create();
                await pipe.WaitForConnectionAsync(stop);
                _ = ServeAsync(pipe, stop);
            }
            catch (OperationCanceledException) { pipe?.Dispose(); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) // every place is taken, or another program holds the name
            {
                pipe?.Dispose();
                try { await Task.Delay(5000, stop); } catch (OperationCanceledException) { return; }
            }
        }
    }

    static NamedPipeServerStream Create()
    {
        var rules = new PipeSecurity();
        rules.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        rules.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        rules.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(FrameProtocol.Pipe, PipeDirection.InOut, MostClients, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, rules);
    }

    async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken stop)
    {
        lock (_gate) _listeners++;
        using var over = CancellationTokenSource.CreateLinkedTokenSource(stop);
        try
        {
            await using var _ = pipe;
            var (wanted, turn) = (0, 0);
            var asking = Task.Run(async () =>
            {
                var one = new byte[1]; var line = new System.Text.StringBuilder();
                try
                {
                    while (await pipe.ReadAsync(one, over.Token) > 0)
                    {
                        if (one[0] != '\n') { if (line.Length >= 16) break; line.Append((char)one[0]); continue; } // no request is that long
                        if (FrameProtocol.ReadRequest(line.ToString()) is { } pid) Volatile.Write(ref wanted, pid);
                        line.Clear();
                    }
                }
                catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
                over.Cancel();
            });
            while (!over.IsCancellationRequested)
            {
                string? problem;
                lock (_gate) { _monitor.Ensure(); _sensors.Ensure(); problem = _monitor.Problem; }
                await Task.Delay(500, over.Token);
                var pid = Volatile.Read(ref wanted);
                var answer = problem is not null ? "!" + problem + "\n" : FrameProtocol.Answer(pid, pid == 0 ? [] : _frames.Take(pid)) + "\n"; // also when nothing was drawn: the launcher then knows that all is well
                if (turn++ % 2 == 0 && _reading is { } reading) answer += reading + "\n";
                await pipe.WriteAsync(System.Text.Encoding.ASCII.GetBytes(answer), over.Token);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
        catch (Exception e) { log.Error("Frame times", e); }
        finally { over.Cancel(); lock (_gate) if (--_listeners == 0) Halt(); }
    }

    void Halt() { _monitor.Halt(); _sensors.Halt(); }

    /// <summary>A killed PresentMon leaves its listening session open in Windows, so it is closed here.</summary>
    static void StopSession()
    {
        var size = 120 + 2 * 1024 * 2; // EVENT_TRACE_PROPERTIES, then room for two names
        var properties = Marshal.AllocHGlobal(size);
        try
        {
            for (var i = 0; i < size; i += 4) Marshal.WriteInt32(properties, i, 0);
            Marshal.WriteInt32(properties, 0, size); Marshal.WriteInt32(properties, 112, 120 + 2048); Marshal.WriteInt32(properties, 116, 120);
            ControlTrace(0, "NightglassFrames", properties, 1);
        }
        finally { Marshal.FreeHGlobal(properties); }
    }

    [DllImport("advapi32", EntryPoint = "ControlTraceW", CharSet = CharSet.Unicode)] static extern uint ControlTrace(ulong handle, string name, nint properties, uint control);
}
