using Nightglass.Core.Infrastructure;
using Nightglass.Core.Themes;
namespace Nightglass.Core.Music;

/// <summary>What is to be heard: a piece of Nightglass or a file of the user's own.</summary>
public sealed record MusicWish(Tune Tune, string? File, double Loud);

/// <summary>Which music belongs to a theme. A theme names its own, and the user can choose something else for it.</summary>
public sealed class MusicChoice(AppSettings settings, string folder)
{
    public static readonly string[] Kinds = [".mp3", ".m4a", ".aac", ".flac", ".wav", ".wma"];
    const long Largest = 400L << 20;

    /// <summary>Null while the user has chosen nothing, "None" or the name of a piece, or a file.</summary>
    public string? Of(Theme theme) => settings.ThemeMusic.GetValueOrDefault(theme.Id);
    public string? FileOf(Theme theme) => Of(theme) is { } c && c.StartsWith("file:", StringComparison.Ordinal) && Path.Combine(folder, Path.GetFileName(c[5..])) is var f && File.Exists(f) ? f : null;
    public Tune TuneOf(Theme theme) => Enum.TryParse<Tune>(Of(theme), out var t) && Enum.IsDefined(t) ? t : theme.Music;
    public MusicWish? Wish(Theme theme) => !settings.Music || settings.MusicVolume <= 0 ? null
        : FileOf(theme) is { } f ? new(Tune.None, f, settings.MusicVolume / 100.0) : TuneOf(theme) is var t && t != Tune.None ? new(t, null, settings.MusicVolume / 100.0) : null;

    public void Choose(Theme theme, Tune? tune) { if (tune is { } t) settings.ThemeMusic[theme.Id] = t.ToString(); else settings.ThemeMusic.Remove(theme.Id); Sweep(); }

    /// <summary>Keeps a copy, so that the music stays when the stick is taken out.</summary>
    public void Choose(Theme theme, string file)
    {
        if (!Kinds.Contains(Path.GetExtension(file).ToLowerInvariant()) || new FileInfo(file).Length > Largest) throw new IOException("Not a music file, or too large");
        Directory.CreateDirectory(folder);
        var name = Path.GetFileName(file);
        var copy = Path.Combine(folder, name + ".part");
        File.Copy(file, copy, overwrite: true); File.Move(copy, Path.Combine(folder, name), overwrite: true);
        settings.ThemeMusic[theme.Id] = "file:" + name;
        Sweep();
    }

    /// <summary>Removes copies that no theme uses any more.</summary>
    void Sweep()
    {
        if (!Directory.Exists(folder)) return;
        var used = settings.ThemeMusic.Values.Where(v => v.StartsWith("file:", StringComparison.Ordinal)).Select(v => v[5..]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Directory.EnumerateFiles(folder)) if (!used.Contains(Path.GetFileName(f))) try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // still being played; the next change removes it
    }
}
