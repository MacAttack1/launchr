using System.Globalization;
using System.Text.Json;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Core.Stores;

public sealed class SteamStore : IStoreProvider
{
    public string Id => "steam";
    public string DisplayName => "Steam";
    static readonly HashSet<string> Tools = ["228980"]; // Steamworks Common Redistributables

    internal static string? Root(IStoreHost host) =>
        new[] { host.RegistryValue(@"HKCU\Software\Valve\Steam", "SteamPath"), host.RegistryValue(@"HKLM32\SOFTWARE\Valve\Steam", "InstallPath") }
            .FirstOrDefault(p => p is not null && Directory.Exists(p));

    /// <summary>On Linux the system's own start script, which also puts Steam into the user's folder at the first start.</summary>
    internal static string Program(string root) => Machine.Linux ? "/usr/bin/steam" : Path.Combine(root, "steam.exe");

    public bool IsPresent(IStoreHost host) => Root(host) is not null;
    public LaunchSpec? OpenClient(IStoreHost host) =>
        Root(host) is { } root ? StoreHelpers.Client(Program(root), NormalWindow + " steam://open/games", root) : null;
    // Overrides "start in Big Picture" in Steam's own settings for this start only.
    internal const string NormalWindow = "-nobigpicture";

    public bool ListsOwnedGames => true;
    /// <summary>Steam notes which game it runs, also one that was not started from LAUNCHR. Closing Steam would end that game.</summary>
    internal static bool Playing(IStoreHost host) => host.RegistryValue(@"HKCU\Software\Valve\Steam", "RunningAppID") is { } id && id != "0";
    public (LaunchSpec Quit, LaunchSpec Restart)? WriteList(IStoreHost host)
    {
        if (Playing(host) || Root(host) is not { } root || !SignedIn(host, root) || Owned(host, root).Count > 0) return null;
        var exe = Program(root);
        // Closing Steam would interrupt a download.
        if (FindInstalledGames(host).Any(g => g.State == InstallState.Downloading || g.DownloadProgress is not null)) return null;
        return StoreHelpers.Client(exe, "-shutdown", root) is { } quit && StoreHelpers.Client(exe, "-silent " + NormalWindow, root) is { } start ? (quit, start) : null;
    }

    internal static bool SignedIn(IStoreHost host, string root)
    {
        var file = Path.Combine(root, "config", "loginusers.vdf");
        return File.Exists(file) && host.Try(file, () => Vdf.Parse(File.ReadAllText(file))["users"]) is { Children.Count: > 0 };
    }

    (string Stamp, List<SteamApp> Apps)? _owned;
    internal List<SteamApp> Owned(IStoreHost host, string root)
    {
        var cache = Path.Combine(root, "appcache");
        var parts = Path.Combine(cache, "appinfo");
        var stamp = StoreHelpers.Stamp([Path.Combine(cache, "packageinfo.vdf"), Path.Combine(cache, "appinfo.vdf"), .. Directory.Exists(parts) ? Directory.GetFiles(parts) : []]);
        if (_owned is { } known && known.Stamp == stamp) return known.Apps;
        // While Steam writes the files they cannot be read. The last good list then stays until they have changed again.
        var apps = host.Try("Steam's list of owned games", () => SteamAccount.Read(root, host.Log)) ?? _owned?.Apps ?? [];
        _owned = (stamp, apps);
        return apps;
    }

    public IEnumerable<StoreGame> FindOwnedGames(IStoreHost host)
    {
        if (Root(host) is not { } root || !SignedIn(host, root)) yield break;
        var usage = ReadUsage(host, root);
        foreach (var app in Owned(host, root))
        {
            if (Tools.Contains(app.Id)) continue;
            var known = usage.TryGetValue(app.Id, out var u);
            yield return new(Id, app.Id, app.Name, new(LaunchKind.Executable, Program(root), $"{NormalWindow} steam://install/{app.Id}", root))
            {
                State = InstallState.NotInstalled,
                CoverPath = Art(root, app.Id, "library_600x900.jpg"), CoverUrl = Address(app.Id, app.Cover, "library_600x900.jpg"),
                BackgroundPath = Art(root, app.Id, "library_hero.jpg"), BackgroundUrl = Address(app.Id, app.Hero, "library_hero.jpg"),
                Playtime = known ? u.Item1 : null, LastPlayed = known ? u.Item2 : null,
            };
        }
    }

    static string Address(string id, string? path, string usual) => $"https://shared.steamstatic.com/store_item_assets/steam/apps/{id}/{path ?? usual}";

    public IEnumerable<StoreGame> FindInstalledGames(IStoreHost host)
    {
        if (Root(host) is not { } root) yield break;
        // Newer games keep their pictures under names that only Steam's own list knows.
        var known = SignedIn(host, root) ? Owned(host, root).DistinctBy(a => a.Id).ToDictionary(a => a.Id) : [];
        var usage = ReadUsage(host, root);
        var achievements = ReadAchievements(host, root);
        foreach (var library in Libraries(host, root))
        {
            var apps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var manifest in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
                if (host.Try(manifest, () => ReadGame(root, apps, manifest, usage)) is { } game)
                {
                    // Steam stores pictures on this PC only once its own library window has shown the game, which never happens
                    // while it works in the background. So an installed game needs the addresses just like one that is not here.
                    var app = known.GetValueOrDefault(game.GameId);
                    yield return game with { Achievements = achievements.GetValueOrDefault(game.GameId), CoverUrl = Address(game.GameId, app?.Cover, "library_600x900.jpg"), BackgroundUrl = Address(game.GameId, app?.Hero, "library_hero.jpg") };
                }
        }
    }

    internal static IEnumerable<string> Libraries(IStoreHost host, string root)
    {
        var found = new List<string> { root };
        var file = StoreHelpers.FirstFile(Path.Combine(root, "steamapps", "libraryfolders.vdf"), Path.Combine(root, "config", "libraryfolders.vdf"));
        if (file is not null && host.Try(file, () => Vdf.Parse(File.ReadAllText(file))["libraryfolders"]) is { } folders)
            found.AddRange(folders.Children.Values.Select(f => f.Text("path") ?? f.Value).OfType<string>());
        return found.Select(p => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p))).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    StoreGame? ReadGame(string root, string apps, string manifest, Dictionary<string, (TimeSpan, DateTimeOffset?)> usage)
    {
        var app = Vdf.Parse(File.ReadAllText(manifest))["AppState"];
        if (app?.Text("appid") is not { } id || Tools.Contains(id) || app.Text("name") is not { Length: > 0 } name) return null;
        if (name.StartsWith("Proton ", StringComparison.Ordinal) || name.StartsWith("Steam Linux Runtime", StringComparison.Ordinal)) return null;
        var flags = int.TryParse(app.Text("StateFlags"), out var f) ? f : 0;
        double.TryParse(app.Text("BytesToDownload"), CultureInfo.InvariantCulture, out var total);
        double.TryParse(app.Text("BytesDownloaded"), CultureInfo.InvariantCulture, out var done);
        var installed = (flags & 4) != 0;
        var downloading = total > 0 && done < total;
        var directory = Path.Combine(apps, "common", app.Text("installdir") ?? "");
        var known = usage.TryGetValue(id, out var u);
        return new(Id, id, name, // Without -silent Steam opens its own window when it was not running yet. Arguments after the number go to the game.
            new(LaunchKind.Executable, Program(root), $"-silent {NormalWindow} -applaunch {id}", root, directory))
        {
            InstallDirectory = directory,
            State = !installed ? InstallState.Downloading : downloading || (flags & 2) != 0 ? InstallState.UpdateRequired : InstallState.Installed,
            DownloadProgress = downloading ? done / total : null,
            CoverPath = Art(root, id, "library_600x900.jpg"),
            BackgroundPath = Art(root, id, "library_hero.jpg"),
            Playtime = known ? u.Item1 : null,
            LastPlayed = known ? u.Item2 : null,
        };
    }

    // Steam has used three layouts: {id}_name, {id}/name and {id}/{hash}/name.
    static string? Art(string root, string id, string name)
    {
        var cache = Path.Combine(root, "appcache", "librarycache");
        var folder = Path.Combine(cache, id);
        return StoreHelpers.FirstFile(Path.Combine(folder, name), Path.Combine(cache, $"{id}_{name}"))
            ?? (Directory.Exists(folder) ? Directory.EnumerateFiles(folder, name, SearchOption.AllDirectories).FirstOrDefault() : null);
    }

    /// <summary>Steam keeps a summary of the signed-in player's achievements for its own library view.</summary>
    static Dictionary<string, AchievementCount> ReadAchievements(IStoreHost host, string root)
    {
        var result = new Dictionary<string, AchievementCount>();
        var users = Path.Combine(root, "userdata");
        if (!Directory.Exists(users)) return result;
        var file = Directory.EnumerateDirectories(users).Select(d => Path.Combine(d, "config", "librarycache", "achievement_progress.json"))
            .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        if (file is null) return result;
        host.Try(file, () =>
        {
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            foreach (var entry in json.RootElement.GetProperty("mapCache").EnumerateArray())
                if (entry[1].TryGetProperty("total", out var total) && total.GetInt32() is > 0 and var all && entry[1].TryGetProperty("unlocked", out var unlocked))
                    result[entry[0].ToString()] = new(Math.Min(unlocked.GetInt32(), all), all);
            return result;
        });
        return result;
    }

    static Dictionary<string, (TimeSpan, DateTimeOffset?)> ReadUsage(IStoreHost host, string root)
    {
        var result = new Dictionary<string, (TimeSpan, DateTimeOffset?)>();
        var users = Path.Combine(root, "userdata");
        if (!Directory.Exists(users)) return result;
        // The most recently written config belongs to the account that is signed in now.
        var file = Directory.EnumerateDirectories(users).Select(d => Path.Combine(d, "config", "localconfig.vdf"))
            .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        if (file is null) return result;
        var apps = host.Try(file, () => Vdf.Parse(File.ReadAllText(file)).Path("UserLocalConfigStore", "Software", "Valve", "Steam", "apps"));
        foreach (var (id, app) in apps?.Children ?? new Dictionary<string, Vdf>())
        {
            var minutes = double.TryParse(app.Text("Playtime"), CultureInfo.InvariantCulture, out var m) ? m : 0;
            var last = long.TryParse(app.Text("LastPlayed"), out var t) && t > 0 ? DateTimeOffset.FromUnixTimeSeconds(t) : (DateTimeOffset?)null;
            result[id] = (TimeSpan.FromMinutes(minutes), last);
        }
        return result;
    }
}
