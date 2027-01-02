using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Nightglass.Contracts;
using Nightglass.Core.Downloads;
using Nightglass.Core.Stores;
namespace Nightglass.Tests;

sealed class ScriptedStore(string id) : IGameDownloader
{
    public List<string> Log = []; public Queue<Func<DownloadItem, Action<DownloadProgress>, CancellationToken, Task>> Runs = new(); public bool Cares;
    public string StoreId => id; public bool CaresForGames => Cares;
    public async Task RunAsync(DownloadItem i, Action<DownloadProgress> report, CancellationToken stop) { lock (Log) Log.Add("run " + i.Title); if (Runs.TryDequeue(out var run)) await run(i, report, stop); else await Task.Delay(Timeout.Infinite, stop); }
    public Task DiscardAsync(DownloadItem i) { lock (Log) Log.Add("discard " + i.Title); return Task.CompletedTask; }
    public Func<Task>? Remover(StoreGame g) => null;
}

public sealed class DownloadQueueTests : IDisposable
{
    readonly TempDir _d = new();
    readonly ScriptedStore _s = new("a");
    public void Dispose() => _d.Dispose();
    DownloadQueue New() { var q = new DownloadQueue(_d.File("q.json"), [_s], _ => { }) { Pause = TimeSpan.FromMilliseconds(10) }; q.Start(); return q; }
    static StoreGame G(string t, InstallState s = InstallState.NotInstalled) => new("a", t, t, new(LaunchKind.Uri, "x")) { State = s };
    internal static async Task Until(Func<bool> done) { for (var i = 0; i < 500 && !done(); i++) await Task.Delay(10); Assert.True(done()); }

    [Fact] public async Task One_after_another_and_again_after_a_restart()
    {
        var first = New();
        first.Add(G("One"), "one", "C:\\"); first.Add(G("Two"), "two", "C:\\"); first.Add(G("One"), "one", "C:\\");
        Assert.Equal(["One", "Two"], first.Items.Select(i => i.Title)); // the same game is not queued twice
        await Until(() => _s.Log.Count == 1);
        // As after a power cut: the file says that One was running.
        _s.Log.Clear(); _s.Runs.Enqueue((i, r, _) => { r(new(.5, 100)); return Task.CompletedTask; }); _s.Runs.Enqueue((_, _, _) => Task.CompletedTask);
        var finished = new List<string>();
        var second = new DownloadQueue(_d.File("q.json"), [_s], _ => { }); second.Finished += i => finished.Add(i.Title);
        await Task.Delay(50); Assert.Empty(_s.Log); // nothing before Start
        second.Start(); await Until(() => finished.Count == 2);
        Assert.Equal(["One", "Two"], finished); Assert.All(second.Items, i => Assert.Equal(DownloadState.Done, i.State));
        Assert.Empty(new DownloadQueue(_d.File("q.json"), [_s], _ => { }).Items);
    }

    [Fact] public async Task Pause_now_order_and_removal()
    {
        var q = New();
        var (a, b, c) = (q.Add(G("A"), "a", ""), q.Add(G("B"), "b", ""), q.Add(G("C", InstallState.Installed), "c", ""));
        await Until(() => q.Active == a);
        q.Suspend(a); await Until(() => q.Active == b); Assert.Equal(DownloadState.Paused, a.State);
        q.Now(c); await Until(() => q.Active == c); Assert.Equal(DownloadState.Waiting, b.State);
        Assert.False(q.CanMove(c, 1)); Assert.True(q.CanMove(b, -1)); q.Move(b, -1); Assert.Equal(["C", "B", "A"], q.Items.Select(i => i.Title));
        await q.RemoveAsync(c); await Until(() => q.Active == b); Assert.DoesNotContain("discard C", _s.Log); // an update keeps the game
        await q.RemoveAsync(b); Assert.Contains("discard B", _s.Log); Assert.Null(q.Active);
        q.Resume(a); await Until(() => q.Active == a);
    }

    [Fact] public async Task Without_a_network_it_waits_and_goes_on_by_itself()
    {
        var net = false; var q = new DownloadQueue(_d.File("q.json"), [_s], _ => { }) { Pause = TimeSpan.FromMilliseconds(10), Online = () => net, Look = TimeSpan.FromMilliseconds(10) }; var failed = 0; q.Failed += _ => failed++; q.Start();
        var a = q.Add(G("A"), "a", ""); await Task.Delay(60); Assert.Empty(_s.Log); Assert.True(q.Offline);
        for (var i = 0; i < 6; i++) _s.Runs.Enqueue((_, _, _) => { net = false; throw new IOException("gone"); }); // as when the device wakes up before its Wi-Fi
        for (var i = 1; i <= 6; i++) { net = true; var n = i; await Until(() => _s.Log.Count == n && q.Active is null && !net); }
        Assert.Equal((0, DownloadState.Waiting), (failed, a.State)); net = true; await Until(() => q.Active == a && _s.Log.Count == 7); Assert.False(q.Offline);
    }
    [Fact] public async Task A_restart_tries_again_what_broke_off_but_keeps_what_the_user_paused()
    {
        var q = New(); _s.Runs.Enqueue((_, _, _) => throw new DownloadException(DownloadProblem.NotStarted, "x")); _s.Runs.Enqueue((_, _, _) => throw new DownloadException(DownloadProblem.Space, "x"));
        q.Add(G("A"), "a", ""); q.Add(G("B"), "b", ""); var c = q.Add(G("C"), "c", ""); await Until(() => q.Active == c); q.Suspend(c); await Until(() => q.Active is null); _s.Log.Clear();
        q = New(); await Until(() => _s.Log.Count == 1); Assert.Equal([DownloadState.Running, DownloadState.Failed, DownloadState.Paused], q.Items.Select(i => i.State));
    }
    [Fact] public async Task Waits_for_games_tries_again_and_reports_failures()
    {
        var q = New(); var failed = new List<DownloadItem>(); q.Failed += failed.Add;
        var a = q.Add(G("A"), "a", ""); await Until(() => q.Active == a);
        q.Hold(true); await Until(() => q.Active is null); Assert.Equal(DownloadState.Waiting, a.State);
        for (var i = 0; i < 3; i++) _s.Runs.Enqueue((_, _, _) => throw new IOException("offline"));
        q.Hold(false); await Until(() => failed.Count == 1); Assert.Equal((DownloadState.Failed, DownloadProblem.Other), (a.State, a.Problem)); Assert.Equal(4, _s.Log.Count);
        _s.Runs.Enqueue((_, _, _) => throw new DownloadException(DownloadProblem.Space, "full")); q.Resume(a); await Until(() => failed.Count == 2); Assert.Equal(DownloadProblem.Space, a.Problem); Assert.Equal(5, _s.Log.Count); // waiting would not help
        _s.Runs.Enqueue((_, _, _) => throw new DownloadGoneException()); q.Resume(a); await Until(() => q.Items.Count == 0);
        _s.Cares = true; var b = q.Add(G("B"), "b", ""); await Until(() => q.Active == b); q.Hold(true); await Task.Delay(50); Assert.Equal(b, q.Active); // the store decides itself
    }
}

/// <summary>Behaves like the Steam client as far as downloads are concerned: reads its files when it starts, and writes them.</summary>
sealed class PretendSteam(string root) : IPrograms
{
    public bool Running, Refuses; public List<string> Log = [];
    public string Manifest(string id) => Path.Combine(root, "steamapps", $"appmanifest_{id}.acf");
    public void Start(LaunchSpec l)
    {
        lock (Log) Log.Add(l.Arguments);
        if (l.Arguments == "-shutdown") { Running = false; return; }
        Running = true;
        foreach (var f in Directory.GetFiles(Path.Combine(root, "steamapps"), "*.acf")) Take(f);
    }
    /// <summary>A game with Steam's own mark for "paused" (512), or one that waits for a later hour, stays as it is when Steam starts.</summary>
    void Take(string file) { var text = File.ReadAllText(file); if (!Refuses && text.Contains("\"1026\"") && !text.Contains("\"1893456000\"")) Set(file, 1026 | 1048576, 1000, 0); }
    public void Set(string file, int flags, long all, long done) { var name = Path.GetFileNameWithoutExtension(file)["appmanifest_".Length..]; File.WriteAllText(file, $"\"AppState\" {{ \"appid\" \"{name}\" \"name\" \"G\" \"StateFlags\" \"{flags}\" \"installdir\" \"G\" \"BytesToDownload\" \"{all}\" \"BytesDownloaded\" \"{done}\" \"buildid\" \"5\" }}"); }
    public bool AnyRunning(string folder) => Running;
    public void Tie(Process p) { }
    public List<string> Installed = []; public bool Permission = true;
    public Task<bool> InstallAsync(string exe, string arguments) { Installed.Add(Path.GetFileName(exe) + " " + arguments); return Task.FromResult(Permission); }
}

public sealed class SteamDownloadTests : IDisposable
{
    readonly TempDir _d = new(); readonly FakeHost _h; readonly PretendSteam _p; readonly SteamDownloads _s; bool _game;
    readonly DownloadItem _item = new() { StoreId = "steam", GameId = "620", Title = "Tide: \"Two\"™", Drive = "C:\\" };
    readonly List<DownloadProgress> _seen = [];
    public SteamDownloadTests()
    {
        _h = new(_d); _p = new(_d.Folder("steam"));
        _h.Reg(@"HKCU\Software\Valve\Steam", ("SteamPath", _d.Folder("steam"))); _d.Write("steam/steam.exe", ""); _d.Folder("steam/steamapps");
        _d.Write("steam/config/loginusers.vdf", """ "users" { "7656" { "AccountName" "x" } } """);
        _s = new(new SteamStore(), _h, _p, () => _game) { Beat = TimeSpan.FromMilliseconds(5), Patience = (TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(300)) };
    }
    public void Dispose() => _d.Dispose();
    Task Run(CancellationToken stop = default) => Task.Run(() => _s.RunAsync(_item, p => { lock (_seen) _seen.Add(p); }, stop));
    string File_ => _p.Manifest("620");

    [Fact] public async Task Steam_starts_hidden_and_the_download_is_followed_to_its_end()
    {
        var run = Run(); await DownloadQueueTests.Until(() => _seen.Count > 0);
        Assert.Equal(["-silent -nobigpicture"], _p.Log);
        _p.Set(File_, 1026, 1000, 400); await DownloadQueueTests.Until(() => _seen.Any(p => p.Fraction == .4 && p.Total == 1000));
        Assert.False(run.IsCompleted); _p.Set(File_, 4, 0, 0); await run;
        Assert.DoesNotContain("-shutdown", _p.Log);
    }
    const string Log = """
        [2026-12-30 10:00:00] AppID 620 update started : download 100000000/1000000000, store 0/0, reuse 0/0, delta 0/0, stage 0/2000000000
        [2026-12-30 10:00:01] AppID 620 update changed : Running Update,Downloading,Staging,
        [2026-12-30 10:00:10] Current download rate: 80.000 Mbps
        [2026-12-30 10:00:20] Increasing target number of download connections to 8 (rate was 80.000, now 160.000)
        [2026-12-30 10:00:21] AppID 9 update changed : Running Update,Committing,
        """;
    static DownloadProgress At(string log, int second, int flags = 1026, double done = 0, double total = 0, double staged = 0, double disk = 0) => SteamDownloads.Progress(flags, done, total, staged, 0, SteamLog.Parse(log, "620"), () => disk, new(2026, 12, 30, 10, 0, second));
    [Fact] public void The_log_of_steam_fills_in_what_its_file_does_not_tell()
    {
        // 100 MB there, then 10 s at 10 MB/s and 10 + 10 s at 20 MB/s
        var p = At(Log, 30); Assert.Equal((DownloadPhase.Downloading, 1_000_000_000L, 20_000_000.0), (p.Phase, p.Total, p.Speed)); Assert.Equal(.6, p.Fraction!.Value, 3); Assert.Equal(20, p.Left!.Value.TotalSeconds, 1);
        Assert.Equal(.99, At(Log, 59).Fraction!.Value, 3); // never complete by calculation alone
        Assert.Equal(.7, At(Log, 21, done: 7e8, total: 1e9).Fraction); // Steam's own number counts when it is further
        var first = string.Join('\n', Log.Split('\n')[..2]);
        Assert.Equal(.25, At(first, 5, disk: 5e8).Fraction); Assert.Null(At(first, 5, disk: 2e9).Fraction); // files reserved at full size
        p = At(Log + "\n[2026-12-30 10:00:40] AppID 620 update changed : Running,Committing,\n", 41, total: 1e9, staged: 1.5e9); Assert.Equal((DownloadPhase.Installing, .75), (p.Phase, p.Installed));
        Assert.Null(SteamLog.Parse(Log + "\n[2026-12-30 10:00:41] AppID 620 update canceled : (Suspended)", "620"));
        Assert.Equal(DownloadPhase.Preparing, SteamDownloads.Progress(1026, 0, 0, 0, 0, null, () => 0, default).Phase);
        Assert.Equal(DownloadPhase.Installing, SteamDownloads.Progress(1026, 10, 10, 0, 0, null, () => 0, default).Phase);
        Assert.Null(SteamLog.Parse("[broken\n[2026-12-30 10:00:41] AppID 620 update started\n[x]", "621"));
    }
    [Fact] public async Task The_note_for_steam_has_a_safe_folder_name()
    {
        _p.Refuses = true; var run = Run(); await DownloadQueueTests.Until(() => File.Exists(File_));
        var app = Vdf.Parse(File.ReadAllText(File_))["AppState"]!;
        Assert.Equal(("620", "1026", "Tide Two", "Tide: \"Two\"™"), (app.Text("appid"), app.Text("StateFlags"), app.Text("installdir"), app.Text("name")));
        Assert.Equal(DownloadProblem.NotStarted, (await Assert.ThrowsAsync<DownloadException>(() => run)).Problem);
        Assert.False(File.Exists(File_)); // nothing stays behind
    }
    [Fact] public async Task A_running_steam_is_restarted_only_when_it_does_not_notice_and_no_game_runs()
    {
        _p.Running = true; _game = true; var run = Run(); await Task.Delay(300); Assert.Empty(_p.Log);
        _game = false; await DownloadQueueTests.Until(() => _seen.Count > 0); Assert.Equal(["-shutdown", "-silent -nobigpicture"], _p.Log);
        _p.Set(File_, 4, 0, 0); await run;
    }
    [Fact] public async Task Pausing_closes_steam_and_going_on_opens_it_again()
    {
        using var stop = new CancellationTokenSource(); var run = Run(stop.Token); await DownloadQueueTests.Until(() => _seen.Count > 0);
        stop.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run); Assert.False(_p.Running); Assert.True(File.Exists(File_));
        _seen.Clear(); run = Run(); await DownloadQueueTests.Until(() => _seen.Count > 0); Assert.True(_p.Running);
        File.Delete(File_); await Assert.ThrowsAsync<DownloadGoneException>(() => run); // cancelled in Steam itself
    }
    string Paused(int flags, string more = "") => $"\"AppState\"\n{{\n\t\"appid\"\t\t\"620\"\n\t\"StateFlags\"\t\t\"{flags}\"\n\t\"installdir\"\t\t\"G\"\n{more}\t\"BytesToDownload\"\t\t\"1000\"\n\t\"BytesDownloaded\"\t\t\"400\"\n\t\"UserConfig\"\n\t{{\n\t\t\"language\"\t\t\"english\"\n\t}}\n}}\n";
    [Theory, InlineData(true), InlineData(false)] public async Task Going_on_also_lifts_the_pause_that_steam_keeps(bool running)
    {
        File.WriteAllText(File_, Paused(1026 | 512)); _p.Running = running;
        var run = Run(); await DownloadQueueTests.Until(() => _seen.Any(p => p.Total == 1000)); await DownloadQueueTests.Until(() => File.ReadAllText(File_).Contains("1049602"));
        Assert.Equal(running ? ["-shutdown", "-silent -nobigpicture"] : ["-silent -nobigpicture"], _p.Log);
        _p.Set(File_, 4, 0, 0); await run;
    }
    [Fact] public async Task A_download_that_steam_put_off_or_forgot_is_started_once_more()
    {
        File.WriteAllText(File_, Paused(1026, "\t\"ScheduledAutoUpdate\"\t\t\"1893456000\"\n")); _p.Running = true;
        var run = Run(); await DownloadQueueTests.Until(() => File.ReadAllText(File_).Contains("1049602")); Assert.Equal(["-shutdown", "-silent -nobigpicture"], _p.Log);
        _p.Set(File_, 4, 0, 0); await run;
    }
    [Fact] public async Task Steam_is_left_alone_while_a_game_runs_and_while_it_makes_progress()
    {
        File.WriteAllText(File_, Paused(1026 | 512)); _p.Running = _game = true;
        var run = Run(); await Task.Delay(300); Assert.Empty(_p.Log);
        _game = false; await DownloadQueueTests.Until(() => _p.Log.Count == 2);
        for (var i = 1; i < 60; i++) { _p.Set(File_, 1026, 1000, i); await Task.Delay(10); } Assert.Equal(2, _p.Log.Count);
        _p.Set(File_, 4, 0, 0); await run;
    }
    [Fact] public async Task Steam_is_not_closed_under_a_game_that_it_started_itself()
    {
        _h.Registry[@"HKCU\Software\Valve\Steam"]["RunningAppID"] = "400"; File.WriteAllText(File_, Paused(1026 | 512)); _p.Running = true;
        using var stop = new CancellationTokenSource(); var run = Run(stop.Token); await Task.Delay(300); stop.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.Empty(_p.Log); Assert.Null(new SteamStore().WriteList(_h));
    }
    [Fact] public void Only_the_marks_in_steams_file_are_changed()
    {
        var before = Paused(1026 | 512 | 1048576, "\t\"ScheduledAutoUpdate\"\t\t\"1893456000\"\n");
        Assert.Equal(before.Replace($"\"{1026 | 512 | 1048576}\"", "\"1026\"").Replace("1893456000", "0"), SteamDownloads.Awake(before));
        Assert.Equal(Paused(1026), SteamDownloads.Awake(Paused(1026))); Assert.Equal(Paused(4), SteamDownloads.Awake(Paused(4)));
        Assert.Equal(Paused(6), SteamDownloads.Awake(Paused(4 | 2 | 512))); // an update of a game that is there
    }
    [Fact] public void An_old_line_in_the_log_is_no_sign_of_life()
    {
        Assert.False(SteamLog.Parse(Log, "620")!.AliveSince(new(2026, 12, 30, 10, 1, 0))); Assert.True(SteamLog.Parse(Log, "620")!.AliveSince(new(2026, 12, 30, 10, 0, 15)));
    }
    [Fact] public async Task Cancelling_removes_the_unfinished_game_but_never_a_finished_one()
    {
        using var stop = new CancellationTokenSource(); var run = Run(stop.Token); await DownloadQueueTests.Until(() => _seen.Count > 0); stop.Cancel(); try { await run; } catch (OperationCanceledException) { }
        _d.Write("steam/steamapps/downloading/620/x", "x"); await _s.DiscardAsync(_item); Assert.False(File.Exists(File_)); Assert.False(Directory.Exists(_d.Folder("steam/steamapps/downloading") + "/620"));
        _p.Set(File_, 4, 0, 0); await _s.DiscardAsync(_item); Assert.True(File.Exists(File_));
    }
    [Fact] public async Task Without_an_account_nothing_is_touched()
    {
        File.Delete(_d.File("steam/config/loginusers.vdf"));
        Assert.Equal(DownloadProblem.SignIn, (await Assert.ThrowsAsync<DownloadException>(() => Run())).Problem); Assert.Empty(_p.Log); Assert.False(File.Exists(File_));
    }
}

public sealed class AccountTests : IDisposable
{
    sealed class Web(Func<string, byte[]?> answer) : HttpMessageHandler
    {
        public List<string> Asked = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) { lock (Asked) Asked.Add(r.RequestUri!.ToString()); return Task.FromResult(answer(r.RequestUri!.ToString()) is { } b ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(b) } : new(HttpStatusCode.NotFound)); }
    }
    readonly TempDir _d = new(); readonly FakeHost _h; readonly PretendSteam _p;
    public AccountTests() { _h = new(_d); _p = new(_d.Folder("s")); }
    public void Dispose() => _d.Dispose();
    string Tools => _d.Folder("local/Nightglass/tools");

    /// <summary>A shell script in place of the real tool. It writes what was asked into "asked".</summary>
    HelperTool Script(HelperTool like, string body)
    {
        var file = like.PathIn(Tools);
        File.WriteAllText(file, $"#!/bin/sh\necho \"$@\" >> '{_d.File("asked")}'\n{body}\n");
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return like with { Sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))) };
    }

    [Fact] public async Task Only_the_expected_tool_is_accepted()
    {
        var good = "good"u8.ToArray(); var web = new Web(_ => good);
        var tool = new HelperTool("t", "1", "https://e/t.exe", Convert.ToHexString(SHA256.HashData(good)));
        var run = new ToolRunner(Tools, new(web), _ => { }, _ => { });
        var file = await run.EnsureAsync(tool); Assert.Equal("good", File.ReadAllText(file)); await run.EnsureAsync(tool); Assert.Single(web.Asked);
        good = "evil"u8.ToArray(); File.Delete(file);
        await Assert.ThrowsAsync<InvalidDataException>(() => run.EnsureAsync(tool)); Assert.Empty(Directory.GetFiles(Tools));
    }

    [Fact] public async Task A_tool_tells_its_progress_and_stops_at_once()
    {
        if (OperatingSystem.IsWindows()) return; // the stand-in is a shell script
        var tool = Script(HelperTool.Epic, """
            echo "[cli] INFO: Download size: 2048.00 MiB (Compression savings: 1.0%)" >&2
            echo "[DLManager] INFO: = Progress: 25.50% (10/40), Running for 00:00:10, ETA: 00:01:30" >&2
            echo "[DLManager] INFO:  + Download	- 12.50 MiB/s (raw) / 14.00 MiB/s (decompressed)" >&2
            echo "[cli] ERROR: Something is off" >&2
            sleep 30
            """);
        DownloadProgress? seen = null; var lines = new ProgressLines(p => seen = p);
        using var stop = new CancellationTokenSource(); var clock = Stopwatch.StartNew();
        var run = new ToolRunner(Tools, new(), _ => { }, _ => { }).RunAsync(tool, ["install", "a b"], new Dictionary<string, string>(), lines.Read, stop: stop.Token);
        await DownloadQueueTests.Until(() => seen is not null);
        Assert.Equal(new DownloadProgress(.255, 2048L << 20, 12.5 * 1048576, TimeSpan.FromSeconds(90)), seen);
        stop.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run); Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15));
    }

    [Fact] public void Gogs_progress_is_read_too()
    {
        DownloadProgress? seen = null; var l = new ProgressLines(p => seen = p);
        l.Read("[PROGRESS] INFO: = Progress: 12.34 1000/5000, Running for: 00:00:05, ETA: 01:00:00"); l.Read("[PROGRESS] INFO: + Download\t- 3.00 MiB/s");
        Assert.Equal(new DownloadProgress(.1234, 5000, 3 * 1048576, TimeSpan.FromHours(1)), seen);
    }

    [Fact] public void Sign_in_codes_are_taken_only_from_the_stores_own_answer()
    {
        var tools = new ToolRunner(Tools, new(), _ => { }, _ => { }); var (epic, gog) = (new EpicAccount(_h, tools, _p), new GogAccount(_h, tools, _p, new(), () => "en-US"));
        const string answer = """{"redirectUrl":"https://localhost/launcher/authorized?code=0123456789abcdef","authorizationCode":"0123456789abcdef","sid":null}""";
        Assert.Equal("0123456789abcdef", epic.CodeFrom("https://www.epicgames.com/id/api/redirect?clientId=x&responseType=code", answer));
        Assert.Null(epic.CodeFrom("https://www.epicgames.com.evil.example/id/api/redirect", answer)); Assert.Null(epic.CodeFrom("https://www.epicgames.com/id/login", answer));
        Assert.Null(epic.CodeFrom("https://www.epicgames.com/id/api/redirect", """{"authorizationCode":null}""")); Assert.Null(epic.CodeFrom("https://www.epicgames.com/id/api/redirect", "<html>"));
        Assert.Equal("Abc-123_xyz9", gog.CodeFrom("https://embed.gog.com/on_login_success?origin=client&code=Abc-123_xyz9", null));
        Assert.Null(gog.CodeFrom("https://evil.example/on_login_success?code=Abc-123_xyz9", null)); Assert.Null(gog.CodeFrom("https://embed.gog.com/on_login_success?code=a%20--x", null));
        Assert.False(epic.SignedIn); Assert.False(gog.SignedIn);
    }

    const string EpicList = """
        [{"app_name":"Fox","app_title":"Fox Game","asset_infos":{"Windows":{"build_version":"2"}},"metadata":{"description":"A fox.","keyImages":[{"type":"DieselGameBoxTall","url":"https://e/tall.jpg"},{"type":"DieselGameBox","url":"https://e/wide.jpg"}],"customAttributes":{"CloudSaveFolder":{"value":"{AppData}/x"}}}},
         {"app_name":"Owl","app_title":" Owl ","asset_infos":{},"metadata":{}},{"app_name":"","app_title":"broken"}]
        """;
    const string EpicUser = """{"access_token":"not a real token","account_id":"0"}""";

    [Fact] public void Epic_games_come_from_the_accounts_list_and_start_directly()
    {
        var list = EpicAccount.ReadList(EpicList);
        Assert.Equal([new OwnedGame("Fox", "Fox Game") { Description = "A fox.", Cover = "https://e/tall.jpg", Back = "https://e/wide.jpg", Version = "2", CloudSaves = true }, new("Owl", "Owl")], list);
        _d.Write("local/Nightglass/stores/epic/owned.json", JsonSerializer.Serialize(list)); _d.Write("local/Nightglass/stores/epic/user.json", EpicUser);
        var store = new EpicStore(); Assert.True(store.IsPresent(_h)); Assert.Equal(["Fox Game", "Owl"], store.FindOwnedGames(_h).Select(g => g.Title));
        var folder = _d.Folder("Nightglass Games/Fox");
        void Have(string version) => _d.Write("local/Nightglass/stores/epic/installed.json", JsonSerializer.Serialize(new Dictionary<string, object> { ["Fox"] = new { title = "Fox Game", install_path = folder, version, is_dlc = false, egl_guid = "", save_path = (string?)null, prereq_info = (object?)null } }));
        Have("2"); File.WriteAllText(HelperTool.Epic.PathIn(Tools), "");
        var fox = Assert.Single(store.FindInstalledGames(_h));
        Assert.Equal((InstallState.Installed, LaunchKind.Executable, "launch Fox", folder), (fox.State, fox.Launch.Kind, fox.Launch.Arguments, fox.Launch.ProcessRoot)); Assert.StartsWith("LEGENDARY_CONFIG_PATH=", fox.Launch.Variable);
        Have("1"); Assert.Equal(InstallState.UpdateRequired, Assert.Single(store.FindInstalledGames(_h)).State);
    }

    [Fact] public async Task Epic_downloads_into_the_games_folder_and_removal_stays_inside_it()
    {
        if (OperatingSystem.IsWindows()) return;
        _d.Write("local/Nightglass/stores/epic/user.json", EpicUser);
        var games = Path.Combine(_d.Path, "LAUNCHR Games", "Fox");
        var installed = JsonSerializer.Serialize(new Dictionary<string, object> { ["Fox"] = new { title = "Fox Game", install_path = games, version = "2", egl_guid = "" } });
        var tool = Script(HelperTool.Epic, $"mkdir -p '{games}'; echo '[cli] INFO: Install path: {games}' >&2; [ -n \"$FAIL\" ] || echo '{installed}' > \"$LEGENDARY_CONFIG_PATH/installed.json\"");
        var epic = new EpicAccount(_h, new ToolRunner(Tools, new(), _ => { }, _ => { }) { Accept = tool.Sha256 }, _p);
        var item = new DownloadItem { StoreId = "epic", GameId = "Fox", Title = "Fox Game", Drive = _d.Path };
        await epic.RunAsync(item, _ => { }, default);
        Assert.Equal(games, item.Folder); Assert.Contains($"-y install Fox --skip-sdl --with-dlcs --base-path {Path.Combine(_d.Path, "LAUNCHR Games")}", File.ReadAllText(_d.File("asked")));
        await epic.DiscardAsync(item); Assert.True(Directory.Exists(games)); // finished, so it stays
        File.Delete(_d.File("local/Nightglass/stores/epic/installed.json")); await epic.DiscardAsync(item); Assert.False(Directory.Exists(games));
        item.Folder = _d.Folder("Documents"); await Assert.ThrowsAsync<InvalidOperationException>(() => epic.DiscardAsync(item)); Assert.True(Directory.Exists(item.Folder));
    }

    [Fact] public async Task Saves_are_copied_before_the_cloud_replaces_them_and_first_time_installers_run_once()
    {
        if (OperatingSystem.IsWindows()) return;
        var (game, saves) = (_d.Folder("Nightglass Games/Fox"), _d.Folder("saves")); _d.Write("saves/a/slot1", "mine"); _d.Write("Nightglass Games/Fox/pre/setup.exe", "");
        _d.Write("local/Nightglass/stores/epic/user.json", EpicUser); _d.Write("local/Nightglass/stores/epic/owned.json", JsonSerializer.Serialize(EpicAccount.ReadList(EpicList)));
        _d.Write("local/Nightglass/stores/epic/installed.json", JsonSerializer.Serialize(new Dictionary<string, object> { ["Fox"] = new { title = "Fox Game", install_path = game, version = "2", egl_guid = "", save_path = saves, prereq_info = new { path = "pre/setup.exe", args = "/quiet" } } }));
        var tool = Script(HelperTool.Epic, $"echo cloud > '{saves}/a/slot1'");
        var epic = new EpicAccount(_h, new ToolRunner(Tools, new(), _ => { }, _ => { }) { Accept = tool.Sha256 }, _p); var fox = new StoreGame("epic", "Fox", "Fox Game", new(LaunchKind.Uri, "x"));
        await epic.BeforePlayAsync(fox, default); await epic.BeforePlayAsync(fox, default);
        Assert.Equal(["setup.exe /quiet"], _p.Installed);
        var copy = Directory.GetFiles(_d.Folder("local/Nightglass/stores/epic/save-copies/Fox"), "slot1", SearchOption.AllDirectories).Order().First(); Assert.Equal("mine", File.ReadAllText(copy));
    }

    [Fact] public async Task Gog_lists_downloads_starts_and_removes_a_game()
    {
        if (OperatingSystem.IsWindows()) return;
        _d.Write("local/Nightglass/stores/gog/account.json", """{"46899977096215655":{"access_token":"not real","refresh_token":"x"}}""");
        var web = new Web(u => u.Contains("getFilteredProducts") ? """{"totalPages":1,"products":[{"id":11,"title":"Old Game","image":"//i.gog.com/abc","worksOn":{"Windows":true}},{"id":12,"title":"Mac only","image":"","worksOn":{"Windows":false}}]}"""u8.ToArray()
            : u.EndsWith("/11") ? """{"game":{"vertical_cover":{"url_format":"https://i/v{formatter}.{ext}"},"background":null}}"""u8.ToArray() : null);
        var games = Path.Combine(_d.Path, "LAUNCHR Games"); var folder = Path.Combine(games, "Old Game");
        var tool = Script(HelperTool.Gog, $$$"""
            case "$*" in *" info "*) echo '{"folder_name":"Old Game","versionName":"1.0","dependencies":["MSVC"]}';;
            *" download "*) mkdir -p '{{{folder}}}/bin'; touch '{{{folder}}}/bin/old.exe'; printf '%s' '{"playTasks":[{"type":"URLTask","link":"x"},{"type":"FileTask","isPrimary":true,"path":"bin\\old.exe","arguments":"-x","workingDir":"bin"}]}' > '{{{folder}}}/goggame-11.info';;
            *" --print-manifest"*) echo '{"depots":[{"dependencyId":"MSVC","executable":{"path":"__redist/MSVC/vc.exe","arguments":"/q"}}]}';;
            *" redist "*) mkdir -p "$GOGDL_CONFIG_PATH/runtimes/__redist/MSVC"; touch "$GOGDL_CONFIG_PATH/runtimes/__redist/MSVC/vc.exe";;
            *" auth"*) echo '{"access_token":"not real"}';; esac
            """);
        var gog = new GogAccount(_h, new ToolRunner(Tools, new(), _ => { }, _ => { }) { Accept = tool.Sha256 }, _p, new(web), () => "en-US"); var store = new GogStore();
        await gog.UpdateListAsync(true); var asked = web.Asked.Count; await gog.UpdateListAsync(false); Assert.Equal(asked, web.Asked.Count); // the list is fresh
        var owned = Assert.Single(store.FindOwnedGames(_h)); Assert.Equal(("Old Game", "https://i/v.jpg", "https://i.gog.com/abc.jpg"), (owned.Title, owned.CoverUrl, owned.BackgroundUrl));
        var item = new DownloadItem { StoreId = "gog", GameId = "11", Title = "Old Game", Drive = _d.Path }; await gog.RunAsync(item, _ => { }, default);
        var here = Assert.Single(store.FindInstalledGames(_h));
        Assert.Equal((Path.Combine(folder, "bin", "old.exe"), "-x", Path.Combine(folder, "bin"), folder), (here.Launch.Target, here.Launch.Arguments, here.Launch.WorkingDirectory, here.Launch.ProcessRoot));
        await gog.BeforePlayAsync(here, default); await gog.BeforePlayAsync(here, default); Assert.Equal(["vc.exe /q"], _p.Installed);
        await gog.Remover(here)!(); Assert.False(Directory.Exists(folder)); Assert.True(Directory.Exists(games)); Assert.Empty(store.FindInstalledGames(_h));
    }
}
