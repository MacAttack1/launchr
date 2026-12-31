using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Core.Downloads;

/// <summary>Starting and watching other programs, which only the platform can do properly.</summary>
public interface IPrograms
{
    void Start(LaunchSpec launch);
    /// <param name="root">A folder or one program. Games below a store's own folder do not count.</param>
    bool AnyRunning(string root);
    /// <summary>Makes sure the program ends together with the launcher.</summary>
    void Tie(Process process);
    /// <summary>Runs an installer to its end. False when Windows did not get permission.</summary>
    Task<bool> InstallAsync(string exe, string arguments);
}

/// <summary>
/// An open source command line program that LAUNCHR uses for one store. It is fetched from its own project when it is
/// first needed, and only the exact file that was checked for this release is accepted.
/// </summary>
public sealed record HelperTool(string Name, string Version, string Address, string Sha256)
{
    // The same files and hashes as in Windows' package manager (derrod.legendary and HeroicGamesLauncher.GOGDL).
    static readonly HelperTool WindowsEpic = new("legendary", "0.21.1", "https://github.com/legendary-gl/legendary/releases/download/0.21.1/legendary_windows_x64.exe", "6be77857dc0a6dd33ea7442ce8b5291944ec6da53757f81ca95b57ce794baf5b");
    static readonly HelperTool WindowsGog = new("gogdl", "1.4.1", "https://github.com/Heroic-Games-Launcher/heroic-gogdl/releases/download/v1.4.1/gogdl_windows_x86_64.exe", "ae91ff7fd5dab8d1231b374cfe6f4c8802cee26a20016f2f34b527df033f1861");

    // From the same releases. Both are Python programs in one file.
    static readonly HelperTool LinuxEpic = new("legendary", "0.21.1", "https://github.com/legendary-gl/legendary/releases/download/0.21.1/legendary_linux_x64", "dbed33bbe96031e65858233e4badf0a1d401bb6cb0cc995d1237cf3a0c826a45");
    static readonly HelperTool LinuxGog = new("gogdl", "1.4.1", "https://github.com/Heroic-Games-Launcher/heroic-gogdl/releases/download/v1.4.1/gogdl_linux_x86_64", "685d550ee0ccc509e368da375822a44226206ffe39c5ed1bb8967014aab3dd2c");
    public static HelperTool Epic => Machine.Linux ? LinuxEpic : WindowsEpic;
    public static HelperTool Gog => Machine.Linux ? LinuxGog : WindowsGog;

    static string Ending => Machine.Linux ? "" : ".exe";
    public string PathIn(string folder) => Path.Combine(folder, $"{Name}-{Version}{Ending}");
    internal string Pattern => Name + "-*" + Ending;
}

/// <summary>Gets the tools and runs them without a window.</summary>
public sealed class ToolRunner(string folder, HttpClient http, Action<Process> tie, Action<string> log)
{
    readonly SemaphoreSlim _one = new(1);
    readonly HashSet<string> _checked = [];
    /// <summary>For tests, which use a stand-in with another hash.</summary>
    internal string? Accept { get; init; }

    public async Task<string> EnsureAsync(HelperTool tool, CancellationToken stop = default)
    {
        await _one.WaitAsync(stop);
        try
        {
            var file = tool.PathIn(folder);
            if (_checked.Contains(file) && File.Exists(file)) return file;
            if (!File.Exists(file) || !Matches(file, Accept ?? tool.Sha256))
            {
                log($"Fetching {tool.Name} {tool.Version}");
                Directory.CreateDirectory(folder);
                var part = file + ".part";
                using (var answer = await http.GetAsync(tool.Address, HttpCompletionOption.ResponseHeadersRead, stop))
                {
                    answer.EnsureSuccessStatusCode();
                    await using var to = File.Create(part);
                    await answer.Content.CopyToAsync(to, stop);
                }
                if (!Matches(part, tool.Sha256)) { File.Delete(part); throw new InvalidDataException($"{tool.Name} is not the expected file, so it was not used."); }
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(part, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                File.Move(part, file, true);
                foreach (var old in Directory.EnumerateFiles(folder, tool.Pattern).Where(f => f != file)) try { File.Delete(old); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            _checked.Add(file);
            return file;
        }
        finally { _one.Release(); }
    }
    static bool Matches(string file, string hash) { using var s = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(s)).Equals(hash, StringComparison.OrdinalIgnoreCase); }

    public sealed record Result(int Code, string Output, string? Error);

    /// <param name="line">Gets every line that the tool writes, as it comes.</param>
    /// <param name="secret">True when the arguments or the answer must not be written to the log.</param>
    public async Task<Result> RunAsync(HelperTool tool, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> variables, Action<string>? line = null, bool secret = false, CancellationToken stop = default)
    {
        var exe = await EnsureAsync(tool, stop);
        log(secret ? $"{tool.Name}: signing in or reading the account" : $"{tool.Name} {string.Join(' ', arguments)}");
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = folder };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        foreach (var (k, v) in variables) info.Environment[k] = v;
        info.Environment["PYTHONUNBUFFERED"] = "1";
        using var p = new Process { StartInfo = info };
        var (output, errors) = (new StringBuilder(), new List<string>());
        void Take(string? text, bool answer)
        {
            if (text is null) return;
            if (answer) lock (output) output.AppendLine(text);
            if (text.Contains("ERROR:", StringComparison.Ordinal) || text.Contains("CRITICAL:", StringComparison.Ordinal) || text.Contains("! Failure:", StringComparison.Ordinal)) lock (errors) errors.Add(text.Trim());
            try { line?.Invoke(text); } catch (Exception e) { log($"{tool.Name}: {e.Message}"); }
        }
        p.OutputDataReceived += (_, e) => Take(e.Data, true);
        p.ErrorDataReceived += (_, e) => Take(e.Data, false);
        p.Start();
        try { tie(p); } catch (Exception e) { log("Tie: " + e.Message); }
        p.StandardInput.Close(); // it can never wait for an answer
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        try { await p.WaitForExitAsync(stop); }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); await p.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10), CancellationToken.None); } catch (Exception e) when (e is InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception or AggregateException) { log($"{tool.Name} did not stop: {e.Message}"); }
            throw;
        }
        string? error; lock (errors) error = errors.Count == 0 ? null : Plain(errors[^1]);
        if (p.ExitCode != 0) log($"{tool.Name} ended with {p.ExitCode}: {(secret ? "" : error)}");
        return new(p.ExitCode, output.ToString(), error);
    }
    // "[cli] ERROR: text" and " ! Failure: text"
    static string Plain(string line) => line[(line.IndexOf(": ", StringComparison.Ordinal) is var i and >= 0 ? i + 2 : 0)..].Trim();
}

/// <summary>Reads the progress lines, which look alike in both tools.</summary>
public sealed class ProgressLines(Action<DownloadProgress> report)
{
    double? _fraction, _speed; long? _total; TimeSpan? _left;
    static readonly System.Globalization.CultureInfo Plain = System.Globalization.CultureInfo.InvariantCulture;

    public void Read(string line)
    {
        if (After(line, "Download size: ") is { } size && double.TryParse(size.Split(' ')[0], Plain, out var mib)) { _total = (long)(mib * 1048576); return; }
        if (After(line, "= Progress: ") is { } p)
        {
            if (double.TryParse(p.TrimStart().Split(' ', '%')[0], Plain, out var percent)) _fraction = percent / 100;
            if (After(p, "ETA: ") is { } eta && eta.Trim().Split(':') is [var h, var m, var s] && int.TryParse(h, out var hh) && int.TryParse(m, out var mm) && int.TryParse(s, out var ss)) _left = new TimeSpan(hh, mm, ss) is { Ticks: > 0 } t ? t : null;
            // gogdl: 12.34 1000/5000, in bytes
            if (p.TrimStart().Split(' ') is [_, var bytes, ..] && bytes.TrimEnd(',').Split('/') is [_, var all] && long.TryParse(all, out var total)) _total = total;
        }
        else if (line.Contains("+ Download", StringComparison.Ordinal) && After(line, "- ") is { } d && double.TryParse(d.Split(' ')[0], Plain, out var speed))
        {
            _speed = speed * 1048576;
            report(new(_fraction, _total, _speed, _left)); // the last line of a group that matters
        }
    }
    static string? After(string line, string mark) => line.IndexOf(mark, StringComparison.Ordinal) is var i and >= 0 ? line[(i + mark.Length)..] : null;
}
