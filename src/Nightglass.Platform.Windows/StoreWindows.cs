using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Nightglass.Contracts;
using Nightglass.Core.Windows;
namespace Nightglass.Platform.Windows;

/// <summary>Finds, places and drives the windows of a store. Only ordinary window and input calls, nothing is injected.</summary>
public sealed class StoreWindows(Action<string> log)
{
    static readonly HashSet<string> Desktop = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow"];
    static readonly string Here = Prefix(AppContext.BaseDirectory);
    WindowArranger? _arranger;
    string? _folder;

    /// <summary>One program is meant when the path ends in .exe, otherwise everything in the folder.</summary>
    internal static string Prefix(string folder) => folder.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetFullPath(folder) : Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
    static readonly string SignIn = Here + "Nightglass.SignIn.exe";
    /// <summary>The window with a store's sign-in page is ours, but it is shown inside the launcher like a store.</summary>
    static bool Own(string? path) => Under(path, Here) && !SignIn.Equals(path, StringComparison.OrdinalIgnoreCase);
    static bool Under(string? path, string? prefix) => path is not null && prefix is not null && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    /// <summary>Steam keeps games below its own folder, and those are not part of the client.</summary>
    static bool OfClient(string? path, string? prefix) => Under(path, prefix) && path!.IndexOf(@"\steamapps\", prefix!.Length - 1, StringComparison.OrdinalIgnoreCase) < 0;

    public void Begin(string? folder)
    {
        _folder = folder is null ? null : Prefix(folder);
        _arranger = new(Look().Select(w => w.Id));
    }

    public int Arrange(Box? area, bool mayRaise)
    {
        if (_arranger is null) return 0;
        var front = Native.GetForegroundWindow();
        var ours = front == 0 || IsOurs(front);
        foreach (var s in _arranger.Arrange(Look(), area, mayRaise && ours))
        {
            if (s.Restore) Native.ShowWindow(s.Id, 9);
            if (s.Place is { } b)
            {
                log($"Window {s.Id:X} \"{Class(s.Id)}\" to {b}");
                if (!Native.SetWindowPos(s.Id, 0, b.X, b.Y, b.Width, b.Height, 0x4 | 0x10 | 0x4000)) log($"Not moved, error {Marshal.GetLastWin32Error()}"); // keep order, do not activate, do not wait for it
            }
            if (s.Raise && mayRaise) Raise(s.Id);
        }
        return _arranger.Showing;
    }

    // Windows may refuse the foreground to a program that did not get the last input. The order of windows is free to change.
    static void Raise(nint h)
    {
        const uint only = 0x1 | 0x2 | 0x10 | 0x4000; // size, place and activation stay
        Native.SetWindowPos(h, -1, 0, 0, 0, 0, only);
        Native.SetWindowPos(h, -2, 0, 0, 0, 0, only);
        Native.Activate(h);
    }

    public void End(bool minimise)
    {
        if (_arranger is not null && minimise)
            foreach (var w in Look().Where(w => w.OfStore && !w.Minimized && !w.Owned)) Native.ShowWindowAsync(w.Id, 7); // minimised, and nothing else is activated
        _arranger = null;
        _folder = null;
    }

    static string? PathOf(nint h) { Native.GetWindowThreadProcessId(h, out var pid); return GameProcesses.ImagePath(pid); }
    static bool IsOurs(nint h) => Own(PathOf(h));
    static string Class(nint h) { var s = new StringBuilder(128); Native.GetClassName(h, s, 128); return s.ToString(); }

    List<WindowFact> Look()
    {
        var all = new List<WindowFact>();
        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h) || Native.GetWindowTextLength(h) == 0) return true; // menus and tips have no title
            var style = Native.GetWindowLong(h, -16);
            var extra = Native.GetWindowLong(h, -20);
            if ((extra & 0x80) != 0 || (extra & 0x08000000) != 0) return true; // tool windows, and those that never become active
            if (Native.DwmGetWindowAttribute(h, 14, out var hidden, 4) == 0 && hidden != 0) return true; // present but not drawn
            if (!Native.GetWindowRect(h, out var r) || r.right - r.left < 100 || r.bottom - r.top < 60 && !Native.IsIconic(h)) return true;
            if (Desktop.Contains(Class(h))) return true;
            var path = PathOf(h);
            all.Add(new(h, Own(path), OfClient(path, _folder), Native.GetWindow(h, 4) != 0, (style & 0x40000) != 0 || SignIn.Equals(path, StringComparison.OrdinalIgnoreCase), Native.IsZoomed(h), Native.IsIconic(h), new(r.left, r.top, r.right - r.left, r.bottom - r.top)));
            return true;
        }, 0);
        return all;
    }

    public bool OtherInFront(string? except)
    {
        var h = Native.GetForegroundWindow();
        return h != 0 && !Desktop.Contains(Class(h)) && PathOf(h) is { } path && !Own(path) && !(except is not null && Under(path, Prefix(except)));
    }

    static readonly HashSet<string> Clients = new(StringComparer.OrdinalIgnoreCase) { "steam", "steamwebhelper", "EpicGamesLauncher", "GalaxyClient", "upc", "UbisoftConnect", "EADesktop", "Battle.net", "XboxPcApp", "explorer", "ApplicationFrameHost" };
    /// <summary>A program that is neither ours nor a store covers the whole screen, as a game does.</summary>
    public static bool ScreenTaken()
    {
        var h = Native.GetForegroundWindow();
        if (h == 0 || Desktop.Contains(Class(h)) || !Native.GetWindowRect(h, out var r)) return false;
        if (r.left > 0 || r.top > 0 || r.right < Native.GetSystemMetrics(0) || r.bottom < Native.GetSystemMetrics(1)) return false;
        return PathOf(h) is { } path && !Own(path) && !Clients.Contains(Path.GetFileNameWithoutExtension(path));
    }

    /// <summary>The name of the program that has this window, when it can be the game that is played: not LAUNCHR, a store or the desktop.</summary>
    public static string? GameIn(nint h)
    {
        if (h == 0 || Desktop.Contains(Class(h)) || PathOf(h) is not { } path || Own(path)) return null;
        var program = Path.GetFileNameWithoutExtension(path);
        // Store apps have a frame of Windows around them.
        if (Clients.Contains(program) && !program.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)) return null;
        var title = new StringBuilder(128); Native.GetWindowText(h, title, 128);
        return title.Length > 0 ? title.ToString() : program;
    }
    /// <summary>Asks the program to close, or ends it.</summary>
    public static void Close(nint h, bool force)
    {
        if (GameIn(h) is null) return;
        var inside = Native.FindWindowEx(h, 0, "Windows.UI.Core.CoreWindow", null);
        if (!force) { Native.PostMessage(h, Native.WM_CLOSE, 0, 0); return; }
        if (Native.GetWindowThreadProcessId(inside != 0 ? inside : h, out var pid) != 0) GameProcesses.Stop([(int)pid], true);
    }

    public bool AnyRunning(string folder)
    {
        var prefix = Prefix(folder);
        foreach (var p in Process.GetProcesses()) using (p) if (OfClient(GameProcesses.ImagePath((uint)p.Id), prefix)) return true;
        return false;
    }
    public void Start(LaunchSpec launch) => GameProcesses.Start(launch);

    public (int X, int Y) Pointer { get { Native.GetCursorPos(out var p); return (p.x, p.y); } }
    static void Mouse(int x, int y, int data, uint flags) => Native.SendInput(1, [new Native.MOUSEINPUT { x = x, y = y, data = data, flags = flags }], Marshal.SizeOf<Native.INPUT>());
    // An absolute place, because Windows accelerates relative movement on top of ours.
    public void MovePointer(int x, int y)
    {
        var (px, py) = Pointer;
        int left = Native.GetSystemMetrics(76), top = Native.GetSystemMetrics(77), width = Native.GetSystemMetrics(78), height = Native.GetSystemMetrics(79);
        if (width < 2 || height < 2) return;
        var (tx, ty) = (Math.Clamp(px + x, left, left + width - 1), Math.Clamp(py + y, top, top + height - 1));
        Mouse((int)Math.Ceiling((tx - left) * 65536.0 / width), (int)Math.Ceiling((ty - top) * 65536.0 / height), 0, 0x1 | 0x8000 | 0x4000);
    }
    public void Wheel(int amount) => Mouse(0, 0, amount, 0x800);
    public void Button(bool left, bool down) => Mouse(0, 0, 0, left ? down ? 0x2u : 0x4u : down ? 0x8u : 0x10u);

    static Native.INPUT Key(ushort vk, ushort scan, uint flags) => new() { type = 1, ki = new() { vk = vk, scan = scan, flags = flags } };
    // Typing goes to the active window, so that must not be one of ours.
    void Send(Native.INPUT[] keys)
    {
        if (_arranger is { Front: not 0 and var target } && Native.GetForegroundWindow() is var now && (now == 0 || IsOurs(now)))
        {
            Native.Activate(target);
            for (var i = 0; i < 10 && Native.GetForegroundWindow() != target; i++) Thread.Sleep(10);
        }
        Inject(keys);
    }
    static void Inject(Native.INPUT[] keys) => Native.SendInput((uint)keys.Length, keys, Marshal.SizeOf<Native.INPUT>());
    public void Type(string text) => Send([.. text.SelectMany(c => new[] { Key(0, c, 0x4), Key(0, c, 0x4 | 0x2) })]);
    /// <param name="extended">Arrow keys share codes with the number pad and need this mark.</param>
    public void Press(ushort key, bool shift = false, bool extended = false)
    {
        var e = extended ? 1u : 0u;
        Send([.. shift ? new[] { Key(0x10, 0, 0) } : [], Key(key, 0, e), Key(key, 0, e | 2), .. shift ? new[] { Key(0x10, 0, 2) } : []]);
    }
}
