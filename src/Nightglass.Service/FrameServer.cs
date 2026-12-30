using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Performance;

/// <summary>
/// Tells the performance overlay how long a program's frames take. Windows reports frames only to administrators, so the service
/// runs Intel's PresentMon, and only while an overlay is open. PresentMon listens to Windows' own event log of frames: nothing is
/// loaded into a game. A caller can only name a process id and only gets frame times back.
/// </summary>
sealed class FrameServer(Log log)
{
    const int MostClients = 4;
    readonly string _tool = Path.Combine(AppContext.BaseDirectory, "PresentMon.exe");
    readonly FrameCollector _frames = new();
    readonly object _gate = new();
    int _listeners;
    Process? _monitor;
    nint _job;
    DateTime _mayStart;

    public async Task RunAsync(CancellationToken stop)
    {
        if (!File.Exists(_tool)) { log.Error("PresentMon is missing, so the overlay shows no frame rate"); return; }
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
            var wanted = 0;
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
                lock (_gate) Ensure();
                await Task.Delay(500, over.Token);
                var pid = Volatile.Read(ref wanted);
                if (pid != 0) await pipe.WriteAsync(System.Text.Encoding.ASCII.GetBytes(FrameProtocol.Answer(pid, _frames.Take(pid)) + "\n"), over.Token);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
        catch (Exception e) { log.Error("Frame times", e); }
        finally { over.Cancel(); lock (_gate) if (--_listeners == 0) Halt(); }
    }

    void Ensure()
    {
        if (_monitor is { HasExited: false } || DateTime.UtcNow < _mayStart) return;
        if (_monitor is { } old) { log.Error($"PresentMon ended with code {old.ExitCode}"); old.Dispose(); _monitor = null; }
        _mayStart = DateTime.UtcNow.AddSeconds(30); // not again and again when it cannot work here
        var start = new ProcessStartInfo(_tool, "--output_stdout --no_console_stats --no_track_gpu --no_track_input --no_track_display --session_name NightglassFrames --stop_existing_session --exclude dwm.exe")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = AppContext.BaseDirectory };
        var p = new Process { StartInfo = start };
        var reader = new PresentMonReader();
        p.OutputDataReceived += (_, e) => { if (e.Data is { } line && reader.Read(line) is { } f) _frames.Add(f); };
        p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) log.Info("PresentMon: " + e.Data); };
        try { p.Start(); }
        catch (System.ComponentModel.Win32Exception e) { log.Error("PresentMon did not start", e); p.Dispose(); return; }
        // If this service dies, Windows ends PresentMon with it.
        if (_job == 0 && (_job = CreateJobObject(0, null)) != 0)
        {
            var limits = new JOBLIMITS { flags = 0x2000 };
            SetInformationJobObject(_job, 9, ref limits, Marshal.SizeOf<JOBLIMITS>());
        }
        if (_job != 0) AssignProcessToJobObject(_job, p.Handle);
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        _monitor = p;
    }

    void Halt()
    {
        if (_monitor is not { } p) return;
        _monitor = null; _mayStart = default;
        try { p.Kill(); p.WaitForExit(2000); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        p.Dispose();
        StopSession();
    }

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

    [StructLayout(LayoutKind.Sequential)] struct JOBLIMITS { public long perProcess, perJob; public uint flags; public nuint min, max; public uint active; public nuint affinity; public uint priority, scheduling; public ulong a, b, c, d, e, f; public nuint pm, jm, ppm, pjm; }
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern nint CreateJobObject(nint attributes, string? name);
    [DllImport("kernel32")] static extern bool SetInformationJobObject(nint job, int kind, ref JOBLIMITS limits, int size);
    [DllImport("kernel32")] static extern bool AssignProcessToJobObject(nint job, nint process);
    [DllImport("advapi32", EntryPoint = "ControlTraceW", CharSet = CharSet.Unicode)] static extern uint ControlTrace(ulong handle, string name, nint properties, uint control);
}
