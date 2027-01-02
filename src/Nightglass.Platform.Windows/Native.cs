using System.Runtime.InteropServices;
using System.Text;
namespace Nightglass.Platform.Windows;

static class Native
{
    public const uint WM_CLOSE = 0x10, WM_INPUT = 0xFF, WM_QUIT = 0x12, WM_EXPLORER_EXIT = 0x5B4;

    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern nint FindWindow(string? cls, string? title);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern nint FindWindowEx(nint parent, nint after, string? cls, string? title);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetWindowText(nint h, System.Text.StringBuilder s, int most);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool PostMessage(nint h, uint msg, nint w, nint l);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32")] public static extern bool ShowWindow(nint h, int cmd);
    [DllImport("user32")] public static extern bool SetForegroundWindow(nint h);
    [DllImport("user32")] public static extern nint GetForegroundWindow();
    [DllImport("user32")] public static extern int GetSystemMetrics(int i);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int MessageBox(nint h, string text, string title, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetKeyNameText(int l, StringBuilder text, int size);
    [DllImport("user32")] public static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32")] public static extern bool EnumWindows(EnumProc f, nint l);
    public delegate bool EnumProc(nint h, nint l);
    [DllImport("user32")] public static extern bool IsWindowVisible(nint h);
    [DllImport("user32", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public KEYBDINPUT ki; public long pad; }
    // The same structure in its mouse form.
    [DllImport("user32", SetLastError = true)] public static extern uint SendInput(uint n, MOUSEINPUT[] inputs, int size);
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public uint type; public int pad, x, y, data; public uint flags, time; public nint extra; }

    [DllImport("user32")] public static extern bool GetWindowRect(nint h, out RECT r);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int left, top, right, bottom; }
    [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; }
    [DllImport("user32")] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int height, uint flags);
    [DllImport("user32")] public static extern nint GetWindow(nint h, uint relation);
    [DllImport("user32")] public static extern bool IsIconic(nint h);
    [DllImport("user32")] public static extern bool IsZoomed(nint h);
    [DllImport("user32")] public static extern bool ShowWindowAsync(nint h, int cmd);
    [DllImport("user32", EntryPoint = "GetWindowLongW")] public static extern int GetWindowLong(nint h, int i);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassName(nint h, StringBuilder text, int size);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetWindowTextLength(nint h);
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(nint h, uint attribute, out int value, int size);
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public nint extra; }

    [DllImport("kernel32", SetLastError = true)] public static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32")] public static extern bool CloseHandle(nint h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(nint h, uint flags, StringBuilder name, ref uint size);
    [DllImport("kernel32")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32")] public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [StructLayout(LayoutKind.Sequential)] public struct MEMORYSTATUSEX { public uint length, load; public ulong totalPhys, availPhys, totalPage, availPage, totalVirtual, availVirtual, ext; }
    [DllImport("kernel32")] public static extern bool GetSystemPowerStatus(out POWERSTATUS s);
    [StructLayout(LayoutKind.Sequential)] public struct POWERSTATUS { public byte ac, flag, percent, reserved; public uint life, full; }

    [DllImport("powrprof", SetLastError = true)] public static extern bool SetSuspendState(bool hibernate, bool force, bool disableWake);
    [DllImport("powrprof")] public static extern uint PowerGetActiveScheme(nint root, out nint scheme);
    [DllImport("powrprof")] public static extern uint PowerSetActiveScheme(nint root, in Guid scheme);
    [DllImport("powrprof")] public static extern uint PowerReadACValueIndex(nint root, in Guid scheme, in Guid sub, in Guid setting, out uint value);
    [DllImport("powrprof")] public static extern uint PowerReadDCValueIndex(nint root, in Guid scheme, in Guid sub, in Guid setting, out uint value);
    [DllImport("powrprof")] public static extern uint PowerWriteACValueIndex(nint root, in Guid scheme, in Guid sub, in Guid setting, uint value);
    [DllImport("powrprof")] public static extern uint PowerWriteDCValueIndex(nint root, in Guid scheme, in Guid sub, in Guid setting, uint value);
    [DllImport("kernel32")] public static extern nint LocalFree(nint p);

    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettings(string? device, int mode, ref DEVMODE m);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int ChangeDisplaySettingsEx(string? device, ref DEVMODE m, nint hwnd, uint flags, nint param);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string deviceName;
        public ushort specVersion, driverVersion, size, driverExtra; public uint fields;
        public int x, y; public uint orientation, fixedOutput;
        public short color, duplex, yResolution, ttOption, collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string formName;
        public ushort logPixels; public uint bitsPerPel, width, height, displayFlags, frequency;
        public uint icmMethod, icmIntent, mediaType, ditherType, reserved1, reserved2, panningWidth, panningHeight;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern nint LoadLibrary(string name);
    [DllImport("kernel32")] public static extern nint GetProcAddress(nint module, nint ordinal);

    // Raw input
    [DllImport("user32")] public static extern nint SetTimer(nint h, nint id, uint ms, nint f);
    [DllImport("user32", SetLastError = true)] public static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, uint n, uint size);
    [StructLayout(LayoutKind.Sequential)] public struct RAWINPUTDEVICE { public ushort page, usage; public uint flags; public nint target; }
    [DllImport("user32", SetLastError = true)] public static extern uint GetRawInputDeviceList([Out] RAWINPUTDEVICELIST[]? list, ref uint n, uint size);
    [StructLayout(LayoutKind.Sequential)] public struct RAWINPUTDEVICELIST { public nint device; public uint type; }
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern uint GetRawInputDeviceInfo(nint device, uint command, ref RID_INFO data, ref uint size);
    [DllImport("user32", EntryPoint = "GetRawInputDeviceInfoW", CharSet = CharSet.Unicode, SetLastError = true)] public static extern uint GetRawInputDeviceInfo(nint device, uint command, [Out] char[] data, ref uint size);
    [StructLayout(LayoutKind.Explicit, Size = 32)] public struct RID_INFO { [FieldOffset(0)] public uint size; [FieldOffset(4)] public uint type; [FieldOffset(8)] public uint vendor; [FieldOffset(12)] public uint product; [FieldOffset(16)] public uint version; [FieldOffset(20)] public ushort page; [FieldOffset(22)] public ushort usage; }
    [DllImport("user32", SetLastError = true)] public static extern uint GetRawInputData(nint raw, uint command, [Out] byte[]? data, ref uint size, uint headerSize);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern nint CreateWindowEx(uint ex, string cls, string? name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetMessage(out MSG m, nint h, uint min, uint max);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern nint DispatchMessage(ref MSG m);
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public nint hwnd; public uint message; public nint w, l; public uint time; public int x, y; }

    /// <summary>
    /// Windows only lets a process take the foreground if it received the last input. Sending an unassigned
    /// key satisfies that rule and does nothing in any application.
    /// </summary>
    public static void Activate(nint window)
    {
        const ushort unassigned = 0xE8;
        INPUT[] keys = [new() { type = 1, ki = new() { vk = unassigned } }, new() { type = 1, ki = new() { vk = unassigned, flags = 2 } }];
        SendInput(2, keys, Marshal.SizeOf<INPUT>());
        if (IsIconic(window)) ShowWindow(window, 9); // a game that minimised itself when a menu opened
        SetForegroundWindow(window);
    }
}
