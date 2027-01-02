using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Windows;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>
/// A store's own window inside the launcher's frame, to sign in, buy or install. The page is typed into and drawn by the
/// store itself, so LAUNCHR never sees a password. A controller moves the pointer, and a keyboard is one button away.
/// </summary>
public sealed class StoreScreen : Screen
{
    /// <summary>Between its sign-in and its main window a store can show nothing for a while.</summary>
    public static TimeSpan Grace = TimeSpan.FromSeconds(12);
    readonly LauncherState _state;
    readonly IStoreProvider _store;
    readonly LaunchSpec _launch;
    readonly StoreVisit? _visit;
    readonly Border _space;
    readonly TextBlock _text = Ui.Text("", "heading"), _more = Ui.Paragraph("", 620);
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly Stopwatch _open = Stopwatch.StartNew();
    TimeSpan? _lastSeen;
    bool _begun;

    public bool Ending { get; private set; }
    /// <summary>Height in pixels that the on-screen keyboard takes away at the bottom of the screen.</summary>
    public int KeyboardTop { get; set; } = int.MaxValue;

    public override IReadOnlyList<(string, string)> Hints => [("LS", T("Move")), ("A", T("Click")), ("X", T("Right click")), ("RS", T("Scroll")), ("Y", T("Keyboard")), ("B", T("Back to {0}", Core.Infrastructure.Product.Name))];

    public StoreScreen(LauncherState state, IStoreProvider store, LaunchSpec launch, StoreVisit? visit = null)
    {
        (_state, _store, _launch, _visit) = (state, store, launch, visit);
        var name = Ui.Text(store.DisplayName, "group"); name.VerticalAlignment = VerticalAlignment.Center; name.Margin = default;
        var back = Ui.Button(Ui.IconText("arrow-left", T("Back to {0}", Core.Infrastructure.Product.Name)), Finish, "solid", "chosen");
        var keys = Ui.Button(T("Keyboard"), () => (TopLevel.GetTopLevel(this) as MainWindow)?.ToggleKeyboard(), "solid"); // for touch and for a mouse
        foreach (var b in new[] { keys, back }) { b.MinHeight = 46; b.Padding = new(18, 6); }
        var top = Ui.Split(Ui.Line(14, StoresPanel.Plate(store, 40), name), Ui.Line(10, keys, back)); top.Margin = new(24, 10, 24, 10);
        _text.TextAlignment = _more.TextAlignment = TextAlignment.Center; _text.TextWrapping = TextWrapping.Wrap;
        var words = Ui.Stack(12, _text, _more); words.VerticalAlignment = VerticalAlignment.Center;
        foreach (var c in words.Children) c.HorizontalAlignment = HorizontalAlignment.Center;
        _space = new Border { Background = Ui.Brush("Glass"), CornerRadius = Sky.Round(10), Margin = new(12, 0), Child = words };
        var dock = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        dock.Children.AddRange([top, _space]);
        Content = dock;
        Say(T("Opening {0}", store.DisplayName), visit is not null || store is Guest { Id: not "discord" } ? "" : T("The first start downloads an update and can take a few minutes."));
        _timer.Tick += (_, _) => Look();
        AttachedToVisualTree += (_, _) => Begin();
        DetachedFromVisualTree += (_, _) => _timer.Stop();
    }
    void Say(string text, string more) => (_text.Text, _more.Text) = (text, more);
    public override void OnShown() => _state.ShowBehind(null, View.Sky);

    void Begin()
    {
        if (_begun) return;
        _begun = true;
        _state.S.StoreWindows.Begin(_launch.ProcessRoot);
        _state.S.Windows.AllowNextForeground();
        _state.Send(new OpenStoreRequest(_store.DisplayName, _launch));
        _timer.Start();
    }

    Box? Area()
    {
        if (TopLevel.GetTopLevel(this) is not { } window || _space.TranslatePoint(default, window) is not { } a || _space.TranslatePoint(new(_space.Bounds.Width, _space.Bounds.Height), window) is not { } b) return null;
        var (from, to) = (window.PointToScreen(a), window.PointToScreen(b));
        return new(from.X, from.Y, to.X - from.X, Math.Max(200, Math.Min(to.Y, KeyboardTop) - from.Y));
    }

    void Look()
    {
        if (Ending || Area() is not { } area) return;
        var showing = _state.S.StoreWindows.Arrange(area, mayRaise: _state.MayRaise);
        if (showing > 0) { _lastSeen = _open.Elapsed; Say("", ""); return; }
        if (_visit?.Done() == true) { Finish(); return; }
        if (_lastSeen is { } seen)
        {
            if (_open.Elapsed - seen > (_launch.Target == LauncherState.SignInProgram ? TimeSpan.FromSeconds(2) : Grace)) { Finish(); return; }
            if (_open.Elapsed - seen > TimeSpan.FromSeconds(1)) Say(T("Waiting for {0}", _store.DisplayName), T("Press B when you are finished."));
        }
        else if (_open.Elapsed > TimeSpan.FromSeconds(60)) Say(T("{0} has not shown a window yet", _store.DisplayName), T("It may still be updating. You can wait, or go back and try again later."));
    }

    /// <summary>The store could not be started. The reason was already shown.</summary>
    public void Fail() { if (!Ending && _lastSeen is null) { End(minimise: false); Close(); } }

    void End(bool minimise) { Ending = true; _timer.Stop(); _state.S.StoreWindows.End(minimise); _state.Send(new StoreDoneRequest()); }
    void Close() { if (Host.Top == this) Host.Pop(); }

    public async void Finish()
    {
        if (Ending) return;
        var gaming = _state.Mode == OperatingMode.Gaming;
        End(minimise: gaming);
        if (!gaming) { Close(); return; } // on the desktop the windows stay as they are
        _state.BringForward();
        if (_store is Guest) { Close(); return; } // no games to look for
        Say(T("Reading your {0} library", _store.DisplayName), "");
        try { await _state.ReadLibraryAsync(_store, _launch.ProcessRoot == LauncherState.SignInProgram ? null : _launch.ProcessRoot); }
        catch (Exception e) { _state.S.Log($"Reading {_store.DisplayName}: {e}"); }
        Close();
        if (_visit is not null) { var reached = _visit.Done(); _visit.Then(reached); if (!reached || _state.S.Downloads.Items.Count > 0) return; }
        var games = _state.S.Library.Games.Count(g => g.Sources.Any(s => s.StoreId == _store.Id));
        if (games > 0) _state.Tell(T("{0}: {1} games in your library", _store.DisplayName, games));
        else if (_store.ListsOwnedGames) _state.Tell(T("No {0} games found yet. Sign in there, then try again.", _store.DisplayName));
    }

    public override bool OnNav(Nav nav) { if (nav != Nav.Back) return false; Finish(); return true; }
}

/// <summary>
/// Types into another program's window. It never becomes the active window, because the text would then go to it, so it
/// keeps track of the chosen key itself instead of using keyboard focus.
/// </summary>
public sealed class StoreKeyboard : Window
{
    static readonly string[] Letters = ["1234567890", "qwertyuiop", "asdfghjkl'", "zxcvbnm,.-"], Symbols = ["1234567890", "!@#$%^&*()", "_+=/\\|:;\"?", "<>[]{}~`€£"];
    readonly LauncherState _state;
    readonly StackPanel _rows = new();
    readonly List<List<(Button Key, Action Do)>> _keys = [];
    bool _upper, _symbols;
    int _row = 1, _column;

    public StoreKeyboard(LauncherState state)
    {
        _state = state;
        Title = "LAUNCHR keyboard";
        SystemDecorations = SystemDecorations.None; ShowInTaskbar = false; Topmost = true; CanResize = false; ShowActivated = false; Focusable = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Opened += (_, _) => { if (TryGetPlatformHandle()?.Handle is { } h) state.S.StoreWindows.NeverActivate(h); };
        if (Machine.Linux) { TransparencyLevelHint = [WindowTransparencyLevel.Transparent]; Background = Brushes.Transparent; }
        StayInactive(this, () => true); // the window style alone is not enough for clicks
    }

    /// <summary>Lets a window take clicks without becoming the active one, so the store keeps its text cursor.</summary>
    public static void StayInactive(Window window, Func<bool> when)
    {
        if (OperatingSystem.IsWindows()) Win32Properties.AddWndProcHookCallback(window, (nint _, uint message, nint _, nint _, ref bool handled) => { if (message != 0x21 || !when()) return 0; handled = true; return 3; }); // WM_MOUSEACTIVATE, MA_NOACTIVATE
    }

    /// <param name="over">The launcher's window, whose lower edge the keys sit on.</param>
    public void Open(Window over)
    {
        Build();
        var area = new PixelRect(over.PointToScreen(default), PixelSize.FromSize(over.ClientSize, over.RenderScaling));
        var scale = Math.Clamp(Math.Min(area.Width / 1280.0, area.Height / 800.0), .6, 5);
        var height = (int)(316 * scale);
        Content = new Border { Background = Ui.Brush("Panel"), Child = new LayoutTransformControl { LayoutTransform = new ScaleTransform(scale / over.RenderScaling, scale / over.RenderScaling), Child = _rows.Parent is null ? _rows : null, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        Position = new(area.X, area.Bottom - height);
        (Width, Height) = (area.Width / over.RenderScaling, height / over.RenderScaling);
        if (Machine.Linux)
        {
            // The whole screen again, see the quick menu. A touch above the keys puts them away.
            var keys = (Border)Content; keys.Height = Height; keys.VerticalAlignment = VerticalAlignment.Bottom;
            var above = new Border { Background = Brushes.Transparent }; above.PointerPressed += (_, _) => Shut();
            Content = new Panel { Children = { above, keys } };
            Position = area.Position; Height = area.Height / over.RenderScaling;
            KeysTop = area.Bottom - height;
        }
        Show();
    }
    public void Shut() { Hide(); if (_rows.Parent is LayoutTransformControl t) t.Child = null; }
    /// <summary>Where the keys begin when the window is larger than they are.</summary>
    public int? KeysTop { get; private set; }

    void Build()
    {
        _rows.Children.Clear(); _keys.Clear();
        var into = _state.S.StoreWindows;
        void Row(params (string Label, double Width, Action Do)[] keys)
        {
            var line = Ui.Line(0); line.HorizontalAlignment = HorizontalAlignment.Center;
            var list = new List<(Button, Action)>();
            foreach (var (label, width, act) in keys)
            {
                var b = Ui.Button(label, act, "key"); b.Width = width; b.Focusable = false; b.MinHeight = 50; b.Height = 50;
                line.Children.Add(b); list.Add((b, act));
            }
            _rows.Children.Add(line); _keys.Add(list);
        }
        foreach (var row in _symbols ? Symbols : Letters)
            Row([.. row.Select(c => { var s = (_upper ? char.ToUpperInvariant(c) : c).ToString(); return (s, 70.0, (Action)(() => { into.Type(s); if (_upper) { _upper = false; Build(); } })); })]);
        Row((T("Shift"), 92, () => { _upper = !_upper; Build(); }), (_symbols ? "abc" : "#+=", 74, () => { _symbols = !_symbols; Build(); }), ("@", 64, () => into.Type("@")), (T("Space"), 150, () => into.Type(" ")),
            (T("Delete"), 108, () => into.Press(PadKey.Delete)), (T("Next field"), 150, () => into.Press(PadKey.Tab)), ("Enter", 92, () => into.Press(PadKey.Enter)), (T("Close"), 112, Shut));
        Mark();
    }
    void Mark()
    {
        _row = Math.Clamp(_row, 0, _keys.Count - 1); _column = Math.Clamp(_column, 0, _keys[_row].Count - 1);
        for (var r = 0; r < _keys.Count; r++) for (var c = 0; c < _keys[r].Count; c++) _keys[r][c].Key.Classes.Set("at", r == _row && c == _column);
    }
    public string? Chosen => _keys.Count == 0 ? null : _keys[_row][_column].Key.Content as string;

    public void Navigate(Nav nav)
    {
        var into = _state.S.StoreWindows;
        switch (nav)
        {
            case Nav.Left: _column = (_column + _keys[_row].Count - 1) % _keys[_row].Count; Mark(); break;
            case Nav.Right: _column = (_column + 1) % _keys[_row].Count; Mark(); break;
            case Nav.Up or Nav.Down:
                var middle = Middle(_keys[_row][_column].Key);
                _row = (_row + (nav == Nav.Down ? 1 : _keys.Count - 1)) % _keys.Count;
                _column = Enumerable.Range(0, _keys[_row].Count).MinBy(i => Math.Abs(Middle(_keys[_row][i].Key) - middle));
                Mark();
                break;
            case Nav.Accept: _keys[_row][_column].Do(); break;
            case Nav.Details: into.Press(PadKey.Delete); break;
            case Nav.Favorite: into.Type(" "); break;
            case Nav.NextTab: into.Press(PadKey.Tab); break;
            case Nav.PreviousTab: into.Press(PadKey.BackTab); break;
            case Nav.Menu: into.Press(PadKey.Enter); break;
            case Nav.Back: Shut(); break;
        }
    }
    double Middle(Button b) => b.TranslatePoint(new(b.Bounds.Width / 2, 0), _rows)?.X ?? 0;
}

/// <summary>A ring around the pointer. Windows draws no pointer of its own when no mouse is connected.</summary>
public sealed class PointerWindow : Window
{
    const int Size = 48;
    public PointerWindow(LauncherState state)
    {
        Title = "LAUNCHR pointer";
        SystemDecorations = SystemDecorations.None; ShowInTaskbar = false; Topmost = true; CanResize = false; ShowActivated = false; Focusable = false;
        WindowStartupLocation = WindowStartupLocation.Manual; MinWidth = MinHeight = 0;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent]; Background = Brushes.Transparent;
        Border Circle(double size, IBrush? fill, IBrush? line) => new() { Width = size, Height = size, CornerRadius = new(size / 2), Background = fill, BorderBrush = line, BorderThickness = new(line is null ? 0 : 3), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Content = new Panel { Children = { Circle(40, null, new SolidColorBrush(Color.Parse("#B3000010"))), Circle(36, null, Ui.Brush("Signal")), Circle(9, Ui.Brush("Signal"), null) } };
        Opened += (_, _) => { if (TryGetPlatformHandle()?.Handle is { } h) state.S.Windows.MakeClickThrough(h); };
    }
    public void Follow((int X, int Y) at)
    {
        var scale = Screens.ScreenFromPoint(new(at.X, at.Y))?.Scaling ?? 1;
        (Width, Height) = (Size, Size);
        Position = new(at.X - (int)(Size * scale / 2), at.Y - (int)(Size * scale / 2));
        if (!IsVisible) Show();
    }
}
