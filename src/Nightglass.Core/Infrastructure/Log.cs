namespace Nightglass.Core.Infrastructure;

/// <summary>Plain text log, one file per component, rotated at 1 MB. Logging never throws.</summary>
public sealed class Log(string directory, string component)
{
    const long MaxBytes = 1 << 20;
    readonly Lock _gate = new();
    public string FilePath { get; } = Path.Combine(directory, component + ".log");

    public void Info(string message) => Write("INFO", message);
    public void Error(string message, Exception? e = null) => Write("ERROR", e is null ? message : $"{message}: {e}");

    void Write(string level, string message)
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(directory);
                if (new FileInfo(FilePath) is { Exists: true, Length: > MaxBytes })
                    File.Move(FilePath, FilePath + ".1", overwrite: true);
                File.AppendAllText(FilePath, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} {level} {message}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
