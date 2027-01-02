using System.Text.Json;
using Nightglass.Core.Device;
namespace Nightglass.Platform.Linux;

/// <summary>Music and films of other programs. They all answer to the same questions on the session bus (MPRIS).</summary>
static class Players
{
    const string Name = "org.mpris.MediaPlayer2", Place = "/org/mpris/MediaPlayer2";
    static Task<Tool.Answer> Ask(params string[] what) => Tool.RunAsync("busctl", ["--user", "--json=short", .. what], 4);

    public static async Task<(string Bus, MediaNow Now)?> NowAsync()
    {
        var list = await Tool.RunAsync("busctl", ["--user", "list", "--no-legend", "--no-pager"], 4);
        (string, MediaNow)? still = null;
        foreach (var bus in list.Text.Split('\n').Select(l => l.Split(' ')[0]).Where(n => n.StartsWith(Name + ".", StringComparison.Ordinal)))
        {
            if (await Ask("call", bus, Place, "org.freedesktop.DBus.Properties", "GetAll", "s", Name + ".Player") is not { Ok: true } a || Read(a.Text) is not { } p) continue;
            var program = await Ask("get-property", bus, Place, Name, "Identity") is { Ok: true } who ? Text(who.Text) : "";
            var now = (bus, new MediaNow(p.Title, p.Artist, program, p.Playing));
            if (p.Playing) return now; // the one that is heard comes before one that waits
            still ??= now;
        }
        return still;
    }
    public static async Task DoAsync(MediaStep step)
    {
        if (await NowAsync() is not { } p) return;
        await Ask("call", p.Bus, Place, Name + ".Player", step.ToString());
    }

    static string Text(string json) { try { using var j = JsonDocument.Parse(json); return j.RootElement.GetProperty("data").GetString() ?? ""; } catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException) { return ""; } }
    /// <summary>Null when nothing with a title is loaded.</summary>
    internal static (string Title, string Artist, bool Playing)? Read(string json)
    {
        try
        {
            using var j = JsonDocument.Parse(json);
            var all = j.RootElement.GetProperty("data")[0];
            if (!all.TryGetProperty("Metadata", out var m) || !m.GetProperty("data").TryGetProperty("xesam:title", out var t) || t.GetProperty("data").GetString() is not { Length: > 0 } title) return null;
            var artist = m.GetProperty("data").TryGetProperty("xesam:artist", out var by) && by.GetProperty("data") is { ValueKind: JsonValueKind.Array } names ? string.Join(", ", names.EnumerateArray().Select(n => n.GetString())) : "";
            return (title, artist, all.TryGetProperty("PlaybackStatus", out var s) && s.GetProperty("data").GetString() == "Playing");
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException) { return null; }
    }
}
