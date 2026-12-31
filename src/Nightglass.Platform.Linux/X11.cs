using System.Runtime.InteropServices;
using Nightglass.Core.Windows;
namespace Nightglass.Platform.Linux;

/// <summary>A connection of our own to the X server, for looking at and arranging the windows of all programs.</summary>
public sealed unsafe class X11
{
    const string Lib = "libX11.so.6";
    [DllImport(Lib)] static extern nint XOpenDisplay(string? name);
    [DllImport(Lib)] static extern nuint XDefaultRootWindow(nint d);
    [DllImport(Lib)] static extern nuint XInternAtom(nint d, string name, bool onlyIfExists);
    [DllImport(Lib)] static extern int XGetWindowProperty(nint d, nuint w, nuint property, nint offset, nint length, bool delete, nuint type, out nuint actual, out int format, out nuint count, out nuint after, out nint data);
    [DllImport(Lib)] static extern int XChangeProperty(nint d, nuint w, nuint property, nuint type, int format, int mode, void* data, int count);
    [DllImport(Lib)] static extern int XDeleteProperty(nint d, nuint w, nuint property);
    [DllImport(Lib)] static extern int XFree(nint p);
    [DllImport(Lib)] static extern int XFlush(nint d);
    [DllImport(Lib)] static extern int XSync(nint d, bool discard);
    [DllImport(Lib)] static extern int XQueryTree(nint d, nuint w, out nuint root, out nuint parent, out nint children, out uint count);
    [DllImport(Lib)] static extern int XGetWindowAttributes(nint d, nuint w, out Attributes a);
    [DllImport(Lib)] static extern int XSendEvent(nint d, nuint w, bool propagate, nint mask, void* e);
    [DllImport(Lib)] static extern int XMoveResizeWindow(nint d, nuint w, int x, int y, uint width, uint height);
    [DllImport(Lib)] static extern int XRaiseWindow(nint d, nuint w);
    [DllImport(Lib)] static extern int XIconifyWindow(nint d, nuint w, int screen);
    [DllImport(Lib)] static extern int XTranslateCoordinates(nint d, nuint from, nuint to, int x, int y, out int rx, out int ry, out nuint child);
    [DllImport(Lib)] static extern bool XQueryPointer(nint d, nuint w, out nuint root, out nuint child, out int rx, out int ry, out int wx, out int wy, out uint mask);
    [DllImport(Lib)] static extern nint XSetErrorHandler(nint handler);
    [DllImport("libXfixes.so.3")] static extern nuint XFixesCreateRegion(nint d, void* rectangles, int count);
    [DllImport("libXfixes.so.3")] static extern void XFixesDestroyRegion(nint d, nuint region);
    [DllImport("libXfixes.so.3")] static extern void XFixesSetWindowShapeRegion(nint d, nuint w, int kind, int x, int y, nuint region);
    [StructLayout(LayoutKind.Sequential)] struct Attributes { public int X, Y, Width, Height, Border, Depth; public nint Visual; public nuint Root; public int Class, Bits, Gravity, Backing; public nuint Planes, Pixel; public int Save; public nuint Colors; public int Installed, State; public nint All, Yours, Not; public int Override; public nint Screen; }
    [StructLayout(LayoutKind.Explicit, Size = 192)] struct Message { [FieldOffset(0)] public int Type; [FieldOffset(32)] public nuint Window; [FieldOffset(40)] public nuint Kind; [FieldOffset(48)] public int Format; [FieldOffset(56)] public fixed long Data[5]; }

    [UnmanagedCallersOnly] static int Ignore(nint display, nint error) => 0; // a window may be gone before we ask about it

    readonly nint _d;
    readonly Lock _gate = new();
    readonly Dictionary<string, nuint> _atoms = [];
    public nuint Root { get; }

    /// <param name="quiet">False where another library in this program already looks after errors.</param>
    public X11(bool quiet)
    {
        if (quiet) XSetErrorHandler((nint)(delegate* unmanaged<nint, nint, int>)&Ignore);
        _d = XOpenDisplay(null);
        if (_d == 0) throw new IOException("There is no X display");
        Root = XDefaultRootWindow(_d);
    }

    nuint Atom(string name) { lock (_gate) return _atoms.TryGetValue(name, out var a) ? a : _atoms[name] = XInternAtom(_d, name, false); }
    public bool IsAtom(ulong value, string name) => value == Atom(name);

    public ulong[] Numbers(nuint w, string property)
    {
        var atom = Atom(property);
        lock (_gate)
        {
            if (XGetWindowProperty(_d, w, atom, 0, 4096, false, 0, out _, out var format, out var count, out _, out var data) != 0 || data == 0) return [];
            var all = format == 32 ? new ulong[count] : [];
            for (var i = 0; i < all.Length; i++) all[i] = (uint)((nuint*)data)[i];
            XFree(data);
            return all;
        }
    }
    public ulong? Number(nuint w, string property) => Numbers(w, property) is [var n, ..] ? n : null;
    public string? Text(nuint w, string property)
    {
        var atom = Atom(property);
        lock (_gate)
        {
            if (XGetWindowProperty(_d, w, atom, 0, 1024, false, 0, out _, out var format, out var count, out _, out var data) != 0 || data == 0) return null;
            var text = format == 8 ? System.Text.Encoding.UTF8.GetString((byte*)data, (int)count) : null;
            XFree(data);
            return text;
        }
    }
    public void Set(nuint w, string property, params ReadOnlySpan<uint> values)
    {
        var atom = Atom(property);
        Span<nuint> wide = stackalloc nuint[values.Length];
        for (var i = 0; i < values.Length; i++) wide[i] = values[i];
        lock (_gate) { fixed (nuint* p = wide) XChangeProperty(_d, w, atom, 6 /* CARDINAL */, 32, 0, p, values.Length); XFlush(_d); }
    }
    public void Remove(nuint w, string property) { var atom = Atom(property); lock (_gate) { XDeleteProperty(_d, w, atom); XFlush(_d); } }

    /// <summary>Windows directly on the root, the front one last. A window manager puts its frames there.</summary>
    public nuint[] Children()
    {
        lock (_gate)
        {
            if (XQueryTree(_d, Root, out _, out _, out var list, out var count) == 0) return [];
            var all = new nuint[count];
            for (var i = 0; i < count; i++) all[i] = ((nuint*)list)[i];
            if (list != 0) XFree(list);
            return all;
        }
    }
    /// <summary>Place on the screen, and whether it is shown. Null for one that is gone or cannot draw.</summary>
    public (Box Bounds, bool Shown, bool Unmanaged)? Look(nuint w)
    {
        lock (_gate)
        {
            if (XGetWindowAttributes(_d, w, out var a) == 0 || a.Class != 1) return null;
            XTranslateCoordinates(_d, w, Root, 0, 0, out var x, out var y, out _);
            return (new(x, y, a.Width, a.Height), a.State == 2, a.Override != 0);
        }
    }
    /// <param name="toRoot">Requests to the window manager go to the root window, and others to the window itself.</param>
    public void Send(nuint w, string kind, bool toRoot, params ReadOnlySpan<long> data)
    {
        var e = new Message { Type = 33, Window = w, Kind = Atom(kind), Format = 32 };
        for (var i = 0; i < data.Length; i++) e.Data[i] = data[i];
        lock (_gate) { XSendEvent(_d, toRoot ? Root : w, false, toRoot ? 0x180000 : 0, &e); XFlush(_d); }
    }
    public void Close(nuint w) => Send(w, "WM_PROTOCOLS", false, (long)Atom("WM_DELETE_WINDOW"), 0);
    public void Move(nuint w, Box b) { lock (_gate) { XMoveResizeWindow(_d, w, b.X, b.Y, (uint)b.Width, (uint)b.Height); XFlush(_d); } }
    public void Raise(nuint w) { lock (_gate) { XRaiseWindow(_d, w); XFlush(_d); } }
    public void Minimise(nuint w) { lock (_gate) { XIconifyWindow(_d, w, 0); XFlush(_d); } }
    public (int X, int Y) Pointer { get { lock (_gate) { XQueryPointer(_d, Root, out _, out _, out var x, out var y, out _, out _, out _); return (x, y); } } }
    /// <summary>Clicks and touches go to what is behind the window.</summary>
    public void LetThrough(nuint w)
    {
        lock (_gate) { var r = XFixesCreateRegion(_d, null, 0); XFixesSetWindowShapeRegion(_d, w, 2 /* input */, 0, 0, r); XFixesDestroyRegion(_d, r); XFlush(_d); }
    }
    public long AtomNumber(string name) => (long)Atom(name);
}
