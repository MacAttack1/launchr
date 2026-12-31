using System.Globalization;
using System.Text;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Stores;
namespace Nightglass.Core.Downloads;

/// <summary>
/// Lets the Steam client download a game while it stays in the background. Steam has no command for that: its install link
/// always opens a window. So LAUNCHR writes the small file with which Steam itself notes a game that has to be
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

    void Launch(string root, string arguments) => programs.Start(StoreHelpers.Client(SteamStore.Program(root), arguments, root) ?? throw new DownloadException(DownloadProblem.NotStarted, SteamStore.Program(root) + " is missing"));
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
        var (missing, closed) = (0, 0);
        while (true)
        {
            Vdf? app = null;
            try { app = File.Exists(manifest) ? Read(manifest) : null; missing = app is null ? missing + 1 : 0; }
            catch (Exception e) when (e is IOException or FormatException or UnauthorizedAccessException) { }
            if (missing > 5) throw new DownloadGoneException();
            if (app is not null)
            {
                int.TryParse(app.Text("StateFlags"), out var flags);
                double N(string name) => double.TryParse(app.Text(name), CultureInfo.InvariantCulture, out var n) ? n : 0;
                if ((flags & 4) != 0 && (flags & (2 | 256 | 1024)) == 0) return;
                report(Progress(flags, N("BytesDownloaded"), N("BytesToDownload"), N("BytesStaged"), N("BytesToStage"), SteamLog.Read(root, item.GameId), () => Size(Arriving(manifest, item.GameId)), DateTime.Now));
            }
            closed = programs.AnyRunning(root) ? 0 : closed + 1;
            if (closed == 20) { host.Log("Steam was closed, so it is started again"); StartHidden(root); }
            if (closed > 60) throw new DownloadException(DownloadProblem.Other, "Steam does not stay open");
            await Task.Delay(Beat, stop);
        }
    }

    /// <summary>
    /// Steam writes the numbers into the game's file only when a download starts, pauses or ends. In between, its log tells the
    /// speed and what it is doing, so the amount is worked out from those and put right when the file changes.
    /// </summary>
    internal static DownloadProgress Progress(int flags, double done, double total, double staged, double toStage, SteamLog? log, Func<double> onDisk, DateTime now)
    {
        const int downloading = 1048576, staging = 2097152, committing = 4194304;
        if (total == 0) total = log?.Total ?? 0;
        if (toStage == 0) toStage = log?.ToStage ?? 0;
        var phase = log?.Phase ?? ((flags & (staging | committing)) != 0 && (flags & downloading) == 0 ? DownloadPhase.Installing : (DownloadPhase?)null);
        double? speed = null;
        if (total > 0 && done < total && phase != DownloadPhase.Installing)
        {
            if (log?.Reached(now) is var (reached, rate))
            {
                done = Math.Max(done, Math.Min(reached, total * .99)); // only Steam itself can say that it is complete
                speed = rate;
            }
            else if (done == 0)
            {
                // Before the first speed is known. Unpacked files are compared with the unpacked size where the log has it, and
                // files that were reserved at their full size tell nothing.
                var share = onDisk() / (toStage > 0 ? toStage : total);
                if (share is > 0 and < .97) done = share * total;
            }
        }
        phase ??= total > 0 && done >= total ? DownloadPhase.Installing : done > 0 || speed > 0 ? DownloadPhase.Downloading : DownloadPhase.Preparing;
        if (phase == DownloadPhase.Installing) return new(1, total > 0 ? (long)total : null, Phase: phase, Installed: toStage > 0 && staged > 0 && staged < toStage ? staged / toStage : null);
        return new(total > 0 && done > 0 ? done / total : null, total > 0 ? (long)total : null, speed, speed is > 0 && total > done ? TimeSpan.FromSeconds((total - done) / speed.Value) : null, phase);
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
        return (drive.Length > 0 ? all.FirstOrDefault(l => string.Equals(Machine.DriveOf(l), Machine.DriveOf(drive), StringComparison.OrdinalIgnoreCase)) : null) ?? all[0];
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

/// <summary>
/// What Steam's own log (logs/content_log.txt) says about one game that is on its way. Valve does not document the log, so
/// everything in it is optional: a line that is not understood is passed over.
/// </summary>
sealed class SteamLog
{
    public double Got, Total, ToStage;
    public DownloadPhase? Phase;
    DateTime _started;
    readonly List<(DateTime At, double Bytes)> _speeds = [];

    public static SteamLog? Read(string root, string id)
    {
        var file = Path.Combine(root, "logs", "content_log.txt");
        if (!File.Exists(file)) return null;
        try
        {
            using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            s.Seek(-Math.Min(s.Length, 1 << 20), SeekOrigin.End);
            using var r = new StreamReader(s);
            return Parse(r.ReadToEnd(), id);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // [2026-12-30 10:00:00] AppID 620 update started : download 0/13113296, store 0/0, reuse 0/0, delta 0/0, stage 0/30000000
    // [2026-12-30 10:00:01] AppID 620 update changed : Running Update,Downloading,Staging,
    // [2026-12-30 10:00:09] Current download rate: 108.111 Mbps
    internal static SteamLog? Parse(string text, string id)
    {
        SteamLog? log = null;
        var mine = $"AppID {id} ";
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length < 23 || line[0] != '[' || !DateTime.TryParseExact(line.AsSpan(1, 19), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)) continue;
            var rest = line[21..].TrimStart();
            if (rest.StartsWith(mine, StringComparison.Ordinal))
            {
                rest = rest[mine.Length..];
                if (rest.StartsWith("update started", StringComparison.Ordinal)) { log = new() { _started = at }; (log.Got, log.Total) = Pair(rest, "download "); log.ToStage = Pair(rest, "stage ").All; }
                else if (rest.StartsWith("update canceled", StringComparison.Ordinal) || rest.StartsWith("finished update", StringComparison.Ordinal)) log = null;
                else if (log is not null && rest.StartsWith("update changed : ", StringComparison.Ordinal))
                    log.Phase = rest.Contains("Downloading", StringComparison.Ordinal) ? DownloadPhase.Downloading
                        : rest.Contains("Committing", StringComparison.Ordinal) || rest.Contains("Staging", StringComparison.Ordinal) || rest.Contains("Verifying", StringComparison.Ordinal) || rest.Contains("Running Script", StringComparison.Ordinal) ? DownloadPhase.Installing
                        : rest.Contains("Preallocating", StringComparison.Ordinal) || rest.Contains("Reconfiguring", StringComparison.Ordinal) ? DownloadPhase.Preparing : log.Phase;
            }
            else if (log is not null && Speed(rest) is { } bits) log._speeds.Add((at, bits * 1e6 / 8));
        }
        return log;
    }
    static (double Part, double All) Pair(string text, string name)
    {
        if (text.IndexOf(name, StringComparison.Ordinal) is var i && i < 0) return default;
        return text[(i + name.Length)..].Split(',', ' ')[0].Split('/') is [var a, var b] && double.TryParse(a, CultureInfo.InvariantCulture, out var part) && double.TryParse(b, CultureInfo.InvariantCulture, out var all) ? (part, all) : default;
    }
    static double? Speed(string text)
    {
        const string plain = "Current download rate: ", mark = ", now ";
        var number = text.StartsWith(plain, StringComparison.Ordinal) ? text[plain.Length..]
            : text.Contains("(rate was ", StringComparison.Ordinal) && text.LastIndexOf(mark, StringComparison.Ordinal) is var i and > 0 ? text[(i + mark.Length)..] : null;
        return number is not null && double.TryParse(number.Split(' ', ')')[0], CultureInfo.InvariantCulture, out var n) && n >= 0 ? n : null;
    }

    /// <summary>How much has arrived by now, from the speeds since the start. Null before the first one.</summary>
    public (double Bytes, double? Speed)? Reached(DateTime now)
    {
        if (_speeds.Count == 0) return null;
        var (bytes, at, speed) = (Got, _started, 0.0);
        foreach (var (time, rate) in _speeds) { bytes += Math.Max(0, (time - at).TotalSeconds) * rate; (at, speed) = (time, rate); } // each tells about the time that just passed
        var since = Math.Max(0, (now - at).TotalSeconds);
        return (bytes + Math.Min(since, 120) * speed, since < 120 ? speed : null);
    }
}
