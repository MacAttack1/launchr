using System.Security.Cryptography;
using System.Text.Json;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Core.Updates;

/// <summary>A published version that this device can install.</summary>
public sealed record Release(Version Version, string Notes, Uri Package, long Size, string Sha256)
{
    public const long MaxSize = 600L << 20;

    /// <summary>
    /// Reads GitHub's "latest release" answer. Null when it is not newer or has no usable package.
    /// The download must come from this project's own releases, and GitHub's SHA-256 must be there to check it against.
    /// </summary>
    public static Release? Read(string json, Version current)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        if (Flag(r, "draft") || Flag(r, "prerelease")) return null;
        if (!Version.TryParse(Text(r, "tag_name")?.TrimStart('v'), out var parsed)) return null;
        var version = Product.Trim(parsed);
        if (version <= Product.Trim(current)) return null;
        if (!r.TryGetProperty("assets", out var assets)) return null;
        foreach (var a in assets.EnumerateArray())
        {
            if (Text(a, "name") != $"{Product.Name}-{version}.zip") continue;
            var size = a.GetProperty("size").GetInt64();
            if (Text(a, "digest") is not { } digest || !digest.StartsWith("sha256:", StringComparison.Ordinal) || digest.Length != 71 || size is <= 0 or > MaxSize) return null;
            var url = Text(a, "browser_download_url") ?? "";
            if (!Product.Repositories.Any(r => url.StartsWith($"https://github.com/{r}/releases/download/", StringComparison.OrdinalIgnoreCase))) return null;
            return new(version, Text(r, "body")?.Trim() ?? "", new(url), size, digest[7..].ToUpperInvariant());
        }
        return null;
    }

    public bool Matches(Stream file) => Convert.ToHexString(SHA256.HashData(file)) == Sha256;

    static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
