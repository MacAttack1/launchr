using System.Net.Http.Headers;
using System.Text.Json;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Stores;
namespace Nightglass.Core.Downloads;

/// <summary>A store that LAUNCHR can use without the store's own program, once the user has signed in on the store's web page.</summary>
public interface IStoreAccount
{
    string StoreId { get; }
    bool SignedIn { get; }
    /// <summary>The store's own sign-in page. Ends with an address or an answer that carries a code for one use.</summary>
    string SignInPage { get; }
    /// <summary>The code, when this address or the text of the page has one.</summary>
    string? CodeFrom(string address, string? text);
    Task SignInAsync(string code, CancellationToken stop = default);
    Task SignOutAsync();
    /// <summary>Asks the store which games the account owns. Without <paramref name="force"/> only when the list is some hours old.</summary>
    Task UpdateListAsync(bool force, CancellationToken stop = default);
    /// <summary>What the store's own program would do before a game starts, such as first-time installers and cloud saves.</summary>
    Task BeforePlayAsync(StoreGame game, CancellationToken stop);
    Task AfterPlayAsync(StoreGame game);
}

/// <summary>One game that the account owns, as kept on this device.</summary>
public sealed record OwnedGame(string Id, string Title)
{
    public string? Description { get; init; }
    public string? Cover { get; init; }
    public string? Back { get; init; }
    public string? Version { get; init; }
    public bool CloudSaves { get; init; }
}

/// <summary>Where the parts for stores keep their files.</summary>
static class AccountFiles
{
    /// <summary>Like File.Delete, which fails when even the folder is missing.</summary>
    public static void Remove(string file) { if (File.Exists(file)) File.Delete(file); }
    public static string Folder(IStoreHost host, string store) => Path.Combine(host.LocalAppData, "Nightglass", "stores", store);
    public static string Owned(IStoreHost host, string store) => Path.Combine(Folder(host, store), "owned.json");
    public static List<OwnedGame> ReadOwned(IStoreHost host, string store) => File.Exists(Owned(host, store)) ? JsonStore.Load(Owned(host, store), () => new List<OwnedGame>()) : [];
    public static bool Fresh(string file) => File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < TimeSpan.FromHours(6);
    /// <summary>Games go into a folder of their own on the chosen drive.</summary>
    public static string Games(string drive) => Path.Combine(drive, Folders.FirstOrDefault(f => Directory.Exists(Path.Combine(drive, f))) ?? $"{Product.Name} Games");
    /// <summary>The earlier name stays in use on drives that have it, because the stores remember where a game lies.</summary>
    static readonly string[] Folders = [$"{Product.Id} Games", $"{Product.Name} Games"];
    /// <summary>Deletes a game's folder only when it is really one inside the games folder, never the games folder or a drive.</summary>
    public static void DeleteGame(string? folder)
    {
        if (folder is null || !Directory.Exists(folder)) return;
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (!Folders.Contains(Path.GetFileName(Path.GetDirectoryName(full)))) throw new InvalidOperationException("Not a folder that LAUNCHR made: " + full);
        if (new DirectoryInfo(full).LinkTarget is not null) throw new InvalidOperationException("Links are not followed: " + full);
        Directory.Delete(full, true);
    }
}

/// <summary>Epic Games through Legendary: the list of games, downloads, starting and cloud saves.</summary>
public sealed class EpicAccount(IStoreHost host, ToolRunner tools, IPrograms programs) : IStoreAccount, IGameDownloader
{
    public string StoreId => "epic";
    string Home => AccountFiles.Folder(host, StoreId);
    Dictionary<string, string> Variables => new() { ["LEGENDARY_CONFIG_PATH"] = Home };
    Task<ToolRunner.Result> Run(string[] arguments, Action<string>? line = null, bool secret = false, CancellationToken stop = default) { Directory.CreateDirectory(Home); return tools.RunAsync(HelperTool.Epic, arguments, Variables, line, secret, stop); }

    internal static bool HasAccount(IStoreHost host) => new FileInfo(Path.Combine(AccountFiles.Folder(host, "epic"), "user.json")) is { Exists: true, Length: > 20 };
    public bool SignedIn => HasAccount(host);

    // The page of the open source tool: signed in, Epic answers with a code for one use.
    const string Answer = "https://www.epicgames.com/id/api/redirect?clientId=34a02cf8f4414e29b15921876da36f9a&responseType=code";
    public string SignInPage => "https://www.epicgames.com/id/login?redirectUrl=" + Uri.EscapeDataString(Answer);
    public string? CodeFrom(string address, string? text)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var at) || at.Host != "www.epicgames.com" || at.AbsolutePath != "/id/api/redirect" || text is null) return null;
        try { using var json = JsonDocument.Parse(text); return json.RootElement.TryGetProperty("authorizationCode", out var c) && c.GetString() is { Length: > 8 } code && code.All(char.IsLetterOrDigit) ? code : null; }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    public async Task SignInAsync(string code, CancellationToken stop = default)
    {
        var r = await Run(["auth", "--code", code], secret: true, stop: stop);
        if (!SignedIn) throw new InvalidOperationException(r.Error ?? "Epic Games did not accept the sign-in.");
    }
    public async Task SignOutAsync() { await Run(["auth", "--delete"], secret: true); AccountFiles.Remove(AccountFiles.Owned(host, StoreId)); }

    public async Task UpdateListAsync(bool force, CancellationToken stop = default)
    {
        if (!SignedIn || !force && AccountFiles.Fresh(AccountFiles.Owned(host, StoreId))) return;
        var r = await Run(["list", "--json"], secret: true, stop: stop);
        if (r.Code != 0) throw new InvalidOperationException(r.Error ?? "Epic Games did not answer.");
        JsonStore.Save(AccountFiles.Owned(host, StoreId), ReadList(r.Output));
        // Games that Epic's own program installed can then be started without it. This only reads Epic's files.
        var theirs = Path.Combine(host.ProgramData, "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (Directory.Exists(theirs) && Directory.EnumerateFiles(theirs, "*.item").Any())
            await Run(["-y", "egl-sync", "--egl-manifest-path", theirs, "--one-shot", "--import-only"], stop: stop);
    }

    internal static List<OwnedGame> ReadList(string json)
    {
        using var doc = JsonDocument.Parse(json[Math.Max(0, json.IndexOf('['))..]);
        var all = new List<OwnedGame>();
        foreach (var g in doc.RootElement.EnumerateArray())
        {
            string? S(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            if (S(g, "app_name") is not { Length: > 0 } id || S(g, "app_title") is not { Length: > 0 } title) continue;
            var meta = g.TryGetProperty("metadata", out var m) ? m : default;
            var custom = meta.ValueKind == JsonValueKind.Object && meta.TryGetProperty("customAttributes", out var c) ? c : default;
            all.Add(new(id, title.Trim())
            {
                Description = S(meta, "description"), Cover = EpicStore.Image(meta, "DieselGameBoxTall"), Back = EpicStore.Image(meta, "DieselGameBox"),
                Version = g.TryGetProperty("asset_infos", out var a) && a.ValueKind == JsonValueKind.Object && a.TryGetProperty("Windows", out var w) ? S(w, "build_version") : null,
                CloudSaves = custom.ValueKind == JsonValueKind.Object && custom.TryGetProperty("CloudSaveFolder", out _)
            });
        }
        return all;
    }

    internal sealed record Installed(string Id, string Title, string Folder, string Version, bool Theirs, string? Saves, (string Path, string Arguments)? Extra);
    internal static List<Installed> ReadInstalled(IStoreHost host)
    {
        var file = Path.Combine(AccountFiles.Folder(host, "epic"), "installed.json");
        if (!File.Exists(file)) return [];
        return host.Try(file, () =>
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var all = new List<Installed>();
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                string S(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
                var g = p.Value;
                if (g.TryGetProperty("is_dlc", out var dlc) && dlc.ValueKind == JsonValueKind.True || S(g, "install_path") is not { Length: > 0 } folder || !Directory.Exists(folder)) continue;
                var extra = g.TryGetProperty("prereq_info", out var q) && q.ValueKind == JsonValueKind.Object && S(q, "path") is { Length: > 0 } path ? (path, S(q, "args")) : ((string, string)?)null;
                all.Add(new(p.Name, S(g, "title"), folder, S(g, "version"), S(g, "egl_guid").Length > 0, S(g, "save_path") is { Length: > 0 } s ? s : null, extra));
            }
            return all;
        }) ?? [];
    }
    /// <summary>Starts a game with the account's own sign-in, as Epic's program does. Legendary hands over and then ends.</summary>
    internal static LaunchSpec? Direct(IStoreHost host, string id, string folder)
    {
        var tool = HelperTool.Epic.PathIn(Path.Combine(host.LocalAppData, "Nightglass", "tools"));
        return HasAccount(host) && File.Exists(tool) ? new(LaunchKind.Executable, tool, $"launch {StoreHelpers.Quote(id)}", Path.GetDirectoryName(tool), folder) { Variable = "LEGENDARY_CONFIG_PATH=" + AccountFiles.Folder(host, "epic") } : null;
    }

    public async Task RunAsync(DownloadItem item, Action<DownloadProgress> report, CancellationToken stop)
    {
        if (!SignedIn) throw new DownloadException(DownloadProblem.SignIn, "Nobody is signed in to Epic Games");
        var lines = new ProgressLines(report);
        List<string> arguments = ["-y", "install", item.GameId, "--skip-sdl", "--with-dlcs"];
        if (!item.Update) arguments.AddRange(["--base-path", AccountFiles.Games(item.Drive)]);
        var space = false;
        var r = await Run([.. arguments], line =>
        {
            lines.Read(line);
            if (line.IndexOf("Install path: ", StringComparison.Ordinal) is var i and >= 0) item.Folder = line[(i + 14)..].Trim();
            if (line.Contains("! Failure:", StringComparison.Ordinal) && line.Contains("disk space", StringComparison.OrdinalIgnoreCase)) space = true;
        }, stop: stop);
        stop.ThrowIfCancellationRequested();
        if (space) throw new DownloadException(DownloadProblem.Space, r.Error ?? "Not enough space");
        // The tool also ends without an error code when it was interrupted or refused, so what counts is its list.
        if (r.Code != 0 || ReadInstalled(host).All(g => g.Id != item.GameId)) throw new DownloadException(DownloadProblem.Other, r.Error ?? "The download ended early");
    }
    public Task DiscardAsync(DownloadItem item)
    {
        if (ReadInstalled(host).Any(g => g.Id == item.GameId)) return Task.CompletedTask;
        AccountFiles.DeleteGame(item.Folder);
        var note = Path.Combine(Home, "tmp", SteamDownloads.SafeName(item.GameId) + ".resume");
        AccountFiles.Remove(note);
        return Task.CompletedTask;
    }
    public Func<Task>? Remover(StoreGame game) => ReadInstalled(host).FirstOrDefault(g => g.Id == game.GameId) is not { Theirs: false } ? null : async () =>
    {
        var r = await Run(["-y", "uninstall", game.GameId]);
        if (ReadInstalled(host).Any(g => g.Id == game.GameId)) throw new InvalidOperationException(r.Error ?? "The game could not be removed.");
    };

    public async Task BeforePlayAsync(StoreGame game, CancellationToken stop)
    {
        if (!SignedIn || ReadInstalled(host).FirstOrDefault(g => g.Id == game.GameId) is not { } here) return;
        if (Machine.Linux) UseProton(game.GameId);
        if (!Machine.Linux && here is { Theirs: false, Extra: { } extra } && StoreHelpers.Inside(here.Folder, extra.Path) is { } exe && File.Exists(exe))
            await FirstTime.RunAsync(Home, "epic-" + game.GameId, exe, extra.Arguments, programs);
        if (AccountFiles.ReadOwned(host, StoreId).FirstOrDefault(g => g.Id == game.GameId) is not { CloudSaves: true }) return;
        if (here.Saves is null)
        {
            await Run(["-y", "sync-saves", game.GameId, "--accept-path", "--skip-upload", "--skip-download"], stop: stop); // only finds the folder
            here = ReadInstalled(host).FirstOrDefault(g => g.Id == game.GameId) ?? here;
        }
        if (here.Saves is null) return;
        SaveCopies.Keep(here.Saves, Path.Combine(Home, "save-copies", SteamDownloads.SafeName(game.GameId)), host.Log);
        await Run(["-y", "sync-saves", game.GameId, "--accept-path", "--skip-upload"], stop: stop);
    }
    /// <summary>
    /// Legendary starts a Windows game on Linux through the program named here, and looks for its saves in the folder that
    /// stands for its drive C. Other lines of the file stay.
    /// </summary>
    void UseProton(string id)
    {
        var file = Path.Combine(Home, "config.ini");
        var prefix = Proton.Prefix(host, "epic-" + id);
        Directory.CreateDirectory(Home);
        File.WriteAllText(file, IniFile.Set(File.Exists(file) ? File.ReadAllText(file) : "", id, [("no_wine", "true"), ("wine_prefix", prefix), ("wrapper", $"{Proton.Program} {StoreHelpers.Quote(prefix)}")]));
    }
    public async Task AfterPlayAsync(StoreGame game)
    {
        if (SignedIn && ReadInstalled(host).Any(g => g.Id == game.GameId && g.Saves is not null)) await Run(["-y", "sync-saves", game.GameId, "--accept-path", "--skip-download"]);
    }
}

/// <summary>GOG through gogdl. Its games have no copy protection, so they start on their own.</summary>
public sealed class GogAccount(IStoreHost host, ToolRunner tools, IPrograms programs, HttpClient http, Func<string> language) : IStoreAccount, IGameDownloader
{
    public string StoreId => "gog";
    string Home => AccountFiles.Folder(host, StoreId);
    static string Tokens(IStoreHost host) => Path.Combine(AccountFiles.Folder(host, "gog"), "account.json");
    Task<ToolRunner.Result> Run(string[] arguments, Action<string>? line = null, bool secret = false, CancellationToken stop = default)
    {
        Directory.CreateDirectory(Home);
        return tools.RunAsync(HelperTool.Gog, ["--auth-config-path", Tokens(host), .. arguments], new Dictionary<string, string> { ["GOGDL_CONFIG_PATH"] = Home }, line, secret, stop);
    }

    internal static bool HasAccount(IStoreHost host) => new FileInfo(Tokens(host)) is { Exists: true, Length: > 20 };
    public bool SignedIn => HasAccount(host);
    public string SignInPage => "https://auth.gog.com/auth?client_id=46899977096215655&redirect_uri=https%3A%2F%2Fembed.gog.com%2Fon_login_success%3Forigin%3Dclient&response_type=code&layout=galaxy";
    public string? CodeFrom(string address, string? text)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var at) || at.Host != "embed.gog.com" || at.AbsolutePath != "/on_login_success") return null;
        var code = at.Query.TrimStart('?').Split('&').FirstOrDefault(p => p.StartsWith("code=", StringComparison.Ordinal))?[5..];
        return code is { Length: > 8 } && code.All(c => char.IsLetterOrDigit(c) || c is '-' or '_') ? code : null;
    }
    public async Task SignInAsync(string code, CancellationToken stop = default) { await Run(["auth", "--code", code], secret: true, stop: stop); if (!SignedIn) throw new InvalidOperationException("GOG did not accept the sign-in."); }
    public Task SignOutAsync() { AccountFiles.Remove(Tokens(host)); AccountFiles.Remove(AccountFiles.Owned(host, StoreId)); return Task.CompletedTask; }

    public async Task UpdateListAsync(bool force, CancellationToken stop = default)
    {
        var file = AccountFiles.Owned(host, StoreId);
        if (!SignedIn || !force && AccountFiles.Fresh(file)) return;
        var r = await Run(["auth"], secret: true, stop: stop); // renews the sign-in when it is old
        string token;
        using (var json = JsonDocument.Parse(r.Output.Trim() is { Length: > 0 } t ? t : "null")) token = json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("access_token", out var a) ? a.GetString()! : throw new InvalidOperationException("Sign in to GOG again.");
        var known = AccountFiles.ReadOwned(host, StoreId).ToDictionary(g => g.Id);
        var games = new List<OwnedGame>();
        for (var (page, pages) = (1, 1); page <= pages && page <= 100; page++)
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, "https://embed.gog.com/account/getFilteredProducts?mediaType=1&page=" + page) { Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) } };
            using var answer = await http.SendAsync(ask, stop);
            answer.EnsureSuccessStatusCode();
            var (found, all) = ReadPage(await answer.Content.ReadAsStringAsync(stop));
            pages = all;
            games.AddRange(found.Select(g => known.TryGetValue(g.Id, out var k) && k.Cover is not null ? g with { Cover = k.Cover, Back = k.Back } : g));
        }
        JsonStore.Save(file, games);
        // Tall covers come from GOG's public list of games, one question each, and only for new games.
        var missing = games.Where(g => g.Cover is null).ToList();
        if (missing.Count == 0) return;
        var pictures = new System.Collections.Concurrent.ConcurrentDictionary<string, (string? Cover, string? Back)>();
        await Parallel.ForEachAsync(missing, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = stop }, async (g, c) =>
        {
            try { pictures[g.Id] = ReadPictures(await http.GetStringAsync("https://gamesdb.gog.com/platforms/gog/external_releases/" + g.Id, c)); }
            catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException) { }
        });
        JsonStore.Save(file, games.Select(g => pictures.TryGetValue(g.Id, out var p) ? g with { Cover = p.Cover, Back = p.Back ?? g.Back } : g).ToList());
    }

    internal static (List<OwnedGame> Games, int Pages) ReadPage(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var games = new List<OwnedGame>();
        foreach (var p in doc.RootElement.GetProperty("products").EnumerateArray())
        {
            if (p.TryGetProperty("worksOn", out var on) && on.TryGetProperty("Windows", out var w) && w.ValueKind == JsonValueKind.False) continue;
            if (p.GetProperty("title").GetString() is { Length: > 0 } title)
                games.Add(new(p.GetProperty("id").ToString(), title) { Back = p.TryGetProperty("image", out var i) && i.GetString() is { Length: > 0 } image ? "https:" + image + ".jpg" : null });
        }
        return (games, doc.RootElement.TryGetProperty("totalPages", out var n) ? n.GetInt32() : 1);
    }
    internal static (string? Cover, string? Back) ReadPictures(string json)
    {
        using var doc = JsonDocument.Parse(json);
        string? P(string name) => doc.RootElement.TryGetProperty("game", out var g) && g.ValueKind == JsonValueKind.Object && g.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object && v.TryGetProperty("url_format", out var u) && u.GetString() is { } f && f.StartsWith("https://", StringComparison.Ordinal) ? f.Replace("{formatter}", "").Replace("{ext}", "jpg") : null;
        return (P("vertical_cover"), P("background"));
    }

    /// <summary>A game that LAUNCHR installed. GOG's installer keeps such notes in the registry, gogdl keeps none.</summary>
    public sealed record Installed(string Id, string Title, string Folder) { public List<string> Extras { get; init; } = []; public string? Version { get; init; } }
    static string List(IStoreHost host) => Path.Combine(AccountFiles.Folder(host, "gog"), "installed.json");
    internal static List<Installed> ReadInstalled(IStoreHost host) => File.Exists(List(host)) ? [.. JsonStore.Load(List(host), () => new List<Installed>()).Where(g => Directory.Exists(g.Folder))] : [];

    /// <summary>GOG puts a file beside each game that names its programs.</summary>
    internal static LaunchSpec? Direct(IStoreHost host, string id, string folder) => host.Try("GOG start entry " + id, () =>
    {
        var file = Path.Combine(folder, $"goggame-{id}.info");
        if (!File.Exists(file)) return null;
        using var json = JsonDocument.Parse(File.ReadAllText(file));
        if (!json.RootElement.TryGetProperty("playTasks", out var tasks) || tasks.ValueKind != JsonValueKind.Array) return null;
        string? S(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var files = tasks.EnumerateArray().Where(t => S(t, "type") != "URLTask" && S(t, "path") is not null).ToList();
        var main = files.FirstOrDefault(t => t.TryGetProperty("isPrimary", out var p) && p.ValueKind == JsonValueKind.True);
        if (main.ValueKind == JsonValueKind.Undefined) main = files.FirstOrDefault();
        if (main.ValueKind == JsonValueKind.Undefined || StoreHelpers.Inside(folder, S(main, "path")) is not { } exe || !File.Exists(exe)) return null;
        var at = S(main, "workingDir") is { Length: > 0 } sub ? StoreHelpers.Inside(folder, sub) : null;
        var arguments = S(main, "arguments") ?? "";
        return Machine.Linux ? new LaunchSpec(LaunchKind.Executable, Proton.Program, $"{StoreHelpers.Quote(Proton.Prefix(host, "gog-" + id))} {StoreHelpers.Quote(exe)} {arguments}".TrimEnd(), at ?? folder, folder) : new LaunchSpec(LaunchKind.Executable, exe, arguments, at ?? folder, folder);
    });

    public async Task RunAsync(DownloadItem item, Action<DownloadProgress> report, CancellationToken stop)
    {
        if (!SignedIn) throw new DownloadException(DownloadProblem.SignIn, "Nobody is signed in to GOG");
        var ask = await Run(["info", item.GameId, "--platform", "windows", "--lang", language()], stop: stop);
        string name; List<string> extras = []; string? version = null;
        using (var json = JsonDocument.Parse(ask.Output.IndexOf('{') is var i and >= 0 ? ask.Output[i..] : "{}"))
        {
            if (!json.RootElement.TryGetProperty("folder_name", out var f) || f.GetString() is not { Length: > 0 } folder) throw new DownloadException(ask.Code == 0 ? DownloadProblem.NotStarted : DownloadProblem.Other, ask.Error ?? "GOG offers no files for this game");
            name = folder;
            if (json.RootElement.TryGetProperty("dependencies", out var d) && d.ValueKind == JsonValueKind.Array) extras = [.. d.EnumerateArray().Select(e => e.ToString())];
            if (json.RootElement.TryGetProperty("versionName", out var v)) version = v.ToString();
        }
        var games = AccountFiles.Games(item.Drive);
        // "update" takes the game's folder itself, "download" the folder above it.
        var target = item.Update && item.Folder is { } old ? old : StoreHelpers.Inside(games, name) ?? throw new DownloadException(DownloadProblem.NotStarted, "Unusual folder name " + name);
        item.Folder = target;
        var lines = new ProgressLines(report);
        var space = false;
        string[] arguments = [item.Update ? "update" : "download", item.GameId, "--platform", "windows", "--path", item.Update ? target : games, "--lang", language(), "--with-dlcs", "--support", Path.Combine(Home, "support", item.GameId)];
        if (!item.Update) Directory.CreateDirectory(games);
        var r = await Run(arguments, l => { lines.Read(l); if (l.Contains("Not enough disk space", StringComparison.Ordinal)) space = true; }, stop: stop);
        stop.ThrowIfCancellationRequested();
        if (space || r.Code == 2) throw new DownloadException(DownloadProblem.Space, "Not enough space");
        if (r.Code != 0 || File.Exists(Path.Combine(target, ".gogdl-resume"))) throw new DownloadException(DownloadProblem.Other, r.Error ?? "The download ended early");
        if (Direct(host, item.GameId, target) is null) throw new DownloadException(DownloadProblem.NotStarted, "The files are here, but no program to start was found");
        var all = ReadInstalled(host); all.RemoveAll(g => g.Id == item.GameId);
        JsonStore.Save(List(host), all.Append(new(item.GameId, item.Title, target) { Extras = extras, Version = version }).ToList());
    }
    public Task DiscardAsync(DownloadItem item) { if (ReadInstalled(host).All(g => g.Id != item.GameId)) AccountFiles.DeleteGame(item.Folder); return Task.CompletedTask; }
    public Func<Task>? Remover(StoreGame game) => ReadInstalled(host).FirstOrDefault(g => g.Id == game.GameId) is not { } here ? null : () => Task.Run(() =>
    {
        AccountFiles.DeleteGame(here.Folder);
        AccountFiles.Remove(Path.Combine(Home, "heroic_gogdl", "manifests", game.GameId)); // otherwise the next download would think that the files are there
        JsonStore.Save(List(host), ReadInstalled(host).Where(g => g.Id != game.GameId).ToList());
    });

    /// <summary>Runtimes that a game needs, such as Visual C++. Each is installed once.</summary>
    public async Task BeforePlayAsync(StoreGame game, CancellationToken stop)
    {
        if (Machine.Linux || ReadInstalled(host).FirstOrDefault(g => g.Id == game.GameId) is not { Extras.Count: > 0 } here) return; // Proton brings such runtimes
        var wanted = here.Extras.Where(e => !FirstTime.Done(Home, "gog-" + e)).ToList();
        if (wanted.Count == 0) return;
        var folder = Path.Combine(Home, "runtimes");
        var list = await Run(["redist", "--ids", string.Join(',', wanted), "--path", folder, "--print-manifest"], stop: stop);
        await Run(["redist", "--ids", string.Join(',', wanted), "--path", folder], stop: stop);
        using var json = JsonDocument.Parse(list.Output[Math.Max(0, list.Output.IndexOf('{'))..]);
        foreach (var d in json.RootElement.GetProperty("depots").EnumerateArray())
        {
            var id = d.GetProperty("dependencyId").GetString()!;
            if (!wanted.Contains(id) || !d.TryGetProperty("executable", out var e) || e.GetProperty("path").GetString() is not { } path || !path.StartsWith("__redist", StringComparison.Ordinal)) continue;
            if (StoreHelpers.Inside(folder, path) is { } exe && File.Exists(exe)) await FirstTime.RunAsync(Home, "gog-" + id, exe, e.TryGetProperty("arguments", out var a) ? a.GetString() ?? "" : "", programs);
        }
    }
    public Task AfterPlayAsync(StoreGame game) => Task.CompletedTask;
}

/// <summary>Runs Windows games on Linux, for stores other than Steam.</summary>
static class Proton
{
    /// <summary>Part of LAUNCHR's Linux system. It gets a folder for the game's drive C, the game's program and its arguments.</summary>
    public const string Program = "/usr/libexec/launchr-proton";
    public static string Prefix(IStoreHost host, string game) => Path.Combine(host.LocalAppData, "Nightglass", "prefixes", SteamDownloads.SafeName(game));
}

/// <summary>Changes values in one section of a settings file with [sections] and leaves everything else alone.</summary>
static class IniFile
{
    public static string Set(string text, string section, IReadOnlyList<(string Name, string Value)> values)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n').ToList();
        var at = lines.FindIndex(l => l.Trim() == $"[{section}]");
        if (at < 0) { while (lines.Count > 0 && lines[^1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1); at = lines.Count; lines.Add($"[{section}]"); }
        foreach (var (name, value) in values)
        {
            var end = lines.FindIndex(at + 1, l => l.TrimStart().StartsWith('[')); if (end < 0) end = lines.Count;
            var line = lines.FindIndex(at + 1, end - at - 1, l => l.Split('=')[0].Trim() == name);
            if (line >= 0) lines[line] = $"{name} = {value}"; else lines.Insert(at + 1, $"{name} = {value}");
        }
        return string.Join('\n', lines).TrimEnd('\n') + "\n";
    }
}

/// <summary>Installers that run once before a game's first start. Windows asks for permission.</summary>
static class FirstTime
{
    static string File_(string home) => Path.Combine(home, "first-time.json");
    public static bool Done(string home, string id) => JsonStore.Load(File_(home), () => new List<string>()).Contains(id);
    public static async Task RunAsync(string home, string id, string exe, string arguments, IPrograms programs)
    {
        if (Done(home, id)) return;
        await programs.InstallAsync(exe, arguments);
        JsonStore.Save(File_(home), JsonStore.Load(File_(home), () => new List<string>()).Append(id).ToList()); // asked once, also when it was declined
    }
}

/// <summary>Copies of a save folder from before the cloud's version replaced it. The last three are kept.</summary>
static class SaveCopies
{
    public static void Keep(string folder, string to, Action<string> log)
    {
        try
        {
            var from = new DirectoryInfo(folder);
            if (!from.Exists) return;
            var files = from.EnumerateFiles("*", SearchOption.AllDirectories).Take(5001).ToList();
            if (files.Count is 0 or > 5000 || files.Sum(f => f.Length) > 500L << 20) { if (files.Count > 0) log("The save folder is too large for a copy: " + folder); return; }
            var name = files.Max(f => f.LastWriteTimeUtc).ToString("yyyyMMdd-HHmmss");
            var target = Path.Combine(to, name);
            if (Directory.Exists(target)) return; // nothing new since the last copy
            foreach (var f in files)
            {
                var copy = Path.Combine(target + ".part", Path.GetRelativePath(folder, f.FullName));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                f.CopyTo(copy, true);
            }
            Directory.Move(target + ".part", target);
            foreach (var old in Directory.GetDirectories(to).Order().SkipLast(3)) Directory.Delete(old, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log("Copy of the saves: " + e.Message); }
    }
}
