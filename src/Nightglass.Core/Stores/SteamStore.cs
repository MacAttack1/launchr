using System.Globalization;
using System.Text.Json;
using Nightglass.Contracts;
namespace Nightglass.Core.Stores;

public sealed class SteamStore : IStoreProvider
{
    public string Id => "steam";
    public string DisplayName => "Steam";
    static readonly HashSet<string> Tools = ["228980"]; // Steamworks Common Redistributables

    static string? Root(IStoreHost host) =>
        new[] { host.RegistryValue(@"HKCU\Software\Valve\Steam", "SteamPath"), host.RegistryValue(@"HKLM32\SOFTWARE\Valve\Steam", "InstallPath") }
            .FirstOrDefault(p => p is not null && Directory.Exists(p));

    public bool IsPresent(IStoreHost host) => Root(host) is not null;
    public LaunchSpec? OpenClient(IStoreHost host) =>
        Root(host) is { } root ? StoreHelpers.Client(Path.Combine(root, "steam.exe"), "-gamepadui") : null;

    public IEnumerable<StoreGame> FindInstalledGames(IStoreHost host)
    {
        if (Root(host) is not { } root) yield break;
        var usage = ReadUsage(host, root);
        var achievements = ReadAchievements(host, root);
        foreach (var library in Libraries(host, root))
        {
            var apps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var manifest in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
                if (host.Try(manifest, () => ReadGame(root, apps, manifest, usage)) is { } game) yield return game with { Achievements = achievements.GetValueOrDefault(game.GameId) };
        }
    }

    static IEnumerable<string> Libraries(IStoreHost host, string root)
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
        return new(Id, id, name, new(LaunchKind.Uri, $"steam://rungameid/{id}", ProcessRoot: directory))
        {
            InstallDirectory = directory,
            State = downloading ? InstallState.Downloading : installed && (flags & 2) == 0 ? InstallState.Installed : InstallState.UpdateRequired,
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
