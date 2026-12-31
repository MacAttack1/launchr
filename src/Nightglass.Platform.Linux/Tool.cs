using System.Diagnostics;
using System.Text;
namespace Nightglass.Platform.Linux;

/// <summary>Runs small command line programs of the system and reads what they answer.</summary>
public static class Tool
{
    public sealed record Answer(int Code, string Text, string Errors) { public bool Ok => Code == 0; }
    static readonly Answer Missing = new(-1, "", "not available");

    static ProcessStartInfo Info(string program, IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false, StandardOutputEncoding = Encoding.UTF8 };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        info.Environment["LC_ALL"] = "C.UTF-8"; // the answers are read by programs, not by people
        return info;
    }

    public static async Task<Answer> RunAsync(string program, IEnumerable<string> arguments, int seconds = 15)
    {
        try
        {
            using var p = Process.Start(Info(program, arguments));
            if (p is null) return Missing;
            p.StandardInput.Close();
            var (text, errors) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
            try { await p.WaitForExitAsync(limit.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { try { p.Kill(true); } catch (InvalidOperationException) { } return new(-1, "", "took too long"); }
            return new(p.ExitCode, await text.ConfigureAwait(false), await errors.ConfigureAwait(false));
        }
        catch (System.ComponentModel.Win32Exception) { return Missing; }
    }
    /// <summary>For answers that come within a blink.</summary>
    public static Answer Run(string program, params string[] arguments) => Task.Run(() => RunAsync(program, arguments, 3)).GetAwaiter().GetResult();

    public static string? Read(string file) { try { return File.ReadAllText(file).Trim(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; } }
    public static long? Number(string file) => long.TryParse(Read(file), out var n) ? n : null;
}
