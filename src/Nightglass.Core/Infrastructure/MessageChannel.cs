using System.Text;
using System.Text.Json;
using Nightglass.Contracts;
namespace Nightglass.Core.Infrastructure;

/// <summary>Reads and writes <see cref="SessionMessage"/> objects as JSON lines over any duplex stream.</summary>
public sealed class MessageChannel(Stream stream) : IDisposable
{
    const int MaxLine = 64 * 1024;
    static readonly JsonSerializerOptions Json = new() { AllowOutOfOrderMetadataProperties = true };
    readonly StreamReader _reader = new(stream, new UTF8Encoding(false), false, 4096, leaveOpen: true);
    readonly SemaphoreSlim _write = new(1, 1);

    public async Task SendAsync(SessionMessage message, CancellationToken ct = default)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message, Json) + "\n");
        await _write.WaitAsync(ct);
        try { await stream.WriteAsync(bytes, ct); await stream.FlushAsync(ct); }
        finally { _write.Release(); }
    }

    /// <summary>Next valid message, or null when the other side closed. Unknown messages are skipped.</summary>
    public async Task<SessionMessage?> ReceiveAsync(CancellationToken ct = default)
    {
        while (await _reader.ReadLineAsync(ct) is { } line)
        {
            if (line.Length > MaxLine) continue;
            try { if (JsonSerializer.Deserialize<SessionMessage>(line, Json) is { } m) return m; }
            catch (Exception e) when (e is JsonException or NotSupportedException) { }
        }
        return null;
    }

    public void Dispose() { _reader.Dispose(); stream.Dispose(); }
}
