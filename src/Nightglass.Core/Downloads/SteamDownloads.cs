using System.Globalization;
using System.Text;
using Nightglass.Contracts;
using Nightglass.Core.Stores;
namespace Nightglass.Core.Downloads;

/// <summary>
/// Lets the Steam client download a game while it stays in the background. Steam has no command for that: its install link
/// always opens a window. So Nightglass writes the small file with which Steam itself notes a game that has to be
/// downloaded (appmanifest_ID.acf), and Steam does the rest with the signed-in account. Steam refuses games that the
/// account does not own. Valve does not document this. An existing file is never changed, and the new one is removed again
/// when Steam does not take it up.
/// </summary>
public sealed class SteamDownloads(SteamStore store, IStoreHost host, IPrograms programs, Func<bool> gameRuns) : IGameDownloader
{
    public string StoreId => "steam";
    public bool CaresForGames => true; // Steam has its own setting for this, and closing it would end the game
    public TimeSpan Beat { get; init; } = TimeSpan.FromSeconds(1);
    /// <summary>How long Steam may take to notice the file while it runs, and after it was started.</summary>
    public (TimeSpan Running, TimeSpan Started) Patience { get; init; } = (TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(150));

    static string Common(string manifest, string folder) => Path.Combine(Path.GetDirectoryName(manifest)!, "common", folder);
    static string Arriving(string manifest, string id) => Path.Combine(Path.GetDirectoryName(manifest)!, "downloading", id);
    string? Existing(string root, string id) => SteamStore.Libraries(host, root).Select(l => Path.Combine(l, "steamapps", $"appmanifest_{id}.acf")).FirstOrDefault(File.Exists);

    void Launch(string root, string arguments) => programs.Start(StoreHelpers.Client(Path.Combine(root, "steam.exe"), arguments) ?? throw new DownloadException(DownloadProblem.NotStarted, "steam.exe is missing"));
    void StartHidden(string root) => Launch(root, "-silent " + SteamStore.NormalWindow);
    async Task<bool> CloseAsync(string root)
    {
        if (!programs.AnyRunning(root)) return true;
        Launch(root, "-shutdown");
        for (var i = 0; i < 45 && programs.AnyRunning(root); i++) await Task.Delay(Beat);
        return !programs.AnyRunning(root);
    }

    public async Task RunAsync(DownloadItem item, Action<DownloadProgress> report, CancellationToken stop)
    {
        if (SteamStore.Root(host) is not { } root || !SteamStore.SignedIn(host, root)) throw new DownloadException(DownloadProblem.SignIn, "Nobody is signed in to Steam");
        if (!uint.TryParse(item.GameId, out _)) throw new DownloadException(DownloadProblem.NotStarted, "Not a Steam number: " + item.GameId);
        try
        {
            var manifest = Existing(root, item.GameId);
            if (manifest is null) manifest = await BeginAsync(root, item, stop);
            else if (!programs.AnyRunning(root)) StartHidden(root);
            item.Note = manifest;
            await FollowAsync(root, manifest, item, report, stop);
        }
        catch (OperationCanceledException) when (!gameRuns())
        {
            // Steam has no command to pause either. Closed, it downloads nothing, and it goes on when it is started again.
            if (!await CloseAsync(root)) host.Log("Steam did not close, so it may go on downloading");
            throw;
        }
    }

    async Task<string> BeginAsync(string root, DownloadItem item, CancellationToken stop)
    {
        var library = Library(root, item.Drive);
        var folder = store.Owned(host, root).FirstOrDefault(a => a.Id == item.GameId)?.Folder;
        if (folder is null || StoreHelpers.Inside(Path.Combine(library, "steamapps", "common"), folder) is null) folder = SafeName(item.Title);
        var manifest = Path.Combine(library, "steamapps", $"appmanifest_{item.GameId}.acf");
        item.Folder = Common(manifest, folder);
        var text = Manifest(item.GameId, item.Title, folder);
        var arrived = Directory.Exists(Arriving(manifest, item.GameId)); // left over from an earlier try, so it proves nothing
        var running = programs.AnyRunning(root);
        Write(manifest, text);
        try
        {
            if (!running) StartHidden(root);
            if (await TakenAsync(running ? Patience.Running : Patience.Started)) return manifest;
            if (running)
            {
                // Steam reads these files for certain only when it starts.
                while (gameRuns()) await Task.Delay(Beat * 5, stop);
                host.Log("Steam is restarted in the background so that it sees the new download");
                if (await CloseAsync(root))
                {
                    if (!File.Exists(manifest)) Write(manifest, text);
                    stop.ThrowIfCancellationRequested();
                    StartHidden(root);
                    if (await TakenAsync(Patience.Started)) return manifest;
                }
            }
        }
        catch (OperationCanceledException) { TakeBack(); throw; }
        TakeBack();
        throw new DownloadException(DownloadProblem.NotStarted, "Steam did not take up the download");

        void TakeBack() { try { if (File.Exists(manifest) && File.ReadAllText(manifest) == text) File.Delete(manifest); } catch (IOException e) { host.Log(e.Message); } }
        async Task<bool> TakenAsync(TimeSpan limit)
        {
            for (var waited = TimeSpan.Zero; waited < limit; waited += Beat)
            {
                await Task.Delay(Beat, stop);
                if (!arrived && Directory.Exists(Arriving(manifest, item.GameId))) return true;
                try { if (File.Exists(manifest) && Read(manifest) is { } now && now.Text("StateFlags") is { } flags && (flags != "1026" || now.Text("BytesToDownload") is { } n && n != "0" || now.Text("buildid") is { } b && b != "0")) return true; }
                catch (Exception e) when (e is IOException or FormatException or UnauthorizedAccessException) { } // Steam is writing it
            }
            return false;
        }
    }

    async Task FollowAsync(string root, string manifest, DownloadItem item, Action<DownloadProgress> report, CancellationToken stop)
    {
        var (missing, closed, last, at, speed) = (0, 0, -1.0, DateTime.UtcNow, (double?)null);
        while (true)
        {
            Vdf? app = null;
            try { app = File.Exists(manifest) ? Read(manifest) : null; missing = app is null ? missing + 1 : 0; }
            catch (Exception e) when (e is IOException or FormatException or UnauthorizedAccessException) { }
            if (missing > 5) throw new DownloadGoneException();
            if (app is not null)
            {
                int.TryParse(app.Text("StateFlags"), out var flags);
                double.TryParse(app.Text("BytesToDownload"), CultureInfo.InvariantCulture, out var total);
                double.TryParse(app.Text("BytesDownloaded"), CultureInfo.InvariantCulture, out var done);
                if ((flags & 4) != 0 && (flags & (2 | 256 | 1024)) == 0) return;
                // Steam often writes the numbers only when it pauses. Its log knows the size, and the folder shows how far it is.
                if (total == 0 || done == 0) { total = total > 0 ? total : FromLog(root, item.GameId) ?? 0; done = Math.Max(done, Size(Arriving(manifest, item.GameId))); }
                if (total > 0 && done > total) done = 0; // the files were reserved at full size, so their size tells nothing
                if (last >= 0 && done > last && (DateTime.UtcNow - at).TotalSeconds is var seconds && seconds > 0) { speed = (done - last) / seconds; (last, at) = (done, DateTime.UtcNow); }
                else if (last < 0 || done < last) (last, at) = (done, DateTime.UtcNow);
                else if ((DateTime.UtcNow - at).TotalSeconds > 15) speed = null;
                report(new(total > 0 && done > 0 ? done / total : null, total > 0 ? (long)total : null, speed, speed is > 0 && total > done ? TimeSpan.FromSeconds((total - done) / speed.Value) : null));
            }
            closed = programs.AnyRunning(root) ? 0 : closed + 1;
            if (closed == 20) { host.Log("Steam was closed, so it is started again"); StartHidden(root); }
            if (closed > 60) throw new DownloadException(DownloadProblem.Other, "Steam does not stay open");
            await Task.Delay(Beat, stop);
        }
    }

    // [2026-12-30 10:00:00] AppID 620 update started : download 0/13113296, store 0/0, ...
    static double? FromLog(string root, string id)
    {
        var file = Path.Combine(root, "logs", "content_log.txt");
        if (!File.Exists(file)) return null;
        try
        {
            using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            s.Seek(-Math.Min(s.Length, 262144), SeekOrigin.End);
            using var r = new StreamReader(s);
            var line = r.ReadToEnd().Split('\n').LastOrDefault(l => l.Contains($"AppID {id} update started : download ", StringComparison.Ordinal));
            return line?.Split("download ")[1].Split(',')[0].Split('/') is [_, var all] && double.TryParse(all, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null;
        }
        catch (IOException) { return null; }
    }
    static double Size(string folder)
    {
        if (!Directory.Exists(folder)) return 0;
        double sum = 0;
        try { foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories)) sum += f.Length; } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return sum;
    }

    string Library(string root, string drive)
    {
        var all = SteamStore.Libraries(host, root).ToList();
        return (drive.Length > 0 ? all.FirstOrDefault(l => string.Equals(Path.GetPathRoot(l), Path.GetPathRoot(drive), StringComparison.OrdinalIgnoreCase)) : null) ?? all[0];
    }
    static Vdf? Read(string manifest) { using var s = new StreamReader(new FileStream(manifest, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)); return Vdf.Parse(s.ReadToEnd())["AppState"]; }
    static void Write(string manifest, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(manifest)!);
        using var s = new StreamWriter(new FileStream(manifest, FileMode.CreateNew), new UTF8Encoding(false));
        s.Write(text);
    }
    static string Manifest(string id, string title, string folder)
    {
        static string Q(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        return $"\"AppState\"\n{{\n\t\"appid\"\t\t{Q(id)}\n\t\"Universe\"\t\t\"1\"\n\t\"name\"\t\t{Q(title)}\n\t\"StateFlags\"\t\t\"1026\"\n\t\"installdir\"\t\t{Q(folder)}\n}}\n";
    }
    internal static string SafeName(string title)
    {
        var clean = new string([.. title.Where(c => !(char.IsControl(c) || "<>:\"/\\|?*™®©".Contains(c)))]).Trim().TrimEnd('.', ' ');
        return clean.Length > 0 ? clean : "Game";
    }

    public async Task DiscardAsync(DownloadItem item)
    {
        if (SteamStore.Root(host) is not { } root || item.Note is not { } manifest || !File.Exists(manifest)) return;
        if (int.TryParse(Read(manifest)?.Text("StateFlags"), out var flags) && (flags & 4) != 0) return; // it was finished meanwhile
        if (gameRuns() || !await CloseAsync(root)) throw new InvalidOperationException("Steam is busy, so the unfinished download stays. It can be removed in Steam.");
        File.Delete(manifest);
        var part = Arriving(manifest, item.GameId);
        if (Directory.Exists(part)) Directory.Delete(part, true);
        StartHidden(root);
    }
    public Func<Task>? Remover(StoreGame game) => null; // Steam asks and removes on its own
}
