using System.Runtime.InteropServices;
namespace Nightglass.Platform.Linux;

/// <summary>Reads controllers and keys from the kernel. Nothing is taken away from games: every reader gets every press.</summary>
/// <param name="guide">The name for the guide button of the controller that is part of the device. One that is connected to it keeps its own.</param>
public sealed unsafe class Evdev(bool keys, Action<string>? log = null, string guide = "pad:guide")
{
    [DllImport("libc", SetLastError = true)] static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
    [DllImport("libc")] static extern int close(int fd);
    [DllImport("libc", SetLastError = true)] static extern nint read(int fd, void* data, nint size);
    [DllImport("libc", SetLastError = true)] static extern int ioctl(int fd, nuint request, void* data);
    [StructLayout(LayoutKind.Sequential)] struct Event { public long Seconds, Micros; public ushort Type, Code; public int Value; }
    [StructLayout(LayoutKind.Sequential)] struct Axis { public int Value, Min, Max, Fuzz, Flat, Resolution; }

    const int Again = 11, KeyType = 1, AxisType = 3, SynType = 0, Dropped = 3, South = 0x130;
    // The kernel's Xbox driver calls X "north" and Y "west", and so do the pads that are made to look like one.
    static readonly Dictionary<int, string> Buttons = new() { [0x130] = "a", [0x131] = "b", [0x133] = "x", [0x134] = "y", [0x136] = "lb", [0x137] = "rb", [0x13a] = "back", [0x13b] = "start", [0x13c] = "guide", [0x13d] = "ls", [0x13e] = "rs", [0x2c4] = "y2", [0x2c5] = "r5", [0x2c6] = "y1", [0x2c7] = "l5", [0x224] = "y1", [0x225] = "y2", [0x226] = "l5", [0x227] = "r5", [0x220] = "up", [0x221] = "down", [0x222] = "left", [0x223] = "right" };

    sealed class Device
    {
        public required string Path;
        public int File;
        public bool Pad, Sony, BuiltIn;
        public readonly Dictionary<int, Axis> Axes = [];
        public readonly HashSet<string> Down = [];
    }
    readonly Dictionary<string, Device?> _devices = [];
    long _next;

    public (double X, double Y) LeftStick { get; private set; }
    public (double X, double Y) RightStick { get; private set; }

    static nuint Request(int number, int size) => (nuint)(2u << 30 | (uint)size << 16 | 0x45u << 8 | (uint)number); // _IOC(_IOC_READ, 'E', …)
    static bool Has(byte[] bits, int n) => n / 8 < bits.Length && (bits[n / 8] >> n % 8 & 1) != 0;

    void Scan()
    {
        string[] now;
        try { now = Directory.GetFiles("/dev/input", "event*"); } catch (DirectoryNotFoundException) { return; }
        foreach (var gone in _devices.Keys.Except(now).ToList()) { if (_devices[gone] is { } d) close(d.File); _devices.Remove(gone); }
        foreach (var path in now) if (!_devices.TryGetValue(path, out var known) || known is null && File.GetLastWriteTimeUtc(path) > DateTime.UtcNow.AddSeconds(-20)) _devices[path] = Open(path);
    }

    Device? Open(string path)
    {
        var f = open(path, 0x800 | 0x80000); // not waiting, not inherited
        if (f < 0) return null;
        var bits = new byte[96]; var name = new byte[128]; var id = new ushort[4];
        fixed (byte* p = bits) ioctl(f, Request(0x20 + KeyType, bits.Length), p);
        fixed (byte* p = name) ioctl(f, Request(0x06, name.Length), p);
        fixed (ushort* p = id) ioctl(f, Request(0x02, 8), p);
        var title = System.Text.Encoding.UTF8.GetString(name).TrimEnd('\0');
        var pad = Has(bits, South) && !title.Contains("LAUNCHR", StringComparison.Ordinal);
        if (!pad && !(keys && (Has(bits, 116) || Has(bits, 115) || Has(bits, 30) || Has(bits, 0xB8)))) { close(f); return null; } // power, louder, A, F14
        if (!pad && title.Contains("LAUNCHR", StringComparison.Ordinal)) { close(f); return null; }
        var d = new Device { Path = path, File = f, Pad = pad, Sony = id[1] == 0x054C || id[1] == 0x057E, BuiltIn = pad && MadeBySoftware(path) };
        if (pad) foreach (var a in new[] { 0, 1, 3, 4, 16, 17 }) { Axis info; if (ioctl(f, Request(0x40 + a, sizeof(Axis)), &info) >= 0) d.Axes[a] = info; }
        log?.Invoke($"{(pad ? "Controller" : "Keys")}: {title}");
        return d;
    }

    /// <summary>InputPlumber puts a controller made of software in the place of the one that a handheld has. Connected ones, by Bluetooth too, have another place.</summary>
    static bool MadeBySoftware(string path)
    {
        try { return new DirectoryInfo("/sys/class/input/" + Path.GetFileName(path)).ResolveLinkTarget(true)?.FullName.StartsWith("/sys/devices/virtual/input/", StringComparison.Ordinal) == true; }
        catch (IOException) { return false; }
    }

    /// <summary>The buttons on the back arrive as extra buttons of an Xbox Elite controller.</summary>
    public static string Describe(string button) => SystemControls.Device.Buttons.FirstOrDefault(b => b.Button == button).Name is { } printed ? printed : button.StartsWith("key:", StringComparison.Ordinal) ? Keys.Name(Convert.ToInt32(button[4..], 16)) : "Controller " + button[(button.IndexOf(':') + 1)..];

    /// <summary>Hands on everything since the last call. Keys arrive as "key:" and the Windows number of the key.</summary>
    public void Poll(Action<string> down, Action<string> up, Action disconnected)
    {
        if (Environment.TickCount64 >= _next) { _next = Environment.TickCount64 + 2000; Scan(); }
        const int most = 64;
        var events = stackalloc Event[most];
        foreach (var d in _devices.Values.ToList())
        {
            if (d is null) continue;
            while (true)
            {
                var n = read(d.File, events, most * sizeof(Event));
                if (n <= 0)
                {
                    if (n < 0 && Marshal.GetLastPInvokeError() is Again or 4) break;
                    close(d.File); _devices.Remove(d.Path);
                    if (d.Pad) { LeftStick = RightStick = default; disconnected(); }
                    break;
                }
                for (var i = 0; i < n / sizeof(Event); i++) Take(d, events[i], down, up, disconnected);
                if (n < most * sizeof(Event)) break;
            }
        }
    }

    void Take(Device d, Event e, Action<string> down, Action<string> up, Action disconnected)
    {
        void Set(string name, bool on) { if (on ? d.Down.Add(name) : d.Down.Remove(name)) (on ? down : up)(name); }
        if (e.Type == SynType && e.Code == Dropped) { d.Down.Clear(); disconnected(); return; } // too much at once: begin again
        if (e.Type == KeyType && e.Value != 2)
        {
            if (d.Pad) { if (Buttons.TryGetValue(e.Code, out var b)) Set(d.BuiltIn && b == "guide" ? guide : "pad:" + (d.Sony && b is "x" or "y" ? b == "x" ? "y" : "x" : b), e.Value == 1); }
            else if (Keys.Windows.TryGetValue(e.Code, out var k)) Set($"key:{k:X2}", e.Value == 1);
        }
        if (e.Type != AxisType || !d.Axes.TryGetValue(e.Code, out var a)) return;
        if (e.Code is 16 or 17)
        {
            var (less, more) = e.Code == 16 ? ("pad:left", "pad:right") : ("pad:up", "pad:down");
            Set(less, e.Value < 0); Set(more, e.Value > 0);
            return;
        }
        var v = a.Max > a.Min ? Math.Clamp((e.Value - a.Min) * 2.0 / (a.Max - a.Min) - 1, -1, 1) : 0;
        switch (e.Code) { case 0: LeftStick = (v, LeftStick.Y); break; case 1: LeftStick = (LeftStick.X, -v); break; case 3: RightStick = (v, RightStick.Y); break; case 4: RightStick = (RightStick.X, -v); break; }
    }
}

/// <summary>The kernel's numbers for keys, and the Windows numbers that LAUNCHR's button settings use.</summary>
static class Keys
{
    public static readonly IReadOnlyDictionary<int, int> Windows = Make();
    static Dictionary<int, int> Make()
    {
        var all = new Dictionary<int, int>
        {
            [1] = 0x1B, [14] = 0x08, [15] = 0x09, [28] = 0x0D, [57] = 0x20, [29] = 0x11, [97] = 0x11, [42] = 0x10, [54] = 0x10, [56] = 0x12, [100] = 0x12, [125] = 0x5B, [126] = 0x5C,
            [102] = 0x24, [103] = 0x26, [104] = 0x21, [105] = 0x25, [106] = 0x27, [107] = 0x23, [108] = 0x28, [109] = 0x22, [110] = 0x2D, [111] = 0x2E,
            [113] = 0xAD, [114] = 0xAE, [115] = 0xAF, [116] = 0x5F, [87] = 0x7A, [88] = 0x7B
        };
        void Row(int first, string letters) { for (var i = 0; i < letters.Length; i++) all[first + i] = letters[i]; }
        Row(2, "1234567890"); Row(16, "QWERTYUIOP"); Row(30, "ASDFGHJKL"); Row(44, "ZXCVBNM");
        for (var i = 0; i < 10; i++) all[59 + i] = 0x70 + i; // F1 to F10
        for (var i = 0; i < 12; i++) all[183 + i] = 0x7C + i; // F13 to F24
        return all;
    }
    /// <summary>Kernel number and whether Shift is held, on a US keyboard.</summary>
    public static readonly IReadOnlyDictionary<char, (int Key, bool Shift)> Letters = MakeLetters();
    static Dictionary<char, (int, bool)> MakeLetters()
    {
        var all = new Dictionary<char, (int, bool)> { [' '] = (57, false), ['\n'] = (28, false), ['\t'] = (15, false) };
        void Row(int first, string plain, string shifted) { for (var i = 0; i < plain.Length; i++) { all[plain[i]] = (first + i, false); all[shifted[i]] = (first + i, true); } }
        Row(2, "1234567890-=", "!@#$%^&*()_+"); Row(16, "qwertyuiop[]", "QWERTYUIOP{}"); Row(30, "asdfghjkl;'`", "ASDFGHJKL:\"~"); Row(43, "\\zxcvbnm,./", "|ZXCVBNM<>?");
        return all;
    }
    public static string Name(int windows) => windows switch
    {
        0x1B => "Escape", 0x08 => "Backspace", 0x09 => "Tab", 0x0D => "Enter", 0x20 => "Space", 0x11 => "Ctrl", 0x10 => "Shift", 0x12 => "Alt", 0x5B or 0x5C => "Super", 0x24 => "Home", 0x23 => "End", 0x21 => "Page Up", 0x22 => "Page Down",
        0x25 => "Left", 0x26 => "Up", 0x27 => "Right", 0x28 => "Down", 0x2D => "Insert", 0x2E => "Delete", 0xAD => "Mute", 0xAE => "Volume down", 0xAF => "Volume up", 0x5F => "Power",
        >= 0x70 and <= 0x87 => "F" + (windows - 0x6F), >= 0x30 and <= 0x5A => ((char)windows).ToString(), _ => windows.ToString("X2")
    } + " key";
}
