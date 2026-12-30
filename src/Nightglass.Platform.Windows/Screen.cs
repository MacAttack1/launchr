using System.Runtime.InteropServices;
namespace Nightglass.Platform.Windows;

public static class Screen
{
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string? device, uint i, ref DISPLAY_DEVICE d, uint flags);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE { public int cb; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string text; public uint state; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string key; }
    [DllImport("user32")] static extern nint GetDC(nint h);
    [DllImport("user32")] static extern int ReleaseDC(nint h, nint dc);
    [DllImport("gdi32")] static extern uint GetPixel(nint dc, int x, int y);

    /// <summary>Names of the adapters that drive a display.</summary>
    public static IReadOnlyList<string> Adapters()
    {
        var found = new List<string>();
        var d = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
        for (uint i = 0; EnumDisplayDevices(null, i, ref d, 0); i++) if ((d.state & 1) != 0) found.Add(d.text);
        return found;
    }

    /// <summary>Colours at an even grid over the main display, as the user sees it.</summary>
    public static IReadOnlyList<uint> Sample()
    {
        int w = Native.GetSystemMetrics(0), h = Native.GetSystemMetrics(1);
        var dc = GetDC(0);
        try { return [.. from x in Enumerable.Range(1, 7) from y in Enumerable.Range(1, 7) select GetPixel(dc, w * x / 8, h * y / 8) into c where c != uint.MaxValue select c]; }
        finally { ReleaseDC(0, dc); }
    }
}
