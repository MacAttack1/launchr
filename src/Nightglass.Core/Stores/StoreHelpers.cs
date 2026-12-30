using Nightglass.Contracts;
namespace Nightglass.Core.Stores;

static class StoreHelpers
{
    public static string? FirstFile(params string?[] paths) => paths.FirstOrDefault(p => p is not null && File.Exists(p));

    /// <summary>Runs one item's parser; a damaged entry is logged and skipped instead of hiding the whole store.</summary>
    public static T? Try<T>(this IStoreHost host, string what, Func<T?> read) where T : class
    {
        try { return read(); }
        catch (Exception e) when (e is not OutOfMemoryException) { host.Log($"Skipped {what}: {e.Message}"); return null; }
    }

    public static string? CommandPath(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        command = command.Trim();
        if (command[0] == '"') return command.IndexOf('"', 1) is var end and > 0 ? command[1..end] : null;
        var exe = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe < 0 ? null : command[..(exe + 4)];
    }

    /// <param name="root">The folder of all the client's programs, when that is not the one of <paramref name="exe"/>.</param>
    public static LaunchSpec? Client(string? exe, string arguments = "", string? root = null) =>
        exe is not null && File.Exists(exe) ? new(LaunchKind.Executable, exe, arguments, Path.GetDirectoryName(exe), root ?? Path.GetDirectoryName(exe)) : null;

    /// <summary>A key that changes when any of the files does, so that large files are read once.</summary>
    public static string Stamp(params IEnumerable<string> files) =>
        string.Join('|', files.Select(f => new FileInfo(f)).Where(f => f.Exists).Select(f => $"{f.FullName}:{f.Length}:{f.LastWriteTimeUtc.Ticks}"));

    /// <summary>A path from a store's file, only when it stays inside the game's folder.</summary>
    public static string? Inside(string folder, string? relative)
    {
        if (string.IsNullOrWhiteSpace(relative)) return null;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, relative.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar)));
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
    }
    public static string Quote(string argument) => argument.Length > 0 && !argument.Any(c => char.IsWhiteSpace(c) || c == '"') ? argument : "\"" + argument.Replace("\"", "\\\"") + "\"";
}
