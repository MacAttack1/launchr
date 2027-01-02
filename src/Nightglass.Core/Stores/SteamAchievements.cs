using System.Text.Json;
using Nightglass.Contracts;
namespace Nightglass.Core.Stores;

/// <param name="When">Null while it is not reached.</param>
public sealed record Achievement(string Name, string Text, string? Picture, DateTimeOffset? When, bool Reached);

/// <summary>Steam keeps the achievements of each game that its library has shown in a file of its own. It is only read.</summary>
public static class SteamAchievements
{
    public static IReadOnlyList<Achievement> Read(IStoreHost host, string app)
    {
        if (app.Length == 0 || !app.All(char.IsAsciiDigit) || SteamStore.Root(host) is not { } root || Path.Combine(root, "userdata") is var users && !Directory.Exists(users)) return [];
        var file = Directory.EnumerateDirectories(users).Select(d => Path.Combine(d, "config", "librarycache", app + ".json")).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        if (file is null) return [];
        try { using var json = JsonDocument.Parse(File.ReadAllText(file)); return Parse(json.RootElement); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException) { host.Log($"Achievements of {app}: {e.Message}"); return []; }
    }

    static List<Achievement> Parse(JsonElement all)
    {
        var found = new Dictionary<string, Achievement>();
        foreach (var part in all.EnumerateArray())
        {
            if (part.GetArrayLength() < 2 || part[0].GetString() != "achievements" || !part[1].TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) continue;
            foreach (var list in new[] { "vecHighlight", "vecAchievedHidden", "vecUnachieved" })
            {
                if (!data.TryGetProperty(list, out var some) || some.ValueKind != JsonValueKind.Array) continue;
                foreach (var a in some.EnumerateArray())
                {
                    string S(string n) => a.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
                    bool B(string n) => a.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
                    var at = a.TryGetProperty("rtUnlocked", out var t) && t.TryGetInt64(out var s) && s > 0 ? DateTimeOffset.FromUnixTimeSeconds(s) : (DateTimeOffset?)null;
                    var reached = B("bAchieved") || at is not null;
                    if (S("strName") == "" || B("bHidden") && !reached) continue; // a secret stays one
                    var picture = S("strImage");
                    found.TryAdd(S("strID") is { Length: > 0 } id ? id : S("strName"), new(S("strName"), S("strDescription"), picture.StartsWith("https://", StringComparison.Ordinal) ? picture : null, at, reached));
                }
            }
        }
        return [.. found.Values.OrderByDescending(a => a.Reached).ThenByDescending(a => a.When)];
    }
}
