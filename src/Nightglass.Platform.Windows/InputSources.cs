using System.Runtime.InteropServices;
using System.Text;
using Nightglass.Core.Input;
namespace Nightglass.Platform.Windows;

/// <summary>
/// Reads controllers, keyboard and vendor HID devices in user mode, and feeds the router. It never swallows
/// input, so games keep receiving everything. No driver, hook or injection is involved.
/// </summary>
public sealed class InputSources(InputRouter router, Action<string> log) : IDisposable
{
    readonly CancellationTokenSource _stop = new();
    readonly HidButtonDetector _hid = new();
    readonly XInput _pads = new();
    readonly bool[] _keys = new bool[256];
    volatile Action<string>? _learn;
    volatile int[] _watchedKeys = [];

    public void Start()
    {
        new Thread(Poll) { IsBackground = true, Name = "LAUNCHR input" }.Start();
        new Thread(HidLoop) { IsBackground = true, Name = "LAUNCHR HID" }.Start();
    }

    /// <summary>Only bound keys are looked at, so ordinary typing is never observed.</summary>
    public void Watch(BindingSet set)
    {
        _watchedKeys = [.. Bound(set), .. VolumeKeys];
        router.Load(set);
    }
    static readonly int[] VolumeKeys = [0xAD, 0xAE, 0xAF]; // mute, down, up
    /// <summary>A volume button on the device or a keyboard was pressed, or is held: 0 for mute, otherwise the direction. Explorer acts on these when it runs.</summary>
    public event Action<int>? Volume;
    long _volumeNext;

    static int[] Bound(BindingSet set) => set.Bindings.SelectMany(b => b.Buttons).Where(b => b.StartsWith("key:", StringComparison.Ordinal))
            .Select(b => int.TryParse(b.AsSpan(4), System.Globalization.NumberStyles.HexNumber, null, out var k) && k is > 0 and < 256 ? k : 0).Where(k => k > 0).Distinct().ToArray();

    /// <summary>Waits for the next button on any device. Null after the time limit.</summary>
    public async Task<string?> LearnAsync(TimeSpan limit)
    {
        var found = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        await Task.Delay(400); // let go of the button that opened this screen
        _learn = b => found.TrySetResult(b);
        try { return await found.Task.WaitAsync(limit); }
        catch (TimeoutException) { return null; }
        finally { _learn = null; }
    }

    public static string Describe(string button)
    {
        if (button.StartsWith("pad:", StringComparison.Ordinal)) return button switch { KnownPads.Guide => "Guide", KnownPads.LegionL => "Legion L", KnownPads.LegionR => "Legion R", KnownPads.BackLeft => "Y1", KnownPads.BackRight => "Y2", _ => "Controller " + button[4..] };
        if (button.StartsWith("key:", StringComparison.Ordinal))
        {
            var scan = Native.MapVirtualKey(Convert.ToUInt32(button[4..], 16), 0);
            var name = new StringBuilder(64);
            return Native.GetKeyNameText((int)(scan << 16), name, 64) > 0 ? name + " key" : "Key " + button[4..];
        }
        var parts = button.Split(':');
        return $"Device button ({parts[1]}:{parts[2]})";
    }

    void Down(string b) { if (_learn is { } l) l(b); else router.Press(b, DateTimeOffset.UtcNow); }
    void Up(string b) => router.Release(b, DateTimeOffset.UtcNow);

    void Poll()
    {
        var pads = new GuideFilter(Down, Up); _guide = pads;
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                pads.Active = _own;
                _pads.Poll(b => pads.Down(b, Environment.TickCount64), b => pads.Up(b, Environment.TickCount64), () => router.ReleaseAll("pad:"));
                pads.Tick(Environment.TickCount64);
                var learning = _learn is not null;
                for (var i = 0; i < (learning ? 254 : _watchedKeys.Length); i++)
                {
                    var key = learning ? i + 1 : _watchedKeys[i];
                    if (learning && key is <= 6 or 0xE8 or (>= 0xA0 and <= 0xA5)) continue; // mouse buttons, our own key, left/right duplicates
                    var down = (Native.GetAsyncKeyState(key) & 0x8000) != 0;
                    if (!learning && key is >= 0xAD and <= 0xAF) Turn(key, down);
                    if (down == _keys[key]) continue;
                    _keys[key] = down;
                    if (down) Down($"key:{key:X2}"); else Up($"key:{key:X2}");
                }
                router.Tick(DateTimeOffset.UtcNow);
            }
            catch (Exception e) { log($"Input polling: {e.Message}"); Thread.Sleep(1000); }
            Thread.Sleep(16);
        }
    }

    // As Windows does it: one step at once, and more while the button is held.
    void Turn(int key, bool down)
    {
        if (!down) return;
        var now = Environment.TickCount64;
        if (!_keys[key]) _volumeNext = now + 450; else if (key == 0xAD || now < _volumeNext) return; else _volumeNext = now + 90;
        Volume?.Invoke(key == 0xAD ? 0 : key == 0xAF ? 1 : -1);
    }

    /// <summary>Holds a key down in Windows, or lets it go, for a button that stands for it.</summary>
    public static void MoveKey(string key, bool down)
    {
        if (!ushort.TryParse(key, System.Globalization.NumberStyles.HexNumber, null, out var vk) || vk is 0 or > 254) return;
        // Games often look at the place of the key and not at its code.
        Native.INPUT[] one = [new() { type = 1, ki = new() { vk = vk, scan = (ushort)Native.MapVirtualKey(vk, 0), flags = (down ? 0u : 2u) | (vk is >= 0x21 and <= 0x28 or 0x2D or 0x2E or 0x5B or 0x5C ? 1u : 0u) } }];
        Native.SendInput(1, one, Marshal.SizeOf<Native.INPUT>());
    }

    void HidLoop()
    {
        try
        {
            var window = Native.CreateWindowEx(0, "Message", null, 0, 0, 0, 0, 0, -3, 0, 0, 0);
            if (window == 0) { log("No window for vendor buttons"); return; }
            Native.SetTimer(window, 1, 5000, 0); // wakes the loop so newly attached devices are found
            var devices = Find(window);
            var nextScan = Environment.TickCount64 + 5000;
            while (!_stop.IsCancellationRequested && Native.GetMessage(out var m, 0, 0, 0) > 0)
            {
                if (m.message == Native.WM_INPUT) OnInput(m.l, devices);
                Native.DispatchMessage(ref m);
                if (Environment.TickCount64 > nextScan) { devices = Find(window); nextScan = Environment.TickCount64 + 5000; }
            }
        }
        catch (Exception e) { log($"Vendor buttons unavailable: {e.Message}"); }
    }

    // Vendor pages, plus the consumer and system-control pages that some devices use for extra buttons.
    const string Known = "known";
    readonly HashSet<string> _extra = [];
    volatile bool _own; volatile GuideFilter? _guide;
    Dictionary<nint, string> Find(nint window) { var all = Register(window); router.OwnButtons = _own = all.ContainsValue(Known); return all; }
    static Dictionary<nint, string> Register(nint window)
    {
        uint count = 0, size = (uint)Marshal.SizeOf<Native.RAWINPUTDEVICELIST>();
        Native.GetRawInputDeviceList(null, ref count, size);
        var list = new Native.RAWINPUTDEVICELIST[count];
        var got = Native.GetRawInputDeviceList(list, ref count, size);
        var devices = new Dictionary<nint, string>();
        var usages = new HashSet<(ushort, ushort)>();
        if (got == uint.MaxValue) return devices;
        foreach (var d in list.Take((int)got).Where(d => d.type == 2))
        {
            var info = new Native.RID_INFO { size = 32 };
            uint s = 32;
            if (Native.GetRawInputDeviceInfo(d.device, 0x2000000b, ref info, ref s) is 0 or uint.MaxValue) continue;
            if (info.page < 0xFF00 && (info.page, info.usage) is not ((0x0C, 0x01) or (0x01, 0x80))) continue;
            uint length = 1024; var name = new char[length];
            var path = Native.GetRawInputDeviceInfo(d.device, 0x20000007, name, ref length) is > 0 and not uint.MaxValue and var n ? new string(name, 0, (int)Math.Min(n, 1024)) : "";
            if (KnownPads.Reads(info.vendor, info.product, info.page, info.usage, path)) { devices[d.device] = Known; usages.Add((info.page, info.usage)); continue; }
            devices[d.device] = $"{info.vendor:X4}:{info.product:X4}:{info.page:X4}:{info.usage:X4}";
            usages.Add((info.page, info.usage));
        }
        var wanted = usages.Select(u => new Native.RAWINPUTDEVICE { page = u.Item1, usage = u.Item2, flags = 0x100 /* also in the background */, target = window }).ToArray();
        if (wanted.Length > 0) Native.RegisterRawInputDevices(wanted, (uint)wanted.Length, (uint)Marshal.SizeOf<Native.RAWINPUTDEVICE>());
        return devices;
    }

    void OnInput(nint handle, Dictionary<nint, string> devices)
    {
        var header = 8u + 2u * (uint)nint.Size;
        uint size = 0;
        Native.GetRawInputData(handle, 0x10000003, null, ref size, header);
        if (size < header + 8) return;
        var data = new byte[size];
        if (Native.GetRawInputData(handle, 0x10000003, data, ref size, header) == uint.MaxValue || BitConverter.ToUInt32(data, 0) != 2) return;
        if (!devices.TryGetValue((nint)BitConverter.ToInt64(data, 8), out var device)) return;
        var each = BitConverter.ToInt32(data, (int)header);
        var reports = BitConverter.ToInt32(data, (int)header + 4);
        for (var i = 0; i < reports && header + 8 + (i + 1L) * each <= size; i++)
        {
            if (device == Known)
            {
                if (KnownPads.Read(data.AsSpan((int)header + 8 + i * each, each)) is not { } now) continue;
                if (now.Contains(KnownPads.LegionL) || now.Contains(KnownPads.LegionR)) _guide?.Own(Environment.TickCount64);
                foreach (var b in _extra.Where(b => !now.Contains(b)).ToList()) { _extra.Remove(b); Up(b); }
                foreach (var b in now) if (_extra.Add(b)) Down(b);
                continue;
            }
            var (released, pressed) = _hid.OnReport(device, data.AsSpan((int)header + 8 + i * each, each), DateTimeOffset.UtcNow);
            if (released is not null) Up(released);
            if (pressed is not null) Down(pressed);
        }
    }

    public void Dispose() => _stop.Cancel();
}

/// <summary>Xbox-compatible controllers, including the guide button.</summary>
public sealed class XInput
{
    [StructLayout(LayoutKind.Sequential)] struct State { public uint packet; public ushort buttons; public byte lt, rt; public short lx, ly, rx, ry; public uint reserved; }
    delegate uint GetState(uint index, out State state);
    static readonly (ushort Mask, string Name)[] Buttons =
    [ (0x0001, "up"), (0x0002, "down"), (0x0004, "left"), (0x0008, "right"), (0x0010, "start"), (0x0020, "back"), (0x0040, "ls"), (0x0080, "rs"),
      (0x0100, "lb"), (0x0200, "rb"), (0x0400, "guide"), (0x1000, "a"), (0x2000, "b"), (0x4000, "x"), (0x8000, "y") ];

    readonly GetState? _get;
    readonly ushort[] _last = new ushort[4];
    readonly bool[] _connected = new bool[4];
    readonly long[] _retry = new long[4];

    public XInput()
    {
        var module = Native.LoadLibrary("xinput1_4.dll");
        if (module == 0) return;
        // Ordinal 100 is XInputGetState plus the guide button. It is not documented but has been stable since
        // Windows 8; ordinal 2 is the documented call and is used if 100 is ever removed.
        var address = Native.GetProcAddress(module, 100);
        if (address == 0) address = Native.GetProcAddress(module, 2);
        if (address != 0) _get = Marshal.GetDelegateForFunctionPointer<GetState>(address);
    }

    /// <summary>Left stick of the last controller that reported, -1..1.</summary>
    public (double X, double Y) LeftStick { get; private set; }
    public (double X, double Y) RightStick { get; private set; }

    public void Poll(Action<string> down, Action<string> up, Action disconnected)
    {
        if (_get is null) return;
        for (uint i = 0; i < 4; i++)
        {
            // Asking an empty slot is slow, so those are only checked every two seconds.
            if (!_connected[i] && Environment.TickCount64 < _retry[i]) continue;
            if (_get(i, out var s) != 0)
            {
                _retry[i] = Environment.TickCount64 + 2000;
                if (_connected[i]) { _connected[i] = false; _last[i] = 0; LeftStick = RightStick = default; disconnected(); }
                continue;
            }
            _connected[i] = true;
            LeftStick = (s.lx / 32768.0, s.ly / 32768.0);
            RightStick = (s.rx / 32768.0, s.ry / 32768.0);
            var changed = s.buttons ^ _last[i];
            _last[i] = s.buttons;
            if (changed == 0) continue;
            foreach (var (mask, name) in Buttons)
                if ((changed & mask) != 0) { if ((s.buttons & mask) != 0) down("pad:" + name); else up("pad:" + name); }
        }
    }
}
