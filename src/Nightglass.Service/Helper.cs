using System.Diagnostics;
using System.Runtime.InteropServices;
using Nightglass.Core.Infrastructure;

/// <summary>A program that runs beside the service while somebody needs what it writes. Windows ends it when the service ends.</summary>
sealed class Helper(Log log, string file, string arguments, Action<string> line, Action? stopped = null)
{
    static nint _job;
    readonly string _path = Path.Combine(AppContext.BaseDirectory, file);
    Process? _running;
    DateTime _mayStart;

    /// <summary>Null while all is well, otherwise the reason in a few words.</summary>
    public string? Problem { get; private set; }

    public void Ensure()
    {
        if (_running is { HasExited: false }) { if (DateTime.UtcNow > _mayStart.AddSeconds(-25)) Problem = null; return; } // it has run for five seconds
        if (DateTime.UtcNow < _mayStart) return;
        if (_running is { } old) { Problem = $"{file} ended with code {old.ExitCode}"; log.Error(Problem); old.Dispose(); _running = null; }
        _mayStart = DateTime.UtcNow.AddSeconds(30); // not again and again when it cannot work here
        if (!File.Exists(_path)) { if (Problem is null) log.Error($"{file} is missing"); Problem = $"{file} is missing"; return; }
        var p = new Process { StartInfo = new(_path, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = AppContext.BaseDirectory } };
        p.OutputDataReceived += (_, e) => { if (e.Data is { } text) line(text); };
        p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) log.Info($"{file}: {e.Data}"); };
        try { p.Start(); }
        catch (System.ComponentModel.Win32Exception e) { log.Error($"{file} did not start", e); Problem = $"{file} did not start"; p.Dispose(); return; }
        if (_job == 0 && (_job = CreateJobObject(0, null)) != 0)
        {
            var limits = new JOBLIMITS { flags = 0x2000 };
            SetInformationJobObject(_job, 9, ref limits, Marshal.SizeOf<JOBLIMITS>());
        }
        if (_job != 0) AssignProcessToJobObject(_job, p.Handle);
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        _running = p;
        log.Info($"{file} started");
    }

    public void Halt()
    {
        if (_running is not { } p) return;
        _running = null; _mayStart = default;
        try { p.Kill(); p.WaitForExit(2000); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        p.Dispose();
        stopped?.Invoke();
    }

    [StructLayout(LayoutKind.Sequential)] struct JOBLIMITS { public long perProcess, perJob; public uint flags; public nuint min, max; public uint active; public nuint affinity; public uint priority, scheduling; public ulong a, b, c, d, e, f; public nuint pm, jm, ppm, pjm; }
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern nint CreateJobObject(nint attributes, string? name);
    [DllImport("kernel32")] static extern bool SetInformationJobObject(nint job, int kind, ref JOBLIMITS limits, int size);
    [DllImport("kernel32")] static extern bool AssignProcessToJobObject(nint job, nint process);
}
