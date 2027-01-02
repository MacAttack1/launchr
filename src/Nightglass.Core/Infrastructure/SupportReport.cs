using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
namespace Nightglass.Core.Infrastructure;

/// <summary>
/// One file with everything that explains a fault: LAUNCHR's logs and what Windows noted about crashed programs. It is only written to the
/// device. Nothing is sent, and the names of the account and the device are taken out.
/// </summary>
public static class SupportReport
{
    /// <param name="texts">Further files, by name.</param>
    /// <param name="names">Names that must not be in it, each with what stands there instead.</param>
    public static string Write(string folder, IEnumerable<string> logFolders, IEnumerable<(string Name, string Text)> texts, IReadOnlyList<(string Name, string Instead)> names, DateTime now)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"{Product.Name} report {now:yyyy-MM-dd HH.mm.ss}.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        void Add(string name, string text) { using var s = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)); s.Write(Clean(text, names)); }
        foreach (var (name, text) in texts) Add(name, text);
        foreach (var (f, i) in logFolders.Where(Directory.Exists).Select((f, i) => (f, i)))
            foreach (var file in new DirectoryInfo(f).EnumerateFiles("*.log*").Where(x => x.Length < 8 << 20))
                try { using var r = new StreamReader(new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)); Add($"logs{i + 1}/{file.Name}", r.ReadToEnd()); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Add($"logs{i + 1}/{file.Name}.missing.txt", e.GetType().Name); }
        return path;
    }

    public static string Clean(string text, IEnumerable<(string Name, string Instead)> names)
    {
        text = Regex.Replace(text, @"[\w.+-]+@[\w-]+\.[\w.-]+", "(address)");
        foreach (var (name, instead) in names.Where(n => n.Name.Length > 1).OrderByDescending(n => n.Name.Length))
            text = Regex.Replace(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(name)}(?![\p{{L}}\p{{N}}])", instead.Replace("$", "$$"), RegexOptions.IgnoreCase);
        return Regex.Replace(text, @"S-1-5-21-[\d-]+", "(account)");
    }
}
