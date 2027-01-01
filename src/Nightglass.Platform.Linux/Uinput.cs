using System.Runtime.InteropServices;
namespace Nightglass.Platform.Linux;

/// <summary>A mouse and a keyboard that the controller moves and types with, in windows of stores.</summary>
public sealed unsafe class Uinput(Action<string> log)
{
    [DllImport("libc", SetLastError = true)] static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
    [DllImport("libc", SetLastError = true)] static extern nint write(int fd, void* data, nint size);
    [DllImport("libc", SetLastError = true)] static extern int ioctl(int fd, nuint request, nint value);
    [StructLayout(LayoutKind.Sequential)] struct Event { public long Seconds, Micros; public ushort Type, Code; public int Value; }
    [StructLayout(LayoutKind.Sequential)] struct Setup { public ushort Bus, Vendor, Product, Version; public fixed byte Name[80]; public uint Effects; }

    readonly Lock _gate = new();
    int _mouse = -1, _keys = -1;
    bool _failed;
    int _wheel;

    static int Create(string name, bool mouse)
    {
        var f = open("/dev/uinput", 1 | 0x800 | 0x80000);
        if (f < 0) return -1;
        static nuint Io(int n, int size) => (nuint)((size == 0 ? 0u : 1u << 30) | (uint)size << 16 | 0x55u << 8 | (uint)n);
        void Bit(int kind, int n) => ioctl(f, Io(kind, 4), n);
        Bit(100, 1); // buttons and keys
        if (mouse) { Bit(100, 2); Bit(101, 0x110); Bit(101, 0x111); Bit(102, 0); Bit(102, 1); Bit(102, 8); Bit(102, 11); }
        else { for (var k = 1; k < 120; k++) Bit(101, k); for (var k = 183; k < 195; k++) Bit(101, k); }
        var setup = new Setup { Bus = 6, Vendor = 0x4C41, Product = (ushort)(mouse ? 1 : 2), Version = 1 };
        for (var i = 0; i < name.Length; i++) setup.Name[i] = (byte)name[i];
        ioctl(f, Io(3, sizeof(Setup)), (nint)(&setup));
        return ioctl(f, Io(1, 0), 0) < 0 ? -1 : f;
    }
    /// <summary>The window system needs a moment to notice a new device, so they are made when a store opens.</summary>
    public void Prepare()
    {
        lock (_gate)
        {
            if (_mouse >= 0 || _failed) return;
            (_mouse, _keys) = (Create("LAUNCHR pointer", true), Create("LAUNCHR keyboard", false));
            _failed = _mouse < 0 || _keys < 0;
            if (_failed) log("There is no virtual mouse or keyboard: /dev/uinput cannot be opened");
        }
    }
    /// <summary>Holds a key down, or lets it go, for a button that stands for it.</summary>
    /// <param name="windows">The Windows number of the key, in hexadecimal digits.</param>
    public void Hold(string windows, bool down)
    {
        if (!int.TryParse(windows, System.Globalization.NumberStyles.HexNumber, null, out var w) || Keys.Windows.FirstOrDefault(k => k.Value == w).Key is not (> 0 and var key)) return;
        PrepareKeys();
        lock (_gate) { Send(_keys, 1, key, down ? 1 : 0); Send(_keys, 0, 0, 0); }
    }
    /// <summary>Only the keyboard: a mouse would show its arrow.</summary>
    public void PrepareKeys()
    {
        lock (_gate)
        {
            if (_keys >= 0 || _failed) return;
            _keys = Create("LAUNCHR keys", false);
            if (_failed = _keys < 0) log("There is no virtual keyboard: /dev/uinput cannot be opened");
        }
    }
    static void Send(int f, int type, int code, int value) { if (f < 0) return; var e = new Event { Type = (ushort)type, Code = (ushort)code, Value = value }; write(f, &e, sizeof(Event)); }
    public void Move(int x, int y) { Prepare(); lock (_gate) { if (x != 0) Send(_mouse, 2, 0, x); if (y != 0) Send(_mouse, 2, 1, y); Send(_mouse, 0, 0, 0); } }
    public void Button(bool left, bool down) { Prepare(); lock (_gate) { Send(_mouse, 1, left ? 0x110 : 0x111, down ? 1 : 0); Send(_mouse, 0, 0, 0); } }
    /// <param name="amount">120 for one notch, as on Windows.</param>
    public void Wheel(int amount)
    {
        Prepare();
        lock (_gate)
        {
            _wheel += amount;
            Send(_mouse, 2, 11, amount);
            if (_wheel / 120 is var notches and not 0) { Send(_mouse, 2, 8, notches); _wheel -= notches * 120; }
            Send(_mouse, 0, 0, 0);
        }
    }
    void Stroke(int key, bool shift)
    {
        void One(int k, int v) { Send(_keys, 1, k, v); Send(_keys, 0, 0, 0); }
        if (shift) One(42, 1);
        One(key, 1); One(key, 0);
        if (shift) One(42, 0);
    }
    public void Press(int key, bool shift = false) { Prepare(); lock (_gate) Stroke(key, shift); }
    /// <summary>Letters that a US keyboard does not have are left out.</summary>
    public void Type(string text) { Prepare(); lock (_gate) foreach (var c in text) if (Keys.Letters.TryGetValue(c, out var k)) Stroke(k.Key, k.Shift); }
}
