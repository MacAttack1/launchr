using System.IO.Compression;
using System.Security.Cryptography;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Core.Updates;

public interface IUpdatePlatform
{
    /// <summary>GitHub's answer, or null when nothing is published where a device can reach it without signing in.</summary>
    Task<string?> GetLatestReleaseAsync(CancellationToken ct);
    Task DownloadAsync(Uri from, string to, long size, Action<double> progress, CancellationToken ct);
    /// <summary>Makes Windows move the file over the other one at the next start, before anything runs.</summary>
    void ReplaceAtRestart(string from, string to);
}

/// <summary>
/// Checks, downloads, verifies and prepares updates. Nothing that is running gets replaced: the new files are moved into
/// place by Windows during the next restart, so a half-finished update cannot take the shell away.
/// </summary>
public sealed class Updater(UpdateFiles files, string installFolder, Version current, IUpdatePlatform platform, TimeProvider clock, Action<string> log)
{
    public static readonly TimeSpan FirstCheck = TimeSpan.FromMinutes(2), Interval = TimeSpan.FromHours(12), Retry = TimeSpan.FromHours(1);
    static readonly string[] Required = ["Nightglass.Session.exe", "Nightglass.Launcher.exe", "Nightglass.Service.exe", "Nightglass.Setup.exe"];
    DateTimeOffset _due = clock.GetUtcNow() + FirstCheck;

    /// <summary>Called at start: notes a finished update and clears what is left of it.</summary>
    /// <param name="windowsStarted">When Windows last really started. Closing the device with fast startup does not count.</param>
    public void Settle(DateTimeOffset windowsStarted)
    {
        var status = files.Status;
        if (status.State is UpdateState.Ready && status.Version == current.ToString()) { log($"Updated to {current}"); files.Status = new(UpdateState.UpToDate, current.ToString(), status.Notes, status.Checked); }
        else if (status.State is UpdateState.Ready && status.Checked < windowsStarted)
        {
            log($"{status.Version} was not installed by the restart"); // try again from the start instead of waiting for ever
            files.Status = new(UpdateState.Failed, Checked: status.Checked, Message: "other");
        }
        else if (status.State is UpdateState.Checking or UpdateState.Downloading) files.Status = new(UpdateState.NotChecked);
        if (files.Status.State != UpdateState.Ready && Directory.Exists(files.Folder))
            foreach (var d in Directory.EnumerateDirectories(files.Folder, "new-*")) Directory.Delete(d, true);
    }

    public async Task TickAsync(CancellationToken ct)
    {
        var asked = files.CheckRequested;
        if (asked) files.ClearRequest();
        if (!asked && (!files.Automatic || clock.GetUtcNow() < _due)) return;
        _due = clock.GetUtcNow() + Interval;
        if (files.Status is { State: UpdateState.Ready } ready && ready.Version != current.ToString()) return; // waits for the restart
        try { await CheckAsync(ct); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _due = clock.GetUtcNow() + Retry;
            log("Update: " + e);
            files.Status = new(UpdateState.Failed, Checked: clock.GetUtcNow(), Message: e is HttpRequestException ? "offline" : e is InvalidDataException ? "damaged" : "other");
        }
    }

    async Task CheckAsync(CancellationToken ct)
    {
        files.Status = new(UpdateState.Checking);
        if (await platform.GetLatestReleaseAsync(ct) is not { } answer) { files.Status = new(UpdateState.Unavailable, Checked: clock.GetUtcNow()); return; }
        if (Release.Read(answer, current) is not { } release) { files.Status = new(UpdateState.UpToDate, current.ToString(), Checked: clock.GetUtcNow()); return; }
        log($"Found {release.Version}");
        var status = new UpdateStatus(UpdateState.Downloading, release.Version.ToString(), release.Notes, clock.GetUtcNow());
        files.Status = status;
        var staging = Path.Combine(files.Folder, "new-" + release.Version);
        if (Directory.Exists(staging)) Directory.Delete(staging, true);
        Directory.CreateDirectory(staging);
        var zip = Path.Combine(staging, "package.zip");
        var shown = 0.0;
        await platform.DownloadAsync(release.Package, zip, release.Size, p => { if (p - shown < .05) return; shown = p; files.Status = status with { Progress = p }; }, ct);
        using (var stream = File.OpenRead(zip)) if (!release.Matches(stream)) { stream.Close(); Directory.Delete(staging, true); throw new InvalidDataException("The download does not match the published checksum."); }
        ZipFile.ExtractToDirectory(zip, staging); // refuses entries that point outside the folder
        File.Delete(zip);
        var app = Path.Combine(staging, $"{Product.Name}-{release.Version}", "app");
        if (Required.Any(f => !File.Exists(Path.Combine(app, f)))) throw new InvalidDataException("The package is incomplete.");
        KeepPrevious();
        var count = Schedule(app, installFolder, platform.ReplaceAtRestart);
        files.Status = status with { State = UpdateState.Ready, Progress = 1 };
        log($"{release.Version} is ready. {count} files change at the next restart");
    }

    /// <summary>One copy of the running version stays, for "Nightglass.Setup.exe rollback".</summary>
    void KeepPrevious()
    {
        if (Directory.Exists(files.Previous)) Directory.Delete(files.Previous, true);
        foreach (var file in Directory.EnumerateFiles(installFolder, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(files.Previous, Path.GetRelativePath(installFolder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to, true);
        }
    }

    /// <summary>Schedules every file that differs. Unchanged files are left out, which keeps Windows' list short.</summary>
    public static int Schedule(string from, string to, Action<string, string> replaceAtRestart)
    {
        var count = 0;
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            if (File.Exists(target) && Hash(file) == Hash(target)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            replaceAtRestart(file, target);
            count++;
        }
        return count;
    }
    static string Hash(string file) { using var s = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(s)); }
}
