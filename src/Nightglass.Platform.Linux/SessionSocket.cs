using System.Net.Sockets;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Platform.Linux;

/// <summary>Where the launcher and the session talk. The folder belongs to the user alone.</summary>
public static class SessionSocket
{
    static string Address => Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } d ? d : Path.GetTempPath(), "launchr.sock");

    public static Socket Listen()
    {
        File.Delete(Address);
        var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        s.Bind(new UnixDomainSocketEndPoint(Address));
        File.SetUnixFileMode(Address, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        s.Listen(8);
        return s;
    }
    public static async Task<MessageChannel?> ConnectAsync(TimeSpan limit)
    {
        for (var end = DateTime.UtcNow + limit; ; await Task.Delay(200))
        {
            var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try { await s.ConnectAsync(new UnixDomainSocketEndPoint(Address)); return new(new NetworkStream(s, true)); }
            catch (SocketException) { s.Dispose(); if (DateTime.UtcNow > end) return null; }
        }
    }
}
