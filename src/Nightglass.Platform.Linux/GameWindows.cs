using Nightglass.Contracts;
using Nightglass.Core.Device;
using Nightglass.Core.Windows;
namespace Nightglass.Platform.Linux;

/// <summary>A window of any program, as the screen holds it now.</summary>
public sealed record SeenWindow(nuint Id, int Pid, uint App, Box Bounds, bool Owned, bool Resizable, bool Maximized, bool Minimized)
{
    public nint Handle => (nint)Id;
}

/// <summary>
/// Decides which program is seen. On a handheld the screen belongs to gamescope, the window system of SteamOS: it shows one
/// program at a time and asks a "Steam" which one. LAUNCHR takes that part. Where gamescope cannot run, as in most virtual
/// machines, an ordinary window manager is there instead and is asked in the ordinary way.
/// </summary>
public sealed class GameWindows : IDisposable
{
    const uint Launcher = 769, OfSteam = 1_900_000_001, Others = 1_900_000_100, Solid = 0xFFFFFFFF;
    enum Front { Launcher, New, Store }

    readonly X11 _x;
    readonly Uinput _input;
    readonly Action<string> _log;
    readonly bool _scope;
    readonly Timer? _timer;
    readonly Lock _gate = new();
    readonly Dictionary<nuint, long> _order = [];
    readonly HashSet<nuint> _ours = [];
    readonly Dictionary<nuint, uint> _focus = [];
    readonly Dictionary<(int Pid, string Root), bool> _belongs = [];
    HashSet<nuint> _before = [];
    Front _front;
    string? _folder;
    uint _picked;
    uint[] _told = [];
    long _count;
    WindowArranger? _arranger;

    static readonly string SignIn = Path.Combine(AppContext.BaseDirectory, "Nightglass.SignIn.Linux");

    /// <param name="watchOnly">For a second program that only looks and closes, and leaves the choice of the front one alone.</param>
    /// <param name="behind">A game is running and keeps the screen.</param>
    public GameWindows(Action<string> log, bool watchOnly = false, bool behind = false)
    {
        _log = log; _input = new(log); _x = new(quiet: watchOnly);
        _scope = Environment.GetEnvironmentVariable("GAMESCOPE_WAYLAND_DISPLAY") is { Length: > 0 } || _x.Numbers(_x.Root, "GAMESCOPE_FOCUSED_WINDOW").Length > 0;
        log("Window system: " + (_scope ? "gamescope" : "an ordinary window manager"));
        if (_scope && !watchOnly) { if (behind) Turn(Front.New, before: [.. Look().Where(OfSteamClient).Select(w => w.Id)]); else Tell([Launcher]); _timer = new(_ => { try { Decide(); } catch (Exception e) { _log("Windows: " + e.Message); } }, null, 250, 250); }
    }
    public void Dispose() => _timer?.Dispose();

    // ---- LAUNCHR's own windows

    /// <summary>The launcher itself. It must be known before it is shown.</summary>
    public void UseMain(nint window) { var w = (nuint)window; lock (_gate) _ours.Add(w); if (_scope) _x.Set(w, "STEAM_GAME", Launcher); }
    /// <summary>A window over the game.</summary>
    /// <param name="keys">Null for one that only shows something. True when it takes keys and touches, false when it takes touches alone.</param>
    public void UseOverlay(nint window, bool? keys)
    {
        var w = (nuint)window;
        lock (_gate) _ours.Add(w);
        if (!_scope) { if (keys is null) _x.LetThrough(w); return; }
        _x.Set(w, "STEAM_GAME", Launcher);
        _x.Set(w, keys is null ? "GAMESCOPE_EXTERNAL_OVERLAY" : "STEAM_OVERLAY", 1);
        if (keys is null) { _x.Set(w, "_NET_WM_WINDOW_OPACITY", Solid); _x.LetThrough(w); return; }
        lock (_gate) _focus[w] = keys == true ? 1u : 2u;
        ShowOverlay(window, false);
    }
    /// <summary>gamescope keeps drawing a window over the game after it was hidden, and keeps sending it the keys, until these two say otherwise.</summary>
    public void ShowOverlay(nint window, bool shown)
    {
        var w = (nuint)window;
        uint focus; lock (_gate) if (!_focus.TryGetValue(w, out focus)) return;
        _x.Set(w, "_NET_WM_WINDOW_OPACITY", shown ? Solid : 0);
        _x.Set(w, "STEAM_INPUT_FOCUS", shown ? focus : 0);
    }
    public bool OneAtATime => _scope;

    // ---- Looking

    /// <summary>gamescope asks the X server, which knows better: a program in a sandbox, such as a Flatpak, only knows the number that it has in there.</summary>
    int PidOf(nuint w)
    {
        if (_scope) { var known = _x.Numbers(_x.Root, "GAMESCOPE_FOCUSABLE_WINDOWS"); for (var i = 0; i + 2 < known.Length; i += 3) if (known[i] == w && (int)known[i + 2] is > 0 and var pid) return pid; }
        return (int)(_x.Number(w, "_NET_WM_PID") ?? 0);
    }

    List<SeenWindow> Look()
    {
        var all = new List<SeenWindow>();
        var shown = _scope ? null : _x.Numbers(_x.Root, "_NET_CLIENT_LIST_STACKING");
        foreach (var w in _scope ? _x.Children() : [.. shown!.Select(n => (nuint)n)])
        {
            if (_x.Look(w) is not { } a || _scope && (!a.Shown || a.Unmanaged) || a.Bounds is { Width: < 100 } or { Height: < 60 }) continue;
            lock (_gate) if (_ours.Contains(w)) continue;
            var state = _x.Numbers(w, "_NET_WM_STATE");
            bool Is(string s) => state.Any(v => _x.IsAtom(v, "_NET_WM_STATE_" + s));
            if (!_scope && Is("SKIP_TASKBAR")) continue;
            var pid = PidOf(w);
            if (pid == Environment.ProcessId) continue;
            var hints = _x.Numbers(w, "WM_NORMAL_HINTS");
            var still = hints.Length > 8 && (hints[0] & 0x30) == 0x30 && hints[5] == hints[7] && hints[6] == hints[8]; // smallest and largest size are the same
            all.Add(new(w, pid, (uint)(_x.Number(w, "STEAM_GAME") ?? 0), a.Bounds, (_x.Number(w, "WM_TRANSIENT_FOR") ?? 0) is not 0 and var owner && owner != _x.Root, !still, Is("MAXIMIZED_VERT") || Is("FULLSCREEN"), Is("HIDDEN")));
        }
        all.Reverse(); // the front one first
        lock (_gate) foreach (var w in all.AsEnumerable().Reverse()) _order.TryAdd(w.Id, ++_count);
        return all;
    }

    bool Belongs(int pid, string root)
    {
        if (pid == 0) return false;
        lock (_gate) if (_belongs.TryGetValue((pid, root), out var known)) return known;
        var yes = Processes.Is(pid, root, withoutGames: true);
        lock (_gate) { if (_belongs.Count > 500) _belongs.Clear(); _belongs[(pid, root)] = yes; }
        return yes;
    }
    bool OfSteamClient(SeenWindow w) => w.App is 0 or OfSteam && Belongs(w.Pid, LinuxStoreHost.SteamRoot);

    // ---- gamescope

    /// <summary>Gives every window the number of its program, and tells gamescope whose turn it is.</summary>
    void Decide()
    {
        var all = Look();
        for (var i = 0; i < all.Count; i++)
        {
            if (all[i].App != 0) continue;
            var app = OfSteamClient(all[i]) ? OfSteam : Others + (uint)all[i].Pid % 1_000_000;
            _x.Set(all[i].Id, "STEAM_GAME", app);
            all[i] = all[i] with { App = app };
        }
        List<uint> list = [];
        lock (_gate)
        {
            foreach (var gone in _order.Keys.Except(all.Select(w => w.Id)).ToList()) { _order.Remove(gone); _before.Remove(gone); }
            if (_front != Front.Launcher)
            {
                if (_picked != 0) list.Add(_picked);
                // The newest first. Steam's own small windows only show while the game has none.
                list.AddRange(all.Where(Wanted).OrderBy(w => w.App == OfSteam && _front == Front.New).ThenByDescending(w => _order.GetValueOrDefault(w.Id)).Select(w => w.App));
            }
        }
        Tell([.. list.Append(Launcher).Distinct()]);
    }
    bool Wanted(SeenWindow w) => _front switch
    {
        Front.Store => _folder is not null && Belongs(w.Pid, _folder) || !_before.Contains(w.Id),
        Front.New => !_before.Contains(w.Id),
        _ => false
    };
    void Tell(uint[] apps)
    {
        lock (_gate) { if (_told.SequenceEqual(apps)) return; _told = apps; }
        _x.Set(_x.Root, "GAMESCOPECTRL_BASELAYER_APPID", apps);
        _log("In front: " + string.Join(", ", apps.Select(a => a switch { Launcher => "LAUNCHR", OfSteam => "Steam", _ => a.ToString() })));
    }

    void Turn(Front front, string? folder = null, HashSet<nuint>? before = null)
    {
        lock (_gate) { (_front, _folder, _picked) = (front, folder, 0); if (before is not null) _before = before; }
        if (_scope) Decide();
    }

    // ---- What the launcher asks for

    /// <summary>What opens from now on comes to the front.</summary>
    public void FollowNew() { if (_front != Front.Store) Turn(Front.New, before: [.. Look().Select(w => w.Id)]); }

    /// <summary>Back to the game: everything that is not LAUNCHR or Steam's own window.</summary>
    public void ShowGame()
    {
        var all = Look();
        if (_scope) { var steam = all.Where(OfSteamClient).Select(w => w.Id).ToHashSet(); if (all.Count > steam.Count) Turn(Front.New, before: steam); }
        else if (all.FirstOrDefault(w => !OfSteamClient(w)) is { } w) Activate(w.Handle);
    }

    public void Activate(nint window)
    {
        var w = (nuint)window;
        bool ours; lock (_gate) ours = _ours.Contains(w);
        if (!_scope)
        {
            _x.Send(w, "_NET_ACTIVE_WINDOW", true, 2, 0, 0); // as a task bar would ask
            _x.Raise(w);
            return;
        }
        if (ours) { if (_x.Number(w, "STEAM_OVERLAY") is null) Turn(Front.Launcher); return; } // overlays come forward by being shown
        // Whoever was followed stays followed, because a game may open its next window meanwhile.
        if (_front == Front.Launcher && _x.Number(w, "STEAM_GAME") is { } app and not 0) { lock (_gate) (_front, _picked) = (Front.New, (uint)app); Decide(); }
    }

    public nint Foreground => (nint)((_scope ? _x.Number(_x.Root, "GAMESCOPE_FOCUSED_WINDOW") : _x.Number(_x.Root, "_NET_ACTIVE_WINDOW")) ?? 0);
    public int ForegroundProcess
    {
        get
        {
            var w = (nuint)Foreground;
            if (w == 0) return 0;
            lock (_gate) if (_ours.Contains(w)) return Environment.ProcessId;
            return ProcessOf(w);
        }
    }
    int ProcessOf(nuint w)
    {
        if (PidOf(w) is > 0 and var pid) return pid;
        var known = _x.Numbers(_x.Root, "GAMESCOPE_FOCUSABLE_WINDOWS");
        for (var i = 0; i + 2 < known.Length; i += 3) if (known[i] == w) return (int)known[i + 2];
        return 0;
    }
    public void Raise(nint window) { if (!_scope) _x.Raise((nuint)window); }
    /// <summary>Asks the windows of these programs to close, as their own close button does.</summary>
    public int CloseWindows(IReadOnlySet<int> pids) { var n = 0; foreach (var w in Look().Where(w => pids.Contains(w.Pid))) { _x.Close(w.Id); n++; } return n; }

    // ---- Stores

    public void Begin(string? folder)
    {
        _input.Prepare();
        var all = Look();
        if (!_scope) { _folder = folder; _arranger = new(all.Select(w => w.Handle)); return; }
        if (folder is null && _front == Front.New) return; // a game that is already followed may have opened its window since
        Turn(folder is null ? Front.New : Front.Store, folder, [.. all.Select(w => w.Id)]);
    }
    public int Arrange(Box? area, bool mayRaise)
    {
        var all = Look();
        if (_scope) { lock (_gate) return all.Count(Wanted); }
        if (_arranger is null) return 0;
        var front = (nuint)Foreground;
        bool ours; lock (_gate) ours = front == 0 || _ours.Contains(front);
        var facts = all.Select(w => new WindowFact(w.Handle, false, _folder is not null && Belongs(w.Pid, _folder), w.Owned, w.Resizable, w.Maximized, w.Minimized, w.Bounds)).ToList();
        foreach (var s in _arranger.Arrange(facts, area, mayRaise && ours))
        {
            var id = (nuint)s.Id;
            if (s.Restore) _x.Send(id, "_NET_WM_STATE", true, 0, _x.AtomNumber("_NET_WM_STATE_MAXIMIZED_VERT"), _x.AtomNumber("_NET_WM_STATE_MAXIMIZED_HORZ"), 2);
            if (s.Place is { } b) _x.Move(id, b);
            if (s.Raise && mayRaise) { _log($"Bringing {s.Id:X} forward"); Activate(s.Id); }
        }
        return _arranger.Showing;
    }
    public void End(bool minimise)
    {
        // The sign-in page is not needed again. A store's window stays, behind the launcher.
        foreach (var w in Look()) if (Belongs(w.Pid, SignIn)) _x.Close(w.Id); else if (minimise && !_scope && _folder is not null && Belongs(w.Pid, _folder)) _x.Minimise(w.Id);
        _arranger = null;
        if (_scope && (minimise || _front == Front.Store)) Turn(Front.Launcher); else _folder = null;
    }
    public bool OtherInFront(string? except)
    {
        var pid = ForegroundProcess;
        return pid > 0 && pid != Environment.ProcessId && !(except is not null && Processes.Is(pid, except, withoutGames: false));
    }

    /// <summary>A program that is neither ours nor Steam itself covers the screen, as a game does.</summary>
    public bool ScreenTaken
    {
        get
        {
            var pid = ForegroundProcess;
            if (pid <= 0 || pid == Environment.ProcessId || Belongs(pid, LinuxStoreHost.SteamRoot) || Belongs(pid, SignIn)) return false;
            return _scope || _x.Look((nuint)Foreground) is { } w && _x.Look(_x.Root) is { } all && w.Bounds.Width >= all.Bounds.Width && w.Bounds.Height >= all.Bounds.Height;
        }
    }

    /// <summary>The name of the program that has this window, when it can be the game that is played.</summary>
    public string? GameIn(nint window)
    {
        var w = (nuint)window;
        if (w == 0) return null;
        lock (_gate) if (_ours.Contains(w)) return null;
        var pid = ProcessOf(w);
        if (pid <= 0 || pid == Environment.ProcessId || Belongs(pid, LinuxStoreHost.SteamRoot) || Belongs(pid, SignIn)) return null;
        return _x.Text(w, "_NET_WM_NAME") is { Length: > 0 } title ? title : _x.Text(w, "WM_NAME") is { Length: > 0 } old ? old : Tool.Read($"/proc/{pid}/comm");
    }
    /// <summary>Asks the program to close, or ends it.</summary>
    public void Close(nint window, bool force)
    {
        if (GameIn(window) is not { } name) return;
        _log($"Closing {name}{(force ? " by force" : "")}");
        if (force) Processes.Signal(Processes.WithChildren([ProcessOf((nuint)window)]), force: true); else _x.Close((nuint)window);
    }

    // ---- The screen

    static readonly (GraphicsSetting Setting, string Property)[] Screen = [(GraphicsSetting.FrameLimit, "GAMESCOPE_FPS_LIMIT"), (GraphicsSetting.Vrr, "GAMESCOPE_VRR_ENABLED"), (GraphicsSetting.Tearing, "GAMESCOPE_ALLOW_TEARING"), (GraphicsSetting.Hdr, "GAMESCOPE_DISPLAY_HDR_ENABLED")];
    /// <summary>gamescope's own settings. Null where another window system runs.</summary>
    public GraphicsState? Graphics(GraphicsSetting? change, int value)
    {
        if (!_scope) return null;
        if (change is { } c) _x.Set(_x.Root, Screen.First(s => s.Setting == c).Property, c switch { GraphicsSetting.FrameLimit => (uint)Math.Clamp(value, 0, 500), GraphicsSetting.Tearing => value == (int)Tearing.Never ? 0u : 1u, _ => value == 0 ? 0u : 1u });
        int Now(GraphicsSetting of) => (int)(_x.Number(_x.Root, Screen.First(s => s.Setting == of).Property) ?? 0);
        bool? Where(string can, GraphicsSetting of) => _x.Number(_x.Root, can) is > 0 ? Now(of) != 0 : null;
        return new()
        {
            Driver = true, FrameLimit = Now(GraphicsSetting.FrameLimit), LeastLimit = 15, MostLimit = (int)(_x.Number(_x.Root, "GAMESCOPE_DISPLAY_REFRESH_RATE_FEEDBACK") is >= 40 and <= 500 and var hz ? hz : 60),
            Vrr = Where("GAMESCOPE_VRR_CAPABLE", GraphicsSetting.Vrr), Hdr = Where("GAMESCOPE_DISPLAY_SUPPORTS_HDR", GraphicsSetting.Hdr), Tearing = Now(GraphicsSetting.Tearing) != 0 ? Tearing.Allowed : Tearing.Never
        };
    }

    public (int X, int Y) Pointer => _x.Pointer;
    public void MovePointer(int x, int y) => _input.Move(x, y);
    public void Wheel(int amount) => _input.Wheel(amount);
    public void Button(bool left, bool down) => _input.Button(left, down);
    void Aim() { if (!_scope && _arranger is { Front: not 0 and var target } && Foreground != target) { Activate(target); Thread.Sleep(80); } }
    public void Type(string text) { Aim(); _input.Type(text); }
    public void Press(int key, bool shift = false) { Aim(); _input.Press(key, shift); }
}
