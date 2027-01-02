namespace Nightglass.Core.Files;

public enum FileKind { Folder, Picture, Video, Music, Other }
public sealed record FileEntry(string Path, string Name, FileKind Kind, long Size, DateTime Changed);

/// <summary>What a file browser does with files. Nothing here ever replaces a file that exists: a second one of the same name gets a number.</summary>
public static class Folders
{
    static readonly string[] Pictures = [".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp"], Videos = [".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".m4v"], Sounds = [".mp3", ".flac", ".wav", ".m4a", ".wma", ".ogg", ".opus", ".aac"];
    public static FileKind KindOf(string name) => System.IO.Path.GetExtension(name).ToLowerInvariant() switch
    {
        var e when Pictures.Contains(e) => FileKind.Picture, var e when Videos.Contains(e) => FileKind.Video, var e when Sounds.Contains(e) => FileKind.Music, _ => FileKind.Other
    };

    /// <summary>Folders first, both by name. What Windows hides is left out.</summary>
    /// <exception cref="IOException"/><exception cref="UnauthorizedAccessException"/>
    public static IReadOnlyList<FileEntry> Read(string folder)
    {
        var found = new List<FileEntry>();
        foreach (var i in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System }))
            try { found.Add(i is FileInfo f ? new(f.FullName, f.Name, KindOf(f.Name), f.Length, f.LastWriteTime) : new(i.FullName, i.Name, FileKind.Folder, 0, i.LastWriteTime)); }
            catch (IOException) { } // gone just now
        return [.. found.OrderBy(e => e.Kind != FileKind.Folder).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>True when Windows accepts this as a name.</summary>
    public static bool ValidName(string name) => name.Trim() is { Length: > 0 and < 200 } n && n == name && !n.EndsWith('.') && n.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) < 0 && !n.Any(char.IsControl)
        && System.IO.Path.GetFileNameWithoutExtension(n).ToUpperInvariant() is not ("CON" or "PRN" or "AUX" or "NUL" or "COM1" or "COM2" or "COM3" or "COM4" or "LPT1" or "LPT2" or "LPT3");

    public static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);
    /// <summary>The name itself while it is free in that folder, otherwise with a number behind it.</summary>
    public static string FreePath(string folder, string name)
    {
        var path = System.IO.Path.Combine(folder, name);
        var (stem, ending) = (System.IO.Path.GetFileNameWithoutExtension(name), System.IO.Path.GetExtension(name));
        for (var i = 2; Exists(path); i++) path = System.IO.Path.Combine(folder, $"{stem} ({i}){ending}");
        return path;
    }

    /// <summary>A folder cannot go into itself.</summary>
    public static bool Within(string path, string folder)
    {
        string Full(string p) => System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(p)) + System.IO.Path.DirectorySeparatorChar;
        return Full(path).StartsWith(Full(folder), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    public static void Rename(string path, string name)
    {
        var to = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path)!, name);
        // Only another way of writing the same name is allowed to "exist".
        if (Exists(to) && !string.Equals(path, to, StringComparison.OrdinalIgnoreCase)) throw new IOException("The name is taken");
        if (Directory.Exists(path)) Directory.Move(path, to); else File.Move(path, to);
    }

    public static long SizeOf(string path) => File.Exists(path) ? new FileInfo(path).Length
        : new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true }).Sum(f => f.Length);

    /// <summary>Copies or moves into a folder and returns where it is now. What was begun is removed again when it does not get to its end.</summary>
    /// <param name="progress">Bytes so far.</param>
    public static string Put(string path, string folder, bool move, Action<long>? progress = null, CancellationToken stop = default)
    {
        var name = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(path));
        if (Directory.Exists(path) && Within(folder, path)) throw new IOException("A folder cannot go into itself");
        if (move && string.Equals(System.IO.Path.GetFullPath(System.IO.Path.GetDirectoryName(path)!), System.IO.Path.GetFullPath(System.IO.Path.TrimEndingDirectorySeparator(folder)), StringComparison.OrdinalIgnoreCase)) return path; // it is there already
        var to = FreePath(folder, name);
        if (move && Infrastructure.Machine.DriveOf(System.IO.Path.GetFullPath(path)) == Infrastructure.Machine.DriveOf(System.IO.Path.GetFullPath(folder)))
        { if (Directory.Exists(path)) Directory.Move(path, to); else File.Move(path, to); return to; }
        long done = 0;
        try { if (Directory.Exists(path)) Tree(path, to); else One(path, to); }
        catch { if (Directory.Exists(to)) Directory.Delete(to, true); else File.Delete(to); throw; }
        if (move) { if (Directory.Exists(path)) Directory.Delete(path, true); else File.Delete(path); }
        return to;

        void Tree(string from, string target)
        {
            Directory.CreateDirectory(target);
            foreach (var i in new DirectoryInfo(from).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }))
            {
                // A link could lead anywhere, also in a circle. Moving would lose it, so that is refused instead.
                if (i.LinkTarget is not null) { if (move) throw new IOException("The folder has links in it"); continue; }
                var next = System.IO.Path.Combine(target, i.Name);
                if (i is DirectoryInfo) Tree(i.FullName, next); else One(i.FullName, next);
            }
        }
        void One(string from, string target)
        {
            using (var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var goal = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
            {
                var buffer = new byte[1 << 20];
                for (int n; (n = source.Read(buffer)) > 0;) { stop.ThrowIfCancellationRequested(); goal.Write(buffer, 0, n); progress?.Invoke(done += n); }
            }
            File.SetLastWriteTime(target, File.GetLastWriteTime(from));
        }
    }
}

/// <summary>Phones store pictures as the sensor sees them and only note how to turn them.</summary>
public static class PictureTurn
{
    /// <summary>0, 90, 180 or 270 degrees to the right.</summary>
    public static int Of(Stream jpeg)
    {
        var head = new byte[65536];
        var n = jpeg.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        try
        {
            if (n < 4 || head[0] != 0xFF || head[1] != 0xD8) return 0;
            for (var at = 2; at + 4 < n && head[at] == 0xFF && head[at + 1] != 0xDA; at += 2 + (head[at + 2] << 8 | head[at + 3]))
            {
                if (head[at + 1] != 0xE1 || head[at + 4] != 'E' || head[at + 5] != 'x') continue;
                var tiff = at + 10; var little = head[tiff] == 'I';
                int Two(int p) => little ? head[p] | head[p + 1] << 8 : head[p] << 8 | head[p + 1];
                int Four(int p) => little ? Two(p) | Two(p + 2) << 16 : Two(p) << 16 | Two(p + 2);
                var list = tiff + Four(tiff + 4);
                for (var i = 0; i < Two(list); i++)
                    if (Two(list + 2 + i * 12) == 0x112) return Two(list + 2 + i * 12 + 8) switch { 3 or 4 => 180, 5 or 6 => 90, 7 or 8 => 270, _ => 0 };
                return 0;
            }
        }
        catch (IndexOutOfRangeException) { } // a damaged note
        return 0;
    }
}
