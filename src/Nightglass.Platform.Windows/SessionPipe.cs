using System.Diagnostics;
using System.IO.Pipes;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Platform.Windows;

public static class SessionPipe
{
    /// <summary>One pipe per Windows session. CurrentUserOnly keeps every other account out.</summary>
    static string Name => $"nightglass-session-{Process.GetCurrentProcess().SessionId}";
    public static NamedPipeServerStream CreateServer() => new(Name, PipeDirection.InOut, 8, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    public static async Task<MessageChannel?> ConnectAsync(TimeSpan limit, CancellationToken ct = default)
    {
        var client = new NamedPipeClientStream(".", Name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try { await client.ConnectAsync(limit, ct); return new(client); }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { await client.DisposeAsync(); return null; }
    }
}

/// <summary>Facts about how this Windows session started.</summary>
public static class StartConditions
{
    public static bool SafeMode => Native.GetSystemMetrics(67) != 0;
    public static bool ShiftHeld => (Native.GetAsyncKeyState(0x10) & 0x8000) != 0;
    public static void Tell(string message) => new Thread(() => Native.MessageBox(0, message, Nightglass.Core.Infrastructure.Product.Name, 0x40 | 0x10000)) { IsBackground = true }.Start();
    public static void BringToFront(int pid)
    {
        nint found = 0;
        Native.EnumWindows((h, _) => { Native.GetWindowThreadProcessId(h, out var p); if (p != pid || !Native.IsWindowVisible(h)) return true; found = h; return false; }, 0);
        if (found != 0) Native.Activate(found);
    }
    public static void Activate(nint window) => Native.Activate(window);
}
