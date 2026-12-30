using Nightglass.Core.Infrastructure;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
namespace Nightglass.Core.Themes;

public enum ThemeProblem { NotATheme, TooNew, TooLarge, BadPicture }
public sealed class ThemeException(ThemeProblem problem) : Exception(problem.ToString()) { public ThemeProblem Problem => problem; }

/// <summary>
/// The themes that the user made or got from somebody. A shared theme is one .launchrtheme file: a zip with theme.json and at
/// most one picture. Only those two entries are ever read, their size is limited, and nothing in them is a path or a program.
/// </summary>
public sealed class ThemeStore(string folder, Action<string> log)
{
    public const string Extension = ".launchrtheme";
    /// <summary>Files from before the product had this name can still be imported.</summary>
    const string EarlierExtension = ".ngtheme", EarlierMark = "nightglassTheme";
    public static bool IsThemeFile(string file) => Path.GetExtension(file).ToLowerInvariant() is Extension or EarlierExtension;
    const string Mark = "launchrTheme";
    const int Format = 1, MostText = 64 << 10, MostPicture = 20 << 20, MostPixels = 8192;
    static readonly string[] Pictures = [".jpg", ".png"];
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) } };

    public IReadOnlyList<Theme> List()
    {
        if (!Directory.Exists(folder)) return [];
        var all = new List<Theme>();
        foreach (var file in Directory.EnumerateFiles(folder, "*.json").Order())
            try { all.Add(Place(Read(File.ReadAllBytes(file)), Path.GetFileNameWithoutExtension(file))); }
            catch (Exception e) when (e is ThemeException or IOException or UnauthorizedAccessException) { log($"Theme {Path.GetFileName(file)}: {e.Message}"); }
        return [.. all.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
    public Theme? Find(string id) => BuiltInThemes.All.FirstOrDefault(t => t.Id == id) ?? List().FirstOrDefault(t => t.Id == id);
    Theme Place(Theme t, string id) => t with { Id = id, Own = true, Picture = PictureOf(id) };
    string? PictureOf(string id) => Pictures.Select(e => Path.Combine(folder, id + e)).FirstOrDefault(File.Exists);
    static bool Ours(string id) => id.StartsWith("my-", StringComparison.Ordinal) && id.Length < 48 && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    /// <summary>Keeps a theme. One that is not the user's own yet becomes a new one.</summary>
    /// <param name="picture">A picture to copy, "" to have none, or null to leave it as it is.</param>
    public Theme Save(Theme theme, string? picture = null)
    {
        Directory.CreateDirectory(folder);
        var id = theme.Own && Ours(theme.Id) ? theme.Id : "my-" + Guid.NewGuid().ToString("N")[..12];
        var from = picture ?? theme.Picture;
        byte[]? bytes = null;
        if (from is { Length: > 0 } && from != PictureOf(id))
        {
            if (new FileInfo(from).Length > MostPicture) throw new ThemeException(ThemeProblem.TooLarge);
            bytes = File.ReadAllBytes(from);
            _ = KindOf(bytes) ?? throw new ThemeException(ThemeProblem.BadPicture);
        }
        Write(id, theme.Repaired(), bytes, drop: from is null or "");
        return Place(theme.Repaired(), id);
    }
    void Write(string id, Theme theme, byte[]? picture, bool drop)
    {
        if (picture is not null || drop) foreach (var e in Pictures) File.Delete(Path.Combine(folder, id + e));
        if (picture is not null) File.WriteAllBytes(Path.Combine(folder, id + KindOf(picture)), picture);
        var file = Path.Combine(folder, id + ".json");
        File.WriteAllText(file + ".tmp", Write(theme));
        File.Move(file + ".tmp", file, true);
    }
    public void Delete(Theme theme)
    {
        if (!theme.Own || !Ours(theme.Id)) return;
        foreach (var e in Pictures.Append(".json")) if (File.Exists(Path.Combine(folder, theme.Id + e))) File.Delete(Path.Combine(folder, theme.Id + e));
    }

    static string Write(Theme t)
    {
        var node = JsonSerializer.SerializeToNode(t, Json)!.AsObject();
        node.Insert(0, Mark, Format);
        return node.ToJsonString(Json);
    }
    /// <summary>Colours that are missing or wrong are replaced; a file that is something else is refused.</summary>
    internal static Theme Read(byte[] json)
    {
        if (json.Length > MostText) throw new ThemeException(ThemeProblem.TooLarge);
        try
        {
            var o = JsonNode.Parse(json.AsSpan().StartsWith("\uFEFF"u8) ? json.AsSpan(3) : json, documentOptions: new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }) as JsonObject;
            if ((o?[Mark] ?? o?[EarlierMark]) is not JsonValue v || !v.TryGetValue(out int format)) throw new ThemeException(ThemeProblem.NotATheme);
            if (format > Format) throw new ThemeException(ThemeProblem.TooNew);
            foreach (var word in new[] { "layout", "font" }) if (o![word] is JsonValue w && w.TryGetValue(out string? s) && s.Equals(Product.Name, StringComparison.OrdinalIgnoreCase)) o[word] = Product.Id; // its own style has two names
            return o.Deserialize<Theme>(Json)!.Repaired();
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException) { throw new ThemeException(ThemeProblem.NotATheme); }
    }

    /// <summary>Takes in a theme file, or a theme.json by itself.</summary>
    public Theme Import(string file)
    {
        if (new FileInfo(file).Length > MostPicture + (1 << 20)) throw new ThemeException(ThemeProblem.TooLarge);
        Theme theme; byte[]? picture = null;
        if (Path.GetExtension(file).Equals(".json", StringComparison.OrdinalIgnoreCase)) theme = Read(File.ReadAllBytes(file));
        else
            try
            {
                using var zip = ZipFile.OpenRead(file);
                theme = Read(Content(zip.GetEntry("theme.json") ?? throw new ThemeException(ThemeProblem.NotATheme), MostText));
                if ((zip.GetEntry("picture.jpg") ?? zip.GetEntry("picture.png")) is { } entry)
                {
                    picture = Content(entry, MostPicture);
                    if (KindOf(picture) is null) throw new ThemeException(ThemeProblem.BadPicture);
                }
            }
            catch (InvalidDataException) { throw new ThemeException(ThemeProblem.NotATheme); }
        Directory.CreateDirectory(folder);
        var known = List().FirstOrDefault(t => t.Name == theme.Name && t.Author == theme.Author); // a newer version of the same
        var id = known?.Id ?? "my-" + Guid.NewGuid().ToString("N")[..12];
        Write(id, theme, picture, drop: true);
        log($"Theme {theme.Name} was imported");
        return Place(theme, id);
    }
    // The size in a zip's list can be wrong, so what is really read is counted.
    static byte[] Content(ZipArchiveEntry entry, int most)
    {
        using var from = entry.Open();
        using var to = new MemoryStream();
        var part = new byte[1 << 16];
        for (int n; (n = from.Read(part)) > 0;) { if (to.Length + n > most) throw new ThemeException(ThemeProblem.TooLarge); to.Write(part, 0, n); }
        return to.ToArray();
    }

    /// <summary>Writes the theme as one file to give away. Returns its path.</summary>
    public string Export(Theme theme, string into)
    {
        Directory.CreateDirectory(into);
        var name = new string([.. theme.Name.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-')]).Trim() is { Length: > 0 } n ? n : "Theme";
        var file = Path.Combine(into, name + Extension);
        for (var i = 2; File.Exists(file); i++) file = Path.Combine(into, $"{name} {i}{Extension}");
        using var zip = ZipFile.Open(file, ZipArchiveMode.Create);
        using (var w = new StreamWriter(zip.CreateEntry("theme.json").Open())) w.Write(Write(theme));
        if (theme.Picture is { } p) zip.CreateEntryFromFile(p, "picture" + Path.GetExtension(p).ToLowerInvariant(), CompressionLevel.NoCompression);
        return file;
    }

    /// <summary>Theme files in these folders, the newest first. Subfolders are not searched.</summary>
    public static IReadOnlyList<string> Look(IEnumerable<string> folders)
    {
        var found = new List<FileInfo>();
        foreach (var f in folders.Distinct(StringComparer.OrdinalIgnoreCase))
            try { if (Directory.Exists(f)) found.AddRange(new DirectoryInfo(f).EnumerateFiles().Where(i => IsThemeFile(i.Name))); if (File.Exists(Path.Combine(f, "theme.json"))) found.Add(new(Path.Combine(f, "theme.json"))); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // a drive that was taken out
        return [.. found.OrderByDescending(f => f.LastWriteTimeUtc).Take(60).Select(f => f.FullName)];
    }

    /// <summary>".jpg" or ".png" by what the file really is, or null when it is neither or far too large to show.</summary>
    internal static string? KindOf(byte[] b)
    {
        static int Two(byte[] b, int i) => b[i] << 8 | b[i + 1];
        static bool Fine(int w, int h) => w is > 0 and <= MostPixels && h is > 0 and <= MostPixels;
        if (b.Length > 33 && b.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return Two(b, 16) == 0 && Two(b, 20) == 0 && Fine(Two(b, 18), Two(b, 22)) ? ".png" : null;
        if (b.Length < 12 || b[0] != 0xFF || b[1] != 0xD8) return null;
        for (var i = 2; i + 9 < b.Length && b[i] == 0xFF;)
        {
            if (b[i + 1] is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC)) return Fine(Two(b, i + 7), Two(b, i + 5)) ? ".jpg" : null;
            i += b[i + 1] == 0xFF ? 1 : 2 + Two(b, i + 2);
        }
        return null;
    }
}
