using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Nightglass.Contracts;
using Nightglass.Core.Downloads;
namespace Nightglass.Platform.Linux;

/// <summary>Starts, finds and ends other programs.</summary>
public static class Processes
{
    [DllImport("libc", SetLastError = true)] static extern int kill(int pid, int signal);
    static readonly int Own = Environment.ProcessId;

    /// <summary>Returns the process, or null for a link that another program opens.</summary>
    public static int? Start(LaunchSpec launch)
    {
        if (launch.Kind == LaunchKind.PackagedApp) throw new NotSupportedException("This kind of program does not exist on Linux");
        ProcessStartInfo info;
        if (launch.Kind == LaunchKind.Uri)
        {
            if (!Uri.TryCreate(launch.Target, UriKind.Absolute, out var uri) || uri.IsFile) throw new ArgumentException("Not a launch link");
            info = uri.Scheme == "steam" ? new("/usr/bin/steam") : new("xdg-open");
            info.ArgumentList.Add(launch.Target);
        }
        else info = new(launch.Target, launch.Arguments);
        info.UseShellExecute = false;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        info.WorkingDirectory = launch.WorkingDirectory is { Length: > 0 } at && Directory.Exists(at) ? at : home;
        if (launch.Variable is { } v && v.IndexOf('=') is > 0 and var i) info.Environment[v[..i]] = v[(i + 1)..];
        foreach (var name in new[] { "DOTNET_ROOT", "NIGHTGLASS_BASIC" }) info.Environment.Remove(name);
        using var p = Process.Start(info);
        return launch.Kind == LaunchKind.Uri ? null : p?.Id;
    }

    public static bool IsAlive(int pid) => Tool.Read($"/proc/{pid}/stat") is { } s && s.LastIndexOf(')') is > 0 and var i && s.AsSpan(i + 1).TrimStart() is [not ('Z' or 'X'), ..];

    static IEnumerable<int> All()
    {
        foreach (var d in Directory.EnumerateDirectories("/proc")) if (int.TryParse(Path.GetFileName(d.AsSpan()), out var id) && id != Own) yield return id;
    }

    /// <summary>
    /// What a process runs. Windows programs run inside Wine, and a game may be wrapped in several helpers, so every
    /// argument that is a path counts as well.
    /// </summary>
    static IEnumerable<string> Paths(int pid)
    {
        string? exe = null;
        try { exe = new FileInfo($"/proc/{pid}/exe").LinkTarget; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (exe is not null) yield return exe.EndsWith(" (deleted)", StringComparison.Ordinal) ? exe[..^10] : exe;
        foreach (var a in Arguments(pid)) if (AsPath(a) is { } path) yield return path;
    }
    static string[] Arguments(int pid) { try { return Encoding.UTF8.GetString(File.ReadAllBytes($"/proc/{pid}/cmdline")).Split('\0'); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; } }
    /// <summary>The number of the game that Steam runs now. A helper of Steam's stays as long as anything of the game does: "reaper SteamLaunch AppId=620 -- ...".</summary>
    public static string? SteamGame() => All().Select(id => SteamGame(Arguments(id))).FirstOrDefault(n => n is not null);
    static string? SteamGame(string[] arguments) => arguments is [var helper, "SteamLaunch", var app, ..] && Path.GetFileName(helper) == "reaper" && app.StartsWith("AppId=", StringComparison.Ordinal) && app[6..] is { Length: > 0 } number ? number : null;
    internal static string? AsPath(string argument)
    {
        if (argument.Length > 3 && argument[1] == ':' && argument[0] is 'Z' or 'z') argument = argument[2..].Replace('\\', '/');
        return argument is ['/', ..] && argument.Length > 1 ? argument : null;
    }

    /// <summary>A folder and everything in it, or one program.</summary>
    public static Func<string, bool> Matcher(string root, bool withoutGames)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (File.Exists(root)) return p => p == root;
        var prefix = root + "/";
        // The home folder of a store may be reached by a link, as Steam's is.
        var real = new DirectoryInfo(root) is { Exists: true } d && d.ResolveLinkTarget(true)?.FullName is { } r ? r + "/" : prefix;
        return p => (p.StartsWith(prefix, StringComparison.Ordinal) || p.StartsWith(real, StringComparison.Ordinal)) && !(withoutGames && p.Contains("/steamapps/", StringComparison.Ordinal));
    }

    /// <param name="withoutGames">Steam keeps games below its own folder, and those are not part of the client.</param>
    public static List<int> Under(string root, bool withoutGames = false)
    {
        var match = Matcher(root, withoutGames);
        var result = new List<int>();
        foreach (var id in All())
        {
            var mine = false;
            foreach (var p in Paths(id))
            {
                // Steam's helper that starts a game names the game's path. That is the game, whatever else the line holds.
                if (withoutGames && p.Contains("/steamapps/", StringComparison.Ordinal)) { mine = false; break; }
                mine |= match(p);
            }
            if (mine && IsAlive(id)) result.Add(id);
        }
        return result;
    }
    public static bool Is(int pid, string root, bool withoutGames) => pid > 0 && Matcher(root, withoutGames) is var m && Paths(pid).Any(m);

    /// <summary>The processes and everything they started.</summary>
    public static HashSet<int> WithChildren(IEnumerable<int> pids)
    {
        var parents = new List<(int Id, int Parent)>();
        foreach (var id in All()) if (Tool.Read($"/proc/{id}/stat") is { } s && s.LastIndexOf(')') is > 0 and var i && s[(i + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 1 } f && int.TryParse(f[1], out var parent)) parents.Add((id, parent));
        var all = new HashSet<int>(pids);
        for (var before = -1; before != all.Count;) { before = all.Count; foreach (var (id, parent) in parents) if (all.Contains(parent)) all.Add(id); }
        return all;
    }
    public static void Signal(IEnumerable<int> pids, bool force) { foreach (var id in pids) if (id > 1 && id != Own) kill(id, force ? 9 : 15); }
}

/// <summary>Programs that download or install for LAUNCHR.</summary>
public sealed class Programs(Action<string> log) : IPrograms
{
    public void Start(LaunchSpec launch) => Processes.Start(launch);
    public bool AnyRunning(string root) => Processes.Under(root, withoutGames: true).Count > 0;
    /// <summary>The session ends what is left of the helpers when the launcher ends.</summary>
    public void Tie(Process process) { }
    public Task<bool> InstallAsync(string exe, string arguments) { log($"Skipped on Linux: {exe}"); return Task.FromResult(true); }
}
