using System.Runtime.InteropServices;
using Nightglass.Core.Device;
using Windows.Media.Control;
namespace Nightglass.Platform.Windows;

/// <summary>Music and films of other programs, through the same part of Windows that serves the media keys.</summary>
static class OtherMedia
{
    static async Task<GlobalSystemMediaTransportControlsSession?> SessionAsync() => (await GlobalSystemMediaTransportControlsSessionManager.RequestAsync()).GetCurrentSession();
    public static async Task<MediaNow?> NowAsync()
    {
        if (await SessionAsync() is not { } s || await s.TryGetMediaPropertiesAsync() is not { } p || string.IsNullOrEmpty(p.Title)) return null;
        var id = s.SourceAppUserModelId ?? ""; // "Spotify.exe", or the name of a Store app with its maker in front
        if (id.Contains('!')) id = id[..id.IndexOf('!')].Split('_')[0].Split('.')[^1];
        return new(p.Title, p.Artist ?? "", Path.GetFileNameWithoutExtension(id), s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
    }
    public static async Task DoAsync(MediaStep step)
    {
        if (await SessionAsync() is not { } s) return;
        await (step switch { MediaStep.Next => s.TrySkipNextAsync(), MediaStep.Previous => s.TrySkipPreviousAsync(), _ => s.TryTogglePlayPauseAsync() });
    }
}

static class RecycleBin
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Operation { public nint Window; public uint Do; public string From; public string? To; public ushort Flags; public int Aborted; public nint Names; public string? Title; }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref Operation operation);
    /// <summary>Without questions or windows: LAUNCHR has asked already.</summary>
    public static bool Put(string path)
    {
        var o = new Operation { Do = 3, From = Path.GetFullPath(path) + "\0", Flags = 0x40 | 0x10 | 0x4 | 0x400 }; // delete; allow undo, no confirmation, silent, no error window
        return SHFileOperationW(ref o) == 0 && o.Aborted == 0 && !File.Exists(path) && !Directory.Exists(path);
    }
}
