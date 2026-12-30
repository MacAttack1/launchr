using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Nightglass.Contracts;
namespace Nightglass.Platform.Windows;

public static class GameProcesses
{
    /// <summary>Starts a game. Returns its process ID when Windows reports one.</summary>
    public static int? Start(LaunchSpec launch)
    {
        switch (launch.Kind)
        {
            case LaunchKind.PackagedApp:
                var manager = (IApplicationActivationManager)new ApplicationActivationManager();
                Marshal.ThrowExceptionForHR(manager.ActivateApplication(launch.Target, launch.Arguments, 0, out var pid));
                return (int)pid;
            case LaunchKind.Uri:
                if (!Uri.TryCreate(launch.Target, UriKind.Absolute, out var uri) || uri.IsFile) throw new ArgumentException("Not a launch link");
                using (var p = Process.Start(new ProcessStartInfo(launch.Target) { UseShellExecute = true })) return null;
            case var _ when launch.Variable is { } variable:
                // A helper without a window. Its own children, such as the game, still show theirs.
                var helper = new ProcessStartInfo(launch.Target, launch.Arguments) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = launch.WorkingDirectory ?? Path.GetDirectoryName(launch.Target) ?? "" };
                helper.Environment[variable[..variable.IndexOf('=')]] = variable[(variable.IndexOf('=') + 1)..];
                using (var p = Process.Start(helper)) return p?.Id;
            default:
                // Shell execution lets games that need administrator rights show the normal Windows prompt.
                var info = new ProcessStartInfo(launch.Target, launch.Arguments) { UseShellExecute = true, WorkingDirectory = launch.WorkingDirectory ?? Path.GetDirectoryName(launch.Target) ?? "" };
                using (var p = Process.Start(info)) return p?.Id;
        }
    }

    public static bool IsAlive(int pid) { try { using var p = Process.GetProcessById(pid); return !p.HasExited; } catch { return false; } }

    /// <summary>IDs of processes in this session that run from <paramref name="folder"/>.</summary>
    public static List<int> Under(string folder)
    {
        var prefix = StoreWindows.Prefix(folder);
        var session = Process.GetCurrentProcess().SessionId;
        var result = new List<int>();
        foreach (var p in Process.GetProcesses())
            using (p)
                if (p.SessionId == session && ImagePath((uint)p.Id) is { } path && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) result.Add(p.Id);
        return result;
    }

    internal static string? ImagePath(uint pid)
    {
        var handle = Native.OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION, allowed even for elevated games */, false, pid);
        if (handle == 0) return null;
        try { var text = new StringBuilder(1024); uint size = 1024; return Native.QueryFullProcessImageName(handle, 0, text, ref size) ? text.ToString() : null; }
        finally { Native.CloseHandle(handle); }
    }

    /// <summary>Asks the game to close, as Alt+F4 does. <paramref name="force"/> ends it and can lose unsaved progress.</summary>
    public static void Stop(IReadOnlyCollection<int> pids, bool force)
    {
        if (force)
            foreach (var id in pids) { try { using var p = Process.GetProcessById(id); p.Kill(); } catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } }
        else
            Native.EnumWindows((h, _) => { Native.GetWindowThreadProcessId(h, out var pid); if (Native.IsWindowVisible(h) && pids.Contains((int)pid)) Native.PostMessage(h, Native.WM_CLOSE, 0, 0); return true; }, 0);
    }

    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IApplicationActivationManager { [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string? args, int options, out uint pid); }
    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")] class ApplicationActivationManager;
}
