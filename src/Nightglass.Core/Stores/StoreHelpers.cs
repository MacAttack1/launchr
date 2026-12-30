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

    public static LaunchSpec? Client(string? exe, string arguments = "") =>
        exe is not null && File.Exists(exe) ? new(LaunchKind.Executable, exe, arguments, Path.GetDirectoryName(exe)) : null;
}
