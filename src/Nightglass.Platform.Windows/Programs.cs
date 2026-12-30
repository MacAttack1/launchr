using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Nightglass.Contracts;
using Nightglass.Core.Downloads;
namespace Nightglass.Platform.Windows;

/// <summary>Programs that download or install for Nightglass.</summary>
public sealed class Programs(StoreWindows windows, Action<string> log) : IPrograms
{
    [StructLayout(LayoutKind.Sequential)] struct Limits { public long a, b; public uint Flags; public nuint c, d; public uint e; public nuint f; public uint g, h; public ulong i1, i2, i3, i4, i5, i6; public nuint j, k, l, m; }
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern nint CreateJobObject(nint security, string? name);
    [DllImport("kernel32", SetLastError = true)] static extern bool SetInformationJobObject(nint job, int kind, in Limits data, int size);
    [DllImport("kernel32", SetLastError = true)] static extern bool AssignProcessToJobObject(nint job, nint process);

    // Windows ends everything in this job when the launcher ends, even after a crash, so no download goes on unseen.
    static readonly nint Job = Create();
    static nint Create()
    {
        var job = CreateJobObject(0, null);
        var limits = new Limits { Flags = 0x2000 }; // end with the last handle
        return job != 0 && SetInformationJobObject(job, 9, limits, Marshal.SizeOf<Limits>()) ? job : 0;
    }

    public void Start(LaunchSpec launch) => windows.Start(launch);
    public bool AnyRunning(string root) => windows.AnyRunning(root);
    public void Tie(Process process) { if (Job == 0 || !AssignProcessToJobObject(Job, process.Handle)) log($"A helper is not tied to the launcher, error {Marshal.GetLastWin32Error()}"); }

    public async Task<bool> InstallAsync(string exe, string arguments)
    {
        try
        {
            log($"First-time installer: {exe} {arguments}");
            using var p = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
            if (p is null) return false;
            await p.WaitForExitAsync();
            log($"It ended with {p.ExitCode}");
            return true;
        }
        catch (Win32Exception e) { log("It did not run: " + e.Message); return false; }
    }
}
