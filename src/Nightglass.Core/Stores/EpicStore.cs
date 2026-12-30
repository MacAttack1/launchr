using System.Text;
using System.Text.Json;
using Nightglass.Contracts;
namespace Nightglass.Core.Stores;

public sealed class EpicStore : IStoreProvider
{
    public string Id => "epic";
    public string DisplayName => "Epic Games";
    static string Data(IStoreHost h) => Path.Combine(h.ProgramData, "Epic", "EpicGamesLauncher", "Data");

    // The data folder appears only after the first start, so a fresh install is recognised by its program.
    static string? Program(IStoreHost h) => StoreHelpers.FirstFile(
        [StoreHelpers.CommandPath(h.RegistryValue(@"HKLM64\SOFTWARE\Classes\com.epicgames.launcher\shell\open\command", "")),
         .. h.DriveRoots.Select(d => Path.Combine(d, "Program Files (x86)", "Epic Games", "Launcher", "Portal", "Binaries", "Win64", "EpicGamesLauncher.exe"))]);

    public bool IsPresent(IStoreHost host) => Directory.Exists(Data(host)) || Program(host) is not null;
    public LaunchSpec? OpenClient(IStoreHost host) => StoreHelpers.Client(Program(host), root: ClientFolder(Program(host))) ?? (IsPresent(host) ? new(LaunchKind.Uri, "com.epicgames.launcher://store/library") : null);

    // ...\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe: its helpers are elsewhere below Launcher.
    static string? ClientFolder(string? exe) { for (var d = Path.GetDirectoryName(exe); d is not null; d = Path.GetDirectoryName(d)) if (Path.GetFileName(d) == "Launcher") return d; return null; }

    public bool ListsOwnedGames => true;
    public IEnumerable<StoreGame> FindOwnedGames(IStoreHost host)
    {
        foreach (var (item, entry) in ReadCatalog(host))
            if (host.Try("Epic catalogue entry " + item, () => ReadOwned(item, entry)) is { } game) yield return game;
    }

    StoreGame? ReadOwned(string item, JsonElement e)
    {
        string? S(JsonElement j, string name) => j.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        // Add-ons name their main game, and engine content has other categories.
        if (e.TryGetProperty("mainGameItem", out var main) && main.ValueKind == JsonValueKind.Object) return null;
        if (!e.TryGetProperty("categories", out var cats) || cats.ValueKind != JsonValueKind.Array || !cats.EnumerateArray().Any(c => c.ValueKind == JsonValueKind.Object && S(c, "path") == "games")) return null;
        if (!e.TryGetProperty("releaseInfo", out var releases) || releases.ValueKind != JsonValueKind.Array) return null;
        var app = releases.EnumerateArray().Select(r => S(r, "appId")).FirstOrDefault(a => a is { Length: > 0 });
        if (app is null || S(e, "title") is not { Length: > 0 } title || S(e, "namespace") is not { Length: > 0 } ns) return null;
        return new(Id, app, title, new(LaunchKind.Uri, $"com.epicgames.launcher://apps/{Uri.EscapeDataString(ns)}%3A{Uri.EscapeDataString(item)}%3A{Uri.EscapeDataString(app)}?action=install"))
        { State = InstallState.NotInstalled, Description = S(e, "description"), CoverUrl = Image(e, "DieselGameBoxTall"), BackgroundUrl = Image(e, "DieselGameBox") };
    }

    public IEnumerable<StoreGame> FindInstalledGames(IStoreHost host)
    {
        var manifests = Path.Combine(Data(host), "Manifests");
        if (!Directory.Exists(manifests)) yield break;
        var catalog = ReadCatalog(host);
        foreach (var file in Directory.EnumerateFiles(manifests, "*.item"))
            if (host.Try(file, () => ReadGame(file, catalog)) is { } game) yield return game;
    }

    StoreGame? ReadGame(string file, Dictionary<string, JsonElement> catalog)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var j = doc.RootElement;
        string? S(string name) => j.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        bool B(string name) => j.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        if (S("AppName") is not { } app || S("DisplayName") is not { } title) return null;
        // Add-ons and engine components have manifests too.
        if (S("MainGameAppName") is { Length: > 0 } main && main != app) return null;
        if (j.TryGetProperty("AppCategories", out var cats) && cats.ValueKind == JsonValueKind.Array &&
            !cats.EnumerateArray().Any(c => c.GetString() == "games")) return null;
        var (ns, item) = (S("CatalogNamespace"), S("CatalogItemId"));
        var key = ns is { Length: > 0 } && item is { Length: > 0 }
            ? $"{Uri.EscapeDataString(ns)}%3A{Uri.EscapeDataString(item)}%3A{Uri.EscapeDataString(app)}" : Uri.EscapeDataString(app);
        catalog.TryGetValue(item ?? "", out var entry);
        return new(Id, app, title, new(LaunchKind.Uri, $"com.epicgames.launcher://apps/{key}?action=launch&silent=true", ProcessRoot: S("InstallLocation")))
        {
            InstallDirectory = S("InstallLocation"),
            State = B("bIsIncompleteInstall") ? InstallState.UpdateRequired : InstallState.Installed,
            Description = entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("description", out var d) ? d.GetString() : null,
            CoverUrl = Image(entry, "DieselGameBoxTall"),
            BackgroundUrl = Image(entry, "DieselGameBox"),
        };
    }

    static string? Image(JsonElement entry, string type)
    {
        if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("keyImages", out var images) || images.ValueKind != JsonValueKind.Array) return null;
        foreach (var i in images.EnumerateArray())
            if (i.TryGetProperty("type", out var t) && t.GetString() == type && i.TryGetProperty("url", out var u)) return u.GetString();
        return null;
    }

    // Epic caches catalogue entries as base64-encoded JSON.
    static Dictionary<string, JsonElement> ReadCatalog(IStoreHost host)
    {
        var result = new Dictionary<string, JsonElement>();
        var file = Path.Combine(Data(host), "Catalog", "catcache.bin");
        if (!File.Exists(file)) return result;
        host.Try(file, () =>
        {
            using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(File.ReadAllText(file).Trim())));
            foreach (var e in doc.RootElement.EnumerateArray())
                if (e.TryGetProperty("id", out var id) && id.GetString() is { } key) result[key] = e.Clone();
            return result;
        });
        return result;
    }
}
