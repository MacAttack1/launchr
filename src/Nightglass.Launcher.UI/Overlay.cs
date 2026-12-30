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
    public static IEnumerable<int> Levels => System.IO.File.Exists(File) ? [1, 2, 3, 4, OwnFile] : [1, 2, 3, 4];
    public static int LevelOf(AppSettings s) => Levels.Contains(s.OverlayLevel) ? s.OverlayLevel : 3;
    public static bool UsesFile(AppSettings s) => LevelOf(s) == OwnFile;
    public static string NameOf(int level) => level switch { 1 => T("Frame rate only"), 2 => T("One line"), 3 => T("Detailed"), 4 => T("Everything"), _ => T("My MangoHud.conf") };

    public static readonly HudPlace[] Places = Enum.GetValues<HudPlace>();
    public static string NameOf(HudPlace p) => p switch
    {
        HudPlace.TopLeft => T("Top left"), HudPlace.TopCenter => T("Top middle"), HudPlace.TopRight => T("Top right"), HudPlace.MiddleLeft => T("Left"), HudPlace.MiddleRight => T("Right"),
        HudPlace.BottomLeft => T("Bottom left"), HudPlace.BottomCenter => T("Bottom middle"), _ => T("Bottom right")
    };

    public static HudConfig Read(AppSettings s)
    {
        var level = LevelOf(s);
        if (level == OwnFile)
            try { if (new FileInfo(File).Length < 1 << 18) return HudConfig.Parse(System.IO.File.ReadAllText(File)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { level = 3; }
        return HudConfig.Preset(Math.Min(level, 4)) with { Place = s.OverlayPlace, Scale = Math.Clamp(s.OverlayScale, 0.4, 3), Opacity = Math.Clamp(s.OverlayOpacity, 0, 1) };
    }
}

/// <summary>Draws the overlay's lines in the manner of MangoHud: coloured names, white numbers, small units.</summary>
public sealed class HudView : Border
{
    static readonly FontFeatureCollection EvenDigits = [FontFeature.Parse("tnum")];
    static IBrush Paint(string hex) => new SolidColorBrush(Color.Parse("#" + hex));

    /// <param name="size">Height of the letters.</param>
    public void Show(HudConfig c, IReadOnlyList<HudRow> rows, double[] frames, double size)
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

        if (c.Horizontal)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = size * .75 };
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
        if (c.FpsOnly) { Child = Text(rows[0].Cells[0].Number, Paint(c.FpsColour), 1.25, true); return; }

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
    readonly FrameStats _frames = new();
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    PerformanceSample? _sample;
    BatteryInfo? _battery;
    int _watching;
    long _lastFrame;
    bool _measuring;

    public HudView View => _view;

    public PerformanceWindow(LauncherState state)
    {
        _state = state;
        Title = Product.Name + " performance";
        SystemDecorations = SystemDecorations.None; ShowInTaskbar = false; Topmost = true; CanResize = false; ShowActivated = false; Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent]; Background = Brushes.Transparent;
        Content = _view;
        _timer.Tick += (_, _) => Tick();
        SizeChanged += (_, _) => Place();
        if (state.S.Frames is { } feed) feed.Arrived += OnFrames;
        Opened += (_, _) => { if (TryGetPlatformHandle()?.Handle is { } h) state.S.Windows.MakeClickThrough(h); _timer.Start(); Tick(); };
        Closed += (_, _) => { _timer.Stop(); if (state.S.Frames is { } f) { f.Arrived -= OnFrames; f.Stop(); } };
    }

    async void Tick()
    {
        // Nightglass's own windows are never measured: with the quick menu open, the game behind it stays the subject.
        var front = _state.S.Windows.ForegroundProcess;
        if (front > 0 && front != Environment.ProcessId && front != _watching) { _watching = front; _frames.Clear(); _state.S.Frames?.Watch(front); }
        if (_frames.Any && Environment.TickCount64 - _lastFrame > 3000) _frames.Clear();
        if (TryGetPlatformHandle()?.Handle is { } h) _state.S.Windows.Raise(h);
        if (_measuring) return;
        _measuring = true;
        try { (_sample, _battery) = await Task.Run(() => (_state.S.System.Sample(), _state.S.System.Battery)); }
        catch (Exception e) { _state.S.Log("Overlay: " + e.Message); }
        finally { _measuring = false; }
        Draw();
    }

    void OnFrames(int pid, double[] times) => Dispatcher.UIThread.Post(() =>
    {
        if (pid != _watching || times.Length == 0) return;
        _frames.AddRange(times); _lastFrame = Environment.TickCount64;
        Draw();
    });

    public void Draw()
    {
        if (_sample is not { } sample) return;
        var c = Overlay.Read(_state.S.Settings);
        var screen = Screens.Primary;
        // Letters are as tall as MangoHud's on a full HD screen, and keep their share of other screens.
        var size = Math.Max(14, (screen?.Bounds.Height ?? 1080) / 1080.0 * 24) / (screen?.Scaling ?? 1);
        _view.Show(c, Hud.Rows(c, sample, _frames, _battery, DateTime.Now), _frames.Recent(160), size);
        _place = c.Place;
        Place();
    }
    HudPlace _place;

    void Place()
    {
        if (Screens.Primary is not { } screen) return;
        var (area, gap) = (screen.Bounds, (int)(screen.Bounds.Height * .012));
        int w = (int)Math.Ceiling(Bounds.Width * screen.Scaling), h = (int)Math.Ceiling(Bounds.Height * screen.Scaling);
        var x = _place switch { HudPlace.TopLeft or HudPlace.MiddleLeft or HudPlace.BottomLeft => area.X + gap, HudPlace.TopCenter or HudPlace.BottomCenter => area.X + (area.Width - w) / 2, _ => area.Right - w - gap };
        var y = _place switch { HudPlace.TopLeft or HudPlace.TopCenter or HudPlace.TopRight => area.Y + gap, HudPlace.MiddleLeft or HudPlace.MiddleRight => area.Y + (area.Height - h) / 2, _ => area.Bottom - h - gap };
        if (Position != new PixelPoint(x, y)) Position = new(x, y);
    }
}
