using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Platform.Linux;

public sealed class LinuxStoreHost(Action<string> log) : IStoreHost
{
    static readonly string Data = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    /// <summary>Where Steam lives, and where it puts itself at its first start.</summary>
    public static string SteamRoot { get; } = Path.Combine(Data, "Steam");
    public string ProgramData => Path.Combine(Data, Product.Id, "none"); // no store keeps anything there on Linux
    public string LocalAppData => Data;
    public string RoamingAppData => Path.Combine(Data, Product.Id, "none");
    public IReadOnlyList<string> DriveRoots => [.. Drives.Games().Select(d => d.Root)];
    public void Log(string message) => log(message);
    public IReadOnlyList<string> RegistrySubKeys(string key) => [];
    public string? RegistryValue(string key, string name)
    {
        // Steam also notes this in a file, but the running game itself cannot be out of date.
        if (key == @"HKCU\Software\Valve\Steam" && name == "RunningAppID") return Processes.SteamGame();
        if (key != @"HKCU\Software\Valve\Steam" || name != "SteamPath" || !File.Exists("/usr/bin/steam")) return null;
        Directory.CreateDirectory(SteamRoot);
        return SteamRoot;
    }
}

/// <summary>Drives that can take games: the one with the user's files, and memory cards and USB drives.</summary>
public static class Drives
{
    public sealed record Drive(string Root, string? Label, long Free, long Total, bool Removable);
    static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    static List<string> Mounts()
    {
        var all = new List<string>();
        foreach (var line in (Tool.Read("/proc/self/mounts") ?? "").Split('\n'))
            if (line.Split(' ') is [var source, var at, ..] && source.StartsWith("/dev/", StringComparison.Ordinal)) all.Add(at.Replace("\\040", " "));
        return all;
    }
    public static List<Drive> Games()
    {
        var all = new List<Drive>();
        foreach (var (at, removable) in Mounts().Where(m => m.StartsWith("/run/media/", StringComparison.Ordinal) || m.StartsWith("/media/", StringComparison.Ordinal)).Distinct().Select(m => (m, true)).Prepend((Home, false)))
            try { var d = new DriveInfo(at); if (d.IsReady) all.Add(new(at, removable ? Path.GetFileName(at) : null, d.AvailableFreeSpace, d.TotalSize, removable)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // taken out just now
        return all;
    }
    /// <summary>The place where the drive is mounted that holds a path. The user's files count as one drive.</summary>
    public static string? Of(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        path = Path.GetFullPath(path);
        foreach (var d in Games().OrderByDescending(d => d.Root.Length)) if (path == d.Root || path.StartsWith(d.Root + "/", StringComparison.Ordinal)) return d.Root;
        return Path.GetPathRoot(path);
    }
    /// <summary>Makes memory cards and USB sticks readable that were put in while no desktop was running.</summary>
    public static async Task MountAsync(Action<string> log)
    {
        var list = await Tool.RunAsync("lsblk", ["-nrpo", "NAME,TYPE,FSTYPE,MOUNTPOINT,HOTPLUG"]);
        foreach (var line in list.Text.Split('\n'))
            if (line.Split(' ') is [var name, "part" or "disk", { Length: > 0 } kind, "", "1"] && kind is "ext4" or "btrfs" or "exfat" or "vfat" or "ntfs" or "f2fs" or "xfs")
                log($"{name}: {(await Tool.RunAsync("udisksctl", ["mount", "--no-user-interaction", "-b", name], 20) is { Ok: true } a ? a.Text.Trim() : "not mounted")}");
    }
}
