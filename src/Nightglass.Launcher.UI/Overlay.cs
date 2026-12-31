using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Device;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Performance;
using Nightglass.Launcher.UI.Controls;
using Nightglass.Launcher.UI.Screens;
namespace Nightglass.Launcher.UI;

/// <summary>The choices for the performance overlay.</summary>
public static class Overlay
{
    public const int OwnFile = 5;
    /// <summary>Replaced by tests.</summary>
    public static string File { get; set; } = HudConfig.UserFile;
    public static bool UsesFile(AppSettings s) => s.OverlayLevel == OwnFile && System.IO.File.Exists(File);
    /// <summary>Sets of items to start from.</summary>
    public static readonly int[] Presets = [1, 2, 3, 4];
    public static string NameOf(int level) => level switch { 1 => T("Frame rate only"), 2 => T("Basic"), 3 => T("Detailed"), 4 => T("Everything"), _ => T("My MangoHud.conf") };

    static HudConfig Preset(AppSettings s) => HudConfig.Preset(Math.Clamp(s.OverlayLevel, 1, 4));
    public static IReadOnlyList<HudItem> Items(AppSettings s) => s.OverlayItems ?? [.. Preset(s).Items];
    public static bool Horizontal(AppSettings s) => s.OverlayHorizontal ?? Preset(s).Horizontal;
    public static int? PresetOf(AppSettings s) => Presets.Cast<int?>().FirstOrDefault(l => HudConfig.Preset(l!.Value).Items.ToHashSet().SetEquals(Items(s)));
    /// <summary>For the row that leads to the overlay's own page.</summary>
    public static string Summary(AppSettings s) => !s.ShowPerformanceOverlay ? T("Off") : UsesFile(s) ? NameOf(OwnFile) : PresetOf(s) is { } l ? NameOf(l) : T("{0} items", Items(s).Count);
    public static string NameOf(HudItem i) => i switch
    {
        HudItem.Time => T("Time"), HudItem.Gpu => T("Graphics load"), HudItem.GpuTemperature => T("Graphics temperature"), HudItem.GpuWatts => T("Graphics power"), HudItem.GpuFan => T("Graphics fan"),
        HudItem.Cpu => T("Processor load"), HudItem.CpuTemperature => T("Processor temperature"), HudItem.CpuWatts => T("Processor power"), HudItem.CpuClock => T("Processor clock"),
        HudItem.Vram => T("Graphics memory"), HudItem.Ram => T("Memory"), HudItem.Battery => T("Battery"), HudItem.BatteryDetails => T("Battery power and time"),
        HudItem.Fps => T("Frame rate"), HudItem.FrameTime => T("Frame time"), HudItem.Average => T("Average frame rate"), HudItem.Lows => T("Lowest frame rates"), _ => T("Frame time graph")
    };

    public static readonly HudPlace[] Places = Enum.GetValues<HudPlace>();
    public static string NameOf(HudPlace p) => p switch
    {
        HudPlace.TopLeft => T("Top left"), HudPlace.TopCenter => T("Top middle"), HudPlace.TopRight => T("Top right"), HudPlace.MiddleLeft => T("Left"), HudPlace.MiddleRight => T("Right"),
        HudPlace.BottomLeft => T("Bottom left"), HudPlace.BottomCenter => T("Bottom middle"), _ => T("Bottom right")
    };

    public static HudConfig Read(AppSettings s)
    {
        if (UsesFile(s))
            try { if (new FileInfo(File).Length < 1 << 18) return HudConfig.Parse(System.IO.File.ReadAllText(File)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the chosen items instead
        return HudConfig.Of(Items(s)) with { Horizontal = Horizontal(s), Place = s.OverlayPlace, Scale = Math.Clamp(s.OverlayScale, 0.4, 3), Opacity = Math.Clamp(s.OverlayOpacity, 0, 1) };
    }
}

/// <summary>Draws the overlay's lines in the manner of MangoHud: coloured names, white numbers, small units.</summary>
public sealed class HudView : Border
{
    static readonly FontFeatureCollection EvenDigits = [FontFeature.Parse("tnum")];
    static IBrush Paint(string hex) => new SolidColorBrush(Color.Parse("#" + hex));

    /// <param name="size">Height of the letters.</param>
    /// <param name="width">What a horizontal overlay may use. It continues on a second line when that is too little.</param>
    public void Show(HudConfig c, IReadOnlyList<HudRow> rows, double[] frames, double size, double width = double.PositiveInfinity)
    {
        IsVisible = !c.Hidden && rows.Count > 0;
        if (!IsVisible) { Child = null; return; }
        size *= c.Scale;
        var back = Color.Parse("#" + c.BackColour);
        Background = new SolidColorBrush(Color.FromArgb((byte)(255 * c.Opacity), back.R, back.G, back.B));
        CornerRadius = new(c.Corners * size / 24);
        Padding = new(size * .45, size * .28);
        var white = Paint(c.TextColour);
        TextBlock Text(string t, IBrush colour, double scale, bool strong = false) => new()
        {
            Text = t, Foreground = colour, FontSize = size * scale, FontWeight = strong ? FontWeight.Bold : FontWeight.SemiBold, FontFeatures = EvenDigits, VerticalAlignment = VerticalAlignment.Bottom,
            // Numbers must stay readable over snow and over night, with or without a background.
            Effect = c.Opacity < .45 ? new DropShadowEffect { BlurRadius = 3, OffsetX = 0, OffsetY = 0, Color = Colors.Black, Opacity = 1 } : null
        };
        Control Value(HudCell cell) => new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = size * .12, HorizontalAlignment = HorizontalAlignment.Right,
            Children = { Text(cell.Number, white, 1), new Panel { Margin = new(0, 0, 0, size * .1), VerticalAlignment = VerticalAlignment.Bottom, IsVisible = cell.Unit.Length > 0, Children = { Text(cell.Unit, white, .58) } } }
        };
        var graph = c.Graph && frames.Length > 1 ? new FrameGraph(frames, Paint(c.GraphColour), Math.Max(1, size / 14)) : null;

        if (c.FpsOnly && rows.Count == 1) { Child = Text(rows[0].Cells[0].Number, Paint(c.FpsColour), 1.25, true); return; }
        if (c.Horizontal)
        {
            var line = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = size * .75, LineSpacing = size * .1, MaxWidth = Math.Max(size * 12, width - 2 * Padding.Left) };
            foreach (var r in rows)
            {
                var part = new StackPanel { Orientation = Orientation.Horizontal, Spacing = size * .4 };
                if (r.Label.Length > 0) part.Children.Add(Text(r.Label, Paint(r.Colour), 1, true));
                foreach (var cell in r.Cells) { var v = Value(cell); v.MinWidth = cell.Unit is "%" or "" ? size * 1.5 : size * 2.6; part.Children.Add(v); }
                line.Children.Add(part);
            }
            if (graph is not null) { graph.Width = size * 7; graph.Height = size * 1.1; line.Children.Add(graph); }
            Child = line;
            return;
        }

        var most = rows.Max(r => r.Cells.Length);
        var grid = new Grid { ColumnSpacing = size * .5, RowSpacing = size * .04 };
        for (var i = 0; i <= most; i++) grid.ColumnDefinitions.Add(new(GridLength.Auto) { MinWidth = i == 0 ? size * 3 : i <= 2 ? size * 3.1 : 0 });
        foreach (var r in rows)
        {
            var y = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new(GridLength.Auto));
            void Put(Control what, int x, int span = 1) { Grid.SetRow(what, y); Grid.SetColumn(what, x); Grid.SetColumnSpan(what, span); grid.Children.Add(what); }
            if (r.Label.Length == 0) { Put(Text(r.Cells[0].Number, white, 1), 0, most + 1); continue; }
            Put(Text(r.Label, Paint(r.Colour), 1, true), 0);
            for (var i = 0; i < r.Cells.Length; i++) Put(Value(r.Cells[i]), i + 1);
        }
        if (graph is null) { Child = grid; return; }
        graph.Height = size * 1.9; graph.Margin = new(0, size * .25, 0, size * .1);
        Child = new StackPanel { Children = { grid, graph } };
    }

    /// <summary>One line, a point for each frame. The scale is fixed at 0 to 50 ms, so a flat line means even frames.</summary>
    sealed class FrameGraph(double[] times, IBrush colour, double thickness) : Control
    {
        public override void Render(DrawingContext d)
        {
            var (w, h) = (Bounds.Width, Bounds.Height);
            if (w <= 0 || h <= 0) return;
            var shape = new StreamGeometry();
            using (var g = shape.Open())
                for (var i = 0; i < times.Length; i++)
                {
                    var at = new Point(w * i / (times.Length - 1), h - thickness - (h - 2 * thickness) * Math.Clamp(times[i] / 50, 0, 1));
                    if (i == 0) g.BeginFigure(at, false); else g.LineTo(at);
                }
            d.DrawGeometry(null, new Pen(colour, thickness, lineJoin: PenLineJoin.Round), shape);
        }
    }
}

/// <summary>
/// The performance overlay: a window above the others that never takes input. It is not part of a game's own picture, so it is safe
/// with anti-cheat programs, and a game in exclusive full screen covers it.
/// </summary>
public sealed class PerformanceWindow : Window
{
    readonly LauncherState _state;
    readonly HudView _view = new();
    readonly Grid? _cells;
    readonly FrameStats _frames = new();
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    PerformanceSample? _sample;
    BatteryInfo? _battery;
    int _watching;
    long _lastFrame;
    bool _measuring;
    SensorReading? _sensors;
    long _lastSensors, _lastOwn;

    public HudView View => _view;

    public PerformanceWindow(LauncherState state)
    {
        _state = state;
        Title = Product.Name + " performance";
        SystemDecorations = SystemDecorations.None; ShowInTaskbar = false; Topmost = true; CanResize = false; ShowActivated = false; Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent]; Background = Brushes.Transparent;
        if (Machine.Linux) // see the quick menu
        {
            SizeToContent = SizeToContent.Manual; WindowState = WindowState.FullScreen;
            Grid.SetColumn(_view, 1); Grid.SetRow(_view, 1); // in a cell that is as large as what is in it
            Content = _cells = new Grid { Children = { _view } };
        }
        else Content = _view;
        _timer.Tick += (_, _) => Tick();
        SizeChanged += (_, _) => Place();
        if (state.S.Frames is { } feed) { feed.Arrived += OnFrames; feed.Sensed += OnSensors; feed.Watch(0); }
        Opened += (_, _) => { if (TryGetPlatformHandle()?.Handle is { } h) state.S.Windows.MakeClickThrough(h); _timer.Start(); Tick(); };
        Closed += (_, _) => { _timer.Stop(); _own = false; (_state.Measured, _state.Sensors) = (null, null); if (state.S.Frames is { } f) { f.Arrived -= OnFrames; f.Sensed -= OnSensors; f.Stop(); } };
    }

    async void Tick()
    {
        // With the quick menu open, the game behind it stays the subject for as long as it draws.
        var front = _state.S.Windows.ForegroundProcess;
        if (front == Environment.ProcessId) { if (!_own && !(_frames.Any && Environment.TickCount64 - _lastFrame < 3000)) { _own = true; _watching = 0; _frames.Clear(); _lastOwn = 0; CountOwn(default); } }
        else if (front > 0 && front != _watching) { _own = false; _watching = front; _frames.Clear(); _state.S.Frames?.Watch(front); }
        if (_frames.Any && Environment.TickCount64 - _lastFrame > 3000) _frames.Clear();
        if (TryGetPlatformHandle()?.Handle is { } h) _state.S.Windows.Raise(h);
        if (_measuring) return;
        _measuring = true;
        try { (_sample, _battery) = await Task.Run(() => (_state.S.System.Sample(), _state.S.System.Battery)); }
        catch (Exception e) { _state.S.Log("Overlay: " + e.Message); }
        finally { _measuring = false; }
        Draw();
    }

    // Windows does not count the pictures of a program that is drawn like the launcher, so it counts its own.
    bool _own;
    void CountOwn(TimeSpan _)
    {
        if (!_own || !IsVisible) return;
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (_lastOwn != 0) { _frames.Add((now - _lastOwn) * 1000.0 / System.Diagnostics.Stopwatch.Frequency); _lastFrame = Environment.TickCount64; }
        _lastOwn = now;
        RequestAnimationFrame(CountOwn);
    }

    void OnSensors(SensorReading r) => Dispatcher.UIThread.Post(() => { _sensors = r; _lastSensors = Environment.TickCount64; });

    void OnFrames(int pid, double[] times) => Dispatcher.UIThread.Post(() =>
    {
        if (pid != _watching || times.Length == 0) return;
        _frames.AddRange(times); _lastFrame = Environment.TickCount64;
        Draw();
    });

    public void Draw()
    {
        if (_sample is not { } sample) return;
        if (_sensors is { } r && Environment.TickCount64 - _lastSensors < 6000)
            sample = sample with { CpuCelsius = r.CpuCelsius, CpuWatts = r.CpuWatts, GpuWatts = r.GpuWatts, GpuCelsius = r.GpuCelsius ?? sample.GpuCelsius, GpuFanRpm = r.GpuFanRpm ?? sample.GpuFanRpm };
        (_state.Measured, _state.Sensors) = (sample, _sensors);
        var c = Overlay.Read(_state.S.Settings);
        var screen = this.TheScreen();
        // Letters are as tall as MangoHud's on a full HD screen, and keep their share of other screens.
        var size = Math.Max(14, (screen?.Bounds.Height ?? 1080) / 1080.0 * 24) / (screen?.Scaling ?? 1);
        _view.Show(c, Hud.Rows(c, sample, _frames, _battery, DateTime.Now), _frames.Recent(160), size, (screen?.Bounds.Width ?? 1920) * .97 / (screen?.Scaling ?? 1));
        _place = c.Place;
        Place();
    }
    HudPlace _place;

    void Place()
    {
        if (this.TheScreen() is not { } screen) return;
        if (Machine.Linux)
        {
            _view.Margin = new(screen.Bounds.Height * .012 / screen.Scaling);
            var (left, right) = _place switch { HudPlace.TopLeft or HudPlace.MiddleLeft or HudPlace.BottomLeft => (0, 1), HudPlace.TopCenter or HudPlace.BottomCenter => (1, 1), _ => (1, 0) };
            var (above, below) = _place switch { HudPlace.TopLeft or HudPlace.TopCenter or HudPlace.TopRight => (0, 1), HudPlace.MiddleLeft or HudPlace.MiddleRight => (1, 1), _ => (1, 0) };
            _cells!.ColumnDefinitions = new($"{left}*,Auto,{right}*"); _cells.RowDefinitions = new($"{above}*,Auto,{below}*");
            return;
        }
        var (area, gap) = (screen.Bounds, (int)(screen.Bounds.Height * .012));
        int w = (int)Math.Ceiling(Bounds.Width * screen.Scaling), h = (int)Math.Ceiling(Bounds.Height * screen.Scaling);
        var x = _place switch { HudPlace.TopLeft or HudPlace.MiddleLeft or HudPlace.BottomLeft => area.X + gap, HudPlace.TopCenter or HudPlace.BottomCenter => area.X + (area.Width - w) / 2, _ => area.Right - w - gap };
        var y = _place switch { HudPlace.TopLeft or HudPlace.TopCenter or HudPlace.TopRight => area.Y + gap, HudPlace.MiddleLeft or HudPlace.MiddleRight => area.Y + (area.Height - h) / 2, _ => area.Bottom - h - gap };
        if (Position != new PixelPoint(x, y)) Position = new(x, y);
    }
}

static class ScreenOf
{
    /// <summary>The screen that everything is on. gamescope has one and does not call it the first.</summary>
    public static Avalonia.Platform.Screen? TheScreen(this Window w) => w.Screens.Primary ?? w.Screens.All.FirstOrDefault();
}
