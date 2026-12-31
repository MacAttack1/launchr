using System.IO.Compression;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Themes;
namespace Nightglass.Core.Music;

/// <summary>The moments that have a sound.</summary>
public enum Cue { Move, Select, Back, Open, /// <summary>The launcher appears.</summary>
    Start, /// <summary>Something is ready, such as a download.</summary>
    Done, Fail }

/// <summary>
/// Sounds of the user's own for a theme. A pack is a folder or a zip with sound files, and their names say what each is
/// for. LAUNCHR brings no such pack and never sends one anywhere.
/// </summary>
public sealed class SoundPacks(AppSettings settings, string folder, MusicChoice music)
{
    const long Largest = 200L << 20;
    // The first name that a pack has wins. The second part are names that such files often carry.
    static readonly (string Kept, string[] Names)[] Known =
    [
        ("move", ["move", "cursor", "focusmove", "cursolrefinec", "globalscrollbeep", "scroll", "navigate"]),
        ("select", ["select", "decide", "enter", "deciderefined", "globalabuttonselect", "selecta", "confirm", "ok"]),
        ("back", ["back", "cancel", "cancelrefined", "globalbbuttonback", "backmenu", "return"]),
        ("open", ["open", "option", "openoptionmenu", "entermenu", "globalmainmenufwd3ver2", "pageright", "categorydecide"]),
        ("start", ["start", "startup", "bootup", "boot", "ps4startup", "ps5startup", "coldbootstereo", "coldboot"]),
        ("done", ["done", "trophy", "trophytoast", "msgtrophy", "achievementunlocked", "achievement", "globalcompletionbeep", "downloadcompleted", "notification", "msgnotificat", "systemok"]),
        ("fail", ["fail", "systemng", "error", "errorintextbox", "osktberror", "globalerrormessageb"]),
        ("music", ["music", "mainmenu", "main", "menu", "dashboardambience", "bgm", "ambience", "ambient", "background", "amb05engineroomlr"])
    ];

    /// <summary>"03 - SND Cursor.flac" is "cursor".</summary>
    static string Plain(string name)
    {
        var s = new string([.. Path.GetFileNameWithoutExtension(name).ToLowerInvariant().Where(char.IsLetterOrDigit)]).TrimStart([.. "0123456789"]);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"^src\d*", "");
        foreach (var front in new[] { "snd", "sfx", "se" }) if (s.StartsWith(front, StringComparison.Ordinal) && Known.Any(k => k.Names.Contains(s[front.Length..]))) return s[front.Length..];
        return s;
    }
    static List<(string Kept, T File)> Match<T>(IEnumerable<T> files, Func<T, string> name)
    {
        var all = files.Where(f => MusicChoice.Kinds.Contains(Path.GetExtension(name(f)).ToLowerInvariant())).Select(f => (Name: Plain(name(f)), File: f)).ToList();
        return [.. Known.Select(k => (k.Kept, Hit: k.Names.Select(n => all.Where(a => a.Name == n).Take(1)).FirstOrDefault(h => h.Any())?.First())).Where(k => k.Hit is not null).Select(k => (k.Kept, k.Hit!.Value.File))];
    }

    string Home(Theme theme) => Path.Combine(folder, string.Concat(theme.Id.Select(c => char.IsAsciiLetterOrDigit(c) || c == '-' ? c : '_')));
    public string? NameOf(Theme theme) => FolderOf(theme) is not null ? settings.ThemeSounds.GetValueOrDefault(theme.Id) : null;
    public string? FolderOf(Theme theme) => settings.ThemeSounds.ContainsKey(theme.Id) && Directory.Exists(Home(theme)) ? Home(theme) : null;
    /// <summary>The file for a moment, or null where LAUNCHR's own sound is used.</summary>
    public static string? File(string pack, Cue cue) => Named(pack, cue.ToString()).FirstOrDefault();
    static List<string> Named(string folder, string stem) => [.. Directory.EnumerateFiles(folder).Where(f => Path.GetFileNameWithoutExtension(f).Equals(stem, StringComparison.OrdinalIgnoreCase))];

    /// <summary>Packs in these folders: zip files, folders with a known sound, and the folder itself.</summary>
    public static List<(string Name, string Path)> Look(IEnumerable<string> places)
    {
        var found = new List<(string, string)>();
        foreach (var place in places.Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            try
            {
                if (!Directory.Exists(place)) continue;
                foreach (var f in Directory.EnumerateFiles(place).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".launchrsounds" or ".ngsounds" or ".zip")) if (!Path.GetExtension(f).Equals(".zip", StringComparison.OrdinalIgnoreCase) || IsPack(f)) found.Add((Path.GetFileName(f), f));
                foreach (var d in Directory.EnumerateDirectories(place).Prepend(place)) try { if (Match(Directory.EnumerateFiles(d), f => f).Count >= 1) found.Add((Path.GetFileName(Path.TrimEndingDirectorySeparator(d)) is { Length: > 0 } n ? n : d, d)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return found;
    }
    static bool IsPack(string zip) { try { using var z = ZipFile.OpenRead(zip); return Match(z.Entries, e => e.Name).Count >= 1; } catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return false; } }

    /// <summary>How many sounds were taken over. The pack that the theme had before stays if this one cannot be read.</summary>
    public int Import(Theme theme, string pack)
    {
        var home = Home(theme); var fresh = home + ".new";
        if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
        Directory.CreateDirectory(fresh);
        try
        {
            var count = 0;
            if (Directory.Exists(pack)) foreach (var (kept, file) in Match(Directory.EnumerateFiles(pack), f => f)) { if (new FileInfo(file).Length > Largest) continue; System.IO.File.Copy(file, Path.Combine(fresh, kept + Path.GetExtension(file).ToLowerInvariant())); count++; }
            else
            {
                using var zip = ZipFile.OpenRead(pack);
                foreach (var (kept, entry) in Match(zip.Entries, e => e.Name))
                {
                    using var from = entry.Open(); using var to = System.IO.File.Create(Path.Combine(fresh, kept + Path.GetExtension(entry.Name).ToLowerInvariant()));
                    var buffer = new byte[81920]; long total = 0; int n; // the size that a zip claims need not be true
                    while ((n = from.Read(buffer)) > 0) { if ((total += n) > Largest) throw new InvalidDataException("A sound is too large"); to.Write(buffer, 0, n); }
                    count++;
                }
            }
            if (count == 0) throw new InvalidDataException("No sound with a known name");
            if (Named(fresh, "music").FirstOrDefault() is { } tune)
            {
                var named = Path.Combine(fresh, Path.GetFileNameWithoutExtension(pack) + Path.GetExtension(tune)); System.IO.File.Move(tune, named);
                music.Choose(theme, named); System.IO.File.Delete(named);
            }
            // Music and sounds often come in two packs, so what this one does not have stays from before.
            Directory.CreateDirectory(home);
            foreach (var f in Directory.GetFiles(fresh)) { foreach (var old in Named(home, Path.GetFileNameWithoutExtension(f))) System.IO.File.Delete(old); System.IO.File.Move(f, Path.Combine(home, Path.GetFileName(f))); }
            settings.ThemeSounds[theme.Id] = Path.GetFileNameWithoutExtension(pack);
            return count;
        }
        catch (InvalidDataException e) { throw new IOException(e.Message, e); }
        finally { if (Directory.Exists(fresh)) Directory.Delete(fresh, true); }
    }
    /// <summary>
    /// Packs that came with the device, in the ISO its owner made, or that lie ready in Downloads or on a stick. One named after a theme, such as "PS4 sounds", becomes
    /// that theme's default. Each is taken once, and never over something the user has chosen.
    /// </summary>
    public int TakeDefaults(IEnumerable<string> places, IEnumerable<Theme> themes, Action<string> log)
    {
        var taken = 0; var all = themes.ToList();
        foreach (var (name, path) in places.SelectMany(Ready))
        {
            var word = Path.GetFileNameWithoutExtension(name).Split(' ')[0];
            var mark = $"{name}|{new FileInfo(path).Length}"; // a new version of a pack counts as another one
            if (all.FirstOrDefault(t => t.Id.Equals(word, StringComparison.OrdinalIgnoreCase)) is not { } theme || settings.PacksTaken.Contains(mark)) continue;
            var newer = NameOf(theme) == Path.GetFileNameWithoutExtension(name); // the same pack from before may be replaced
            if ((newer || FolderOf(theme) is null) && (music.Of(theme) is null || newer && music.FileOf(theme) is not null))
                try { log($"{name}: {Import(theme, path)} sounds for {theme.Id}"); taken++; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"{name}: {e.Message}"); continue; }
            settings.PacksTaken.Add(mark);
        }
        return taken;

        // Only files that say what they are. An ordinary zip file is imported by hand.
        static IEnumerable<(string Name, string Path)> Ready(string place)
        {
            // One level down as well, because Windows unpacks a zip file into a folder of its own.
            var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1, IgnoreInaccessible = true };
            try { return Directory.Exists(place) ? [.. Directory.EnumerateFiles(place, "*", options).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".launchrsounds" or ".ngsounds").Order(StringComparer.OrdinalIgnoreCase).Select(f => (Path.GetFileName(f), f))] : []; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
        }
    }
    public void Remove(Theme theme) { settings.ThemeSounds.Remove(theme.Id); if (Directory.Exists(Home(theme))) Directory.Delete(Home(theme), true); }
}
