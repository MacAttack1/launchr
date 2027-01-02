using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Nightglass.Core.Device;
namespace Nightglass.Platform.Windows;

/// <summary>Starts that process and reads its answer.</summary>
static class GraphicsQuestion
{
    public static async Task<GraphicsState?> AskAsync(GraphicsSetting? change, int value, Action<string> log)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(GraphicsDriver.Argument);
        if (change is { } c) { start.ArgumentList.Add(c.ToString()); start.ArgumentList.Add(value.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        using var p = Process.Start(start)!;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            var (text, error) = (p.StandardOutput.ReadToEndAsync(limit.Token), p.StandardError.ReadToEndAsync(limit.Token));
            await p.WaitForExitAsync(limit.Token);
            if (p.ExitCode != 0) { log($"Graphics settings: {p.ExitCode} {await error}"); return null; }
            return JsonSerializer.Deserialize<GraphicsState>(await text);
        }
        catch (OperationCanceledException) { log("Graphics settings: no answer"); try { p.Kill(); } catch (InvalidOperationException) { } return null; }
    }
}

/// <summary>
/// Frame limit, FreeSync and waiting for the screen through the library that AMD's driver brings along (ADLX), and HDR through Windows.
/// It runs in a process of its own, so that a fault in the driver cannot take the launcher with it.
/// </summary>
public static unsafe class GraphicsDriver
{
    public const string Argument = "--graphics";

    /// <summary>The other process: changes what is asked for, and writes down what is set then.</summary>
    public static int Run(string[] args)
    {
        try
        {
            GraphicsSetting? change = args.Length > 1 && Enum.TryParse<GraphicsSetting>(args[0], out var c) && Enum.IsDefined(c) ? c : null;
            var value = change is null ? 0 : int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
            if (change == GraphicsSetting.Hdr) SetHdr(value != 0);
            var state = Amd(change, value) with { Hdr = Hdr() };
            using var o = Console.OpenStandardOutput();
            JsonSerializer.Serialize(o, state);
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }

    // ---- AMD's driver. The order of the functions is that of the C headers of ADLX (MIT licence, GPUOpen-LibrariesAndSDKs/ADLX). ----
    static void* F(void* o, int i) => (*(void***)o)[i];
    static void Release(void* o) { if (o != null) ((delegate* unmanaged[Stdcall]<void*, int>)F(o, 1))(o); }
    static void* Get(void* o, int i, void* of) { void* r = null; return ((delegate* unmanaged[Stdcall]<void*, void*, void**, int>)F(o, i))(o, of, &r) == 0 ? r : null; }
    static void* Get(void* o, int i) { void* r = null; return ((delegate* unmanaged[Stdcall]<void*, void**, int>)F(o, i))(o, &r) == 0 ? r : null; }
    static void* At(void* list, uint i) { void* r = null; return ((delegate* unmanaged[Stdcall]<void*, uint, void**, int>)F(list, 11))(list, i, &r) == 0 ? r : null; }
    static uint Count(void* list) => ((delegate* unmanaged[Stdcall]<void*, uint>)F(list, 3))(list);
    static bool Yes(void* o, int i) { byte b = 0; return ((delegate* unmanaged[Stdcall]<void*, byte*, int>)F(o, i))(o, &b) == 0 && b != 0; }
    static int? Number(void* o, int i) { int n = 0; return ((delegate* unmanaged[Stdcall]<void*, int*, int>)F(o, i))(o, &n) == 0 ? n : null; }
    static void Switch(void* o, int i, bool on) => Check(((delegate* unmanaged[Stdcall]<void*, byte, int>)F(o, i))(o, on ? (byte)1 : (byte)0));
    static void Set(void* o, int i, int n) => Check(((delegate* unmanaged[Stdcall]<void*, int, int>)F(o, i))(o, n));
    static void Check(int result) { if (result > 2) throw new InvalidOperationException($"The driver answered {result}"); }

    static GraphicsState Amd(GraphicsSetting? change, int value)
    {
        var s = new GraphicsState();
        if (!NativeLibrary.TryLoad(Path.Combine(Environment.SystemDirectory, "amdadlx64.dll"), out var dll)) return s;
        var begin = (delegate* unmanaged[Cdecl]<ulong, void**, int>)NativeLibrary.GetExport(dll, "ADLXInitialize");
        void* system = null;
        if (begin(2ul << 48 | 125, &system) is not (0 or 1 or 2) || system == null)
        {
            // An older driver is asked in its own version.
            ulong own = 0;
            if (((delegate* unmanaged[Cdecl]<ulong*, int>)NativeLibrary.GetExport(dll, "ADLXQueryFullVersion"))(&own) != 0 || begin(own, &system) is not (0 or 1 or 2) || system == null) return s;
        }
        try
        {
            s = s with { Driver = true };
            var range = stackalloc int[3];
            void* cards = Get(system, 1), three = Get(system, 7), screens = Get(system, 3);
            if (cards != null && three != null)
                for (uint i = 0; i < Count(cards); i++)
                {
                    var card = At(cards, i); if (card == null) continue;
                    var limit = Get(three, 9, card);
                    if (limit != null && Yes(limit, 3))
                    {
                        if (change == GraphicsSetting.FrameLimit) { if (value > 0) { Switch(limit, 7, true); Set(limit, 8, value); } else Switch(limit, 7, false); }
                            if (s.FrameLimit is null && ((delegate* unmanaged[Stdcall]<void*, int*, int>)F(limit, 5))(limit, range) == 0 && range[1] > range[0])
                            s = s with { FrameLimit = Yes(limit, 4) ? Number(limit, 6) ?? 0 : 0, LeastLimit = range[0], MostLimit = range[1] };
                    }
                    Release(limit);
                    var wait = Get(three, 8, card);
                    if (wait != null && Yes(wait, 3))
                    {
                        if (change == GraphicsSetting.Tearing) Set(wait, 6, (Tearing)value switch { Tearing.Allowed => 0, Tearing.Never => 3, _ => 1 });
                        if (Number(wait, 5) is { } mode) s = s with { Tearing = s.Tearing ?? mode switch { 0 => Tearing.Allowed, 3 => Tearing.Never, _ => Tearing.GameDecides } };
                    }
                    Release(wait); Release(card);
                }
            var list = screens == null ? null : Get(screens, 4);
            if (list != null)
                for (uint i = 0; i < Count(list); i++)
                {
                    var screen = At(list, i); if (screen == null) continue;
                    var sync = Get(screens, 9, screen);
                    if (sync != null && Yes(sync, 3))
                    {
                        if (change == GraphicsSetting.Vrr) Switch(sync, 5, value != 0);
                        s = s with { Vrr = s.Vrr == true || Yes(sync, 4) };
                    }
                    Release(sync); Release(screen);
                }
            Release(list); Release(screens); Release(three); Release(cards);
            return s;
        }
        finally { ((delegate* unmanaged[Cdecl]<int>)NativeLibrary.GetExport(dll, "ADLXTerminate"))(); }
    }

    // ---- HDR. Windows 11 24H2 keeps HDR apart from its other colour modes; earlier versions have one switch for both. ----
    [DllImport("user32")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32")] static extern int QueryDisplayConfig(uint flags, ref uint paths, byte* path, ref uint modes, byte* mode, nint topology);
    [DllImport("user32")] static extern int DisplayConfigGetDeviceInfo(byte* packet);
    [DllImport("user32")] static extern int DisplayConfigSetDeviceInfo(byte* packet);

    static List<(ulong Adapter, uint Id)> Screens()
    {
        var found = new List<(ulong, uint)>();
        if (GetDisplayConfigBufferSizes(2, out var paths, out var modes) != 0) return found;
        byte[] p = new byte[paths * 72 + 1], m = new byte[modes * 64 + 1];
        fixed (byte* pp = p, mm = m)
            if (QueryDisplayConfig(2, ref paths, pp, ref modes, mm, 0) == 0)
                for (var i = 0; i < paths; i++) found.Add((BitConverter.ToUInt64(p, i * 72 + 20), BitConverter.ToUInt32(p, i * 72 + 28)));
        return found;
    }
    static void Head(byte* packet, int type, int size, (ulong Adapter, uint Id) screen) { *(int*)packet = type; *(int*)(packet + 4) = size; *(ulong*)(packet + 8) = screen.Adapter; *(uint*)(packet + 16) = screen.Id; }
    /// <summary>Null when the screen has no HDR.</summary>
    static bool? HdrOf((ulong, uint) screen, out bool separate)
    {
        var packet = stackalloc byte[40];
        Head(packet, 15, 36, screen);
        separate = DisplayConfigGetDeviceInfo(packet) == 0;
        if (separate) { var v = *(uint*)(packet + 20); return (v & 16) == 0 ? null : (v & 32) != 0; }
        Head(packet, 9, 32, screen);
        if (DisplayConfigGetDeviceInfo(packet) != 0) return null;
        var old = *(uint*)(packet + 20);
        return (old & 1) == 0 || (old & 8) != 0 ? null : (old & 2) != 0;
    }
    static bool? Hdr() { bool? any = null; foreach (var s in Screens()) if (HdrOf(s, out _) is { } on) any = any == true || on; return any; }
    static void SetHdr(bool on)
    {
        var packet = stackalloc byte[24];
        foreach (var s in Screens())
        {
            if (HdrOf(s, out var separate) is null) continue;
            Head(packet, separate ? 16 : 10, 24, s); *(uint*)(packet + 20) = on ? 1u : 0;
            if (DisplayConfigSetDeviceInfo(packet) is var r and not 0) throw new InvalidOperationException($"Windows answered {r}");
        }
    }
}
