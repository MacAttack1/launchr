using Nightglass.Core.Music;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>What music the menus want. The launcher program connects it to Windows; tests only look at the wish.</summary>
public static class MenuMusic
{
    public static MusicWish? Wish { get; private set; }
    public static Action<MusicWish?>? Output { get; set; }
    static long _from;
    /// <summary>The start sound is heard first.</summary>
    public static void Wait(TimeSpan time) => _from = Environment.TickCount64 + (long)time.TotalMilliseconds;
    public static TimeSpan Left => TimeSpan.FromMilliseconds(Math.Max(0, _from - Environment.TickCount64));
    public static void Want(MusicWish? wish) { if (wish == Wish) return; Wish = wish; Output?.Invoke(wish); }
}
