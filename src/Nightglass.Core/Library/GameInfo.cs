using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Core.Library;

public sealed record Picture(string Small, string Large);
public sealed record NewsItem(string SteamId, string Title, string Text, string Source, DateTimeOffset Date);
public sealed record GameInfo(string? Description, IReadOnlyList<string> Genres, string? Released, int? Score, IReadOnlyList<Picture> Pictures);

/// <summary>Reads the answers of Steam's public pages. They need no account and no key.</summary>
public static partial class SteamPages
{
    public static GameInfo? ReadDetails(string json, string id)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty(id, out var app) || !app.TryGetProperty("data", out var d) || d.ValueKind != JsonValueKind.Object) return null;
        string? Text(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        IEnumerable<JsonElement> List(string name) => d.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];
        return new(
            Text(d, "short_description") is { Length: > 0 } s ? WebUtility.HtmlDecode(s) : null,
            [.. List("genres").Select(g => Text(g, "description")).OfType<string>().Take(3)],
            d.TryGetProperty("release_date", out var r) ? Text(r, "date") : null,
            d.TryGetProperty("metacritic", out var m) && m.ValueKind == JsonValueKind.Object && m.TryGetProperty("score", out var score) && score.TryGetInt32(out var n) ? n : null,
            [.. List("screenshots").Select(p => (Text(p, "path_thumbnail"), Text(p, "path_full"))).Where(p => p.Item1 is not null && p.Item2 is not null).Select(p => new Picture(p.Item1!, p.Item2!)).Take(12)]);
    }

    public static IReadOnlyList<NewsItem> ReadNews(string json, string id)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("appnews", out var news) || !news.TryGetProperty("newsitems", out var items)) return [];
        return [.. items.EnumerateArray().Select(i => new NewsItem(id, WebUtility.HtmlDecode(i.GetProperty("title").GetString() ?? "").Trim(), Plain(i.GetProperty("contents").GetString() ?? ""),
            i.TryGetProperty("feedlabel", out var f) ? f.GetString() ?? "" : "", DateTimeOffset.FromUnixTimeSeconds(i.GetProperty("date").GetInt64()))).Where(n => n.Title.Length > 0)];
    }

    public static int? ReadPlayers(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("response", out var r) && r.TryGetProperty("player_count", out var n) ? n.GetInt32() : null;
    }

    /// <summary>News arrives as BBCode or HTML. Only its text is shown, so nothing in it can act.</summary>
    public static string Plain(string markup)
    {
        var s = Pictures().Replace(markup, "");
        s = Bullets().Replace(s, "\n• ");
        s = Breaks().Replace(s, "\n");
        s = WebUtility.HtmlDecode(Tags().Replace(s, "")).Replace("\r", "").Replace("\\[", "[");
        s = string.Join('\n', s.Split('\n').Select(l => l.Trim()));
        return Gaps().Replace(s, "\n\n").Trim();
    }
    [GeneratedRegex(@"\[img[^\]]*\].*?\[/img\]|\{STEAM_CLAN[A-Z_]*\}\S*|\[previewyoutube.*?\[/previewyoutube\]|<(script|style).*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Pictures();
    [GeneratedRegex(@"\s*(\[\*\]|<li[^>]*>)\s*", RegexOptions.IgnoreCase)] private static partial Regex Bullets();
    [GeneratedRegex(@"\[/(p|h[1-6]|list)\]|<br\s*/?>|</(p|h[1-6]|ul|div)>", RegexOptions.IgnoreCase)] private static partial Regex Breaks();
    [GeneratedRegex(@"(?<!\\)\[/?[a-z*][^\]\n]*\]|<[^>\n]+>", RegexOptions.IgnoreCase)] private static partial Regex Tags();
    [GeneratedRegex(@"\n{3,}")] private static partial Regex Gaps();
}

/// <summary>
/// Pictures, news and player numbers for games that Steam knows. Asks only for the game that is being looked at, keeps the
/// answers on disk, and asks nothing while the switch for downloads is off.
/// </summary>
public sealed class GameInfoLoader(string cacheFolder, Func<bool> allowed, HttpMessageHandler? handler, Action<string> log)
{
    /// <summary>Also used for artwork.</summary>
    public HttpClient Http { get; } = new(handler ?? new SocketsHttpHandler()) { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 12 << 20, DefaultRequestHeaders = { { "User-Agent", Product.Name } } };
    readonly SemaphoreSlim _slots = new(2);
    readonly ConcurrentDictionary<string, (DateTimeOffset At, int? Count)> _players = [];

    public async Task<GameInfo?> DetailsAsync(Game g, string language) => g.SteamId is { } id && Number(id) && await TextAsync($"details-{id}-{language}", $"https://store.steampowered.com/api/appdetails?appids={id}&l={language}", TimeSpan.FromDays(7)) is { } json ? Read(() => SteamPages.ReadDetails(json, id)) : null;
    public async Task<IReadOnlyList<NewsItem>> NewsAsync(Game g, int count = 6) => g.SteamId is { } id && Number(id) && await TextAsync($"news-{id}", $"https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/?appid={id}&count=8&maxlength=0", TimeSpan.FromHours(3)) is { } json ? Read(() => SteamPages.ReadNews(json, id))?.Take(count).ToList() ?? [] : [];
    public async Task<int?> PlayersAsync(Game g)
    {
        if (g.SteamId is not { } id || !Number(id)) return null;
        if (_players.TryGetValue(id, out var known) && DateTimeOffset.UtcNow - known.At < TimeSpan.FromMinutes(5)) return known.Count;
        var json = await FetchAsync($"https://api.steampowered.com/ISteamUserStats/GetNumberOfCurrentPlayers/v1/?appid={id}");
        var count = json is null ? null : Read<int?>(() => SteamPages.ReadPlayers(json));
        _players[id] = (DateTimeOffset.UtcNow, count);
        return count;
    }

    static bool Number(string id) => id.Length is > 0 and < 12 && id.All(char.IsAsciiDigit);
    T? Read<T>(Func<T?> read) { try { return read(); } catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException) { log("Game info: " + e.Message); return default; } }

    async Task<string?> TextAsync(string name, string url, TimeSpan fresh)
    {
        var file = Path.Combine(cacheFolder, name + ".json");
        var kept = File.Exists(file);
        try
        {
            if (kept && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < fresh) return await File.ReadAllTextAsync(file);
            if (await FetchAsync(url) is not { } text) return kept ? await File.ReadAllTextAsync(file) : null; // old news is better than none
            Directory.CreateDirectory(cacheFolder);
            await File.WriteAllTextAsync(file, text);
            return text;
        }
        catch (IOException e) { log("Game info: " + e.Message); return null; }
    }

    async Task<string?> FetchAsync(string url)
    {
        if (!allowed()) return null;
        await _slots.WaitAsync();
        try { return await Http.GetStringAsync(url); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { log($"Game info from {new Uri(url).Host}: {e.Message}"); return null; }
        finally { _slots.Release(); }
    }
}
