using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Downloads;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Screens;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>A loading bar. Without a number a short piece runs along it, so that it is seen to be at work.</summary>
public sealed class LoadingBar : Border
{
    readonly Border _fill;
    readonly DispatcherTimer _run = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
    double? _share = 0;
    double _shown, _at;

    public LoadingBar(double height)
    {
        Height = height; CornerRadius = new(height / 2); ClipToBounds = true; Background = Ui.Brush("Track");
        Child = _fill = new Border { Background = Ui.Brush("Signal"), CornerRadius = new(height / 2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        if (Shop.Here && height >= 7) // striped like the tape on a parcel
        {
            CornerRadius = _fill.CornerRadius = new(1);
            Color lamp = Sky.Current.Lamp, dark = Color.FromRgb((byte)(lamp.R * .72), (byte)(lamp.G * .72), (byte)(lamp.B * .72));
            _fill.Background = new LinearGradientBrush { SpreadMethod = GradientSpreadMethod.Repeat, StartPoint = new(0, 0, RelativeUnit.Absolute), EndPoint = new(9, 9, RelativeUnit.Absolute), GradientStops = { new(lamp, 0), new(lamp, .5), new(dark, .5), new(dark, 1) } };
        }
        SizeChanged += (_, _) => Draw();
        _run.Tick += (_, _) => { _at = (_at + .012) % 1; if (_share is { } s) { _shown += (s - _shown) * .18; if (Math.Abs(s - _shown) < .0005) { _shown = s; _run.Stop(); } } Draw(); };
        AttachedToVisualTree += (_, _) => Go();
        DetachedFromVisualTree += (_, _) => _run.Stop();
    }
    /// <summary>0 to 1, or null while nobody knows.</summary>
    public double? Share
    {
        get => _share;
        set { var v = value is { } n ? Math.Clamp(n, 0, 1) : (double?)null; if (v == _share) return; if (_share is null || v < _share) _shown = v ?? 0; _share = v; Go(); }
    }
    void Go()
    {
        if (Motion.Still || TopLevel.GetTopLevel(this) is null) { _shown = _share ?? 0; _at = .35; _run.Stop(); }
        else if (!_run.IsEnabled) _run.Start();
        Draw();
    }
    void Draw()
    {
        var w = Bounds.Width;
        if (_share is not null) { _fill.Margin = default; _fill.Width = Math.Max(0, w * _shown); return; }
        const double piece = .3;
        var left = -piece + _at * (1 + piece);
        _fill.Margin = new(w * left, 0, 0, 0); _fill.Width = w * piece;
    }
}

/// <summary>What happens to a game that is on its way: downloading or installing, how far, how fast and how long.</summary>
public sealed class ProgressPanel : UserControl
{
    readonly LauncherState _state;
    readonly StackPanel _sign = Ui.Line(0);
    readonly TextBlock _what = Ui.Text("", "strong"), _percent = Ui.Text("", "strong"), _facts = Ui.Text("", "quiet", "small");
    readonly LoadingBar _bar = new(10);
    readonly Control _instead;
    Game? _game;
    string? _icon;

    /// <param name="instead">Shown while nothing is on its way.</param>
    public ProgressPanel(LauncherState state, Control instead)
    {
        (_state, _instead) = (state, instead);
        _what.FontSize = _percent.FontSize = 21; _percent.Foreground = Ui.Brush("Signal");
        foreach (var c in new Control[] { _sign, _what, _percent, _facts }) c.VerticalAlignment = VerticalAlignment.Center;
        var g = Ui.Glass(Ui.Stack(11, Ui.Split(Ui.Line(12, _sign, _what, _percent), _facts), _bar), 0); g.Padding = new(24, 15, 24, 17);
        g.Width = 700; g.HorizontalAlignment = HorizontalAlignment.Left;
        Content = g; IsVisible = false;
        AttachedToVisualTree += (_, _) => { _state.DownloadMoved += Draw; Draw(); };
        DetachedFromVisualTree += (_, _) => _state.DownloadMoved -= Draw;
    }
    public void Show(Game game) { _game = game; Draw(); }
    /// <summary>For places with less room.</summary>
    public double Wide { set => ((Border)Content!).Width = value; }

    void Draw()
    {
        var item = _game is { } g ? _state.Download(g) : null;
        IsVisible = item is not null; _instead.IsVisible = item is null;
        if (item is null) return;
        var (what, share) = Now(_state, item);
        _what.Text = what; _bar.Share = share;
        _percent.Text = share is { } s && item.State != DownloadState.Failed ? $"{Math.Floor(s * 100):0}%" : "";
        _facts.Text = Facts(item) is { Length: > 0 } f ? f : _state.StoreName(item.StoreId);
        var icon = DownloadsScreen.Sign(item);
        if (icon == _icon) return;
        _icon = icon; _sign.Children.Clear(); _sign.Children.Add(new Icon(icon, 25) { Foreground = Ui.Brush("Signal") });
    }

    /// <summary>In words without a number, and how far the bar is.</summary>
    public static (string What, double? Share) Now(LauncherState state, DownloadItem i) => i switch
    {
        { State: DownloadState.Running, Phase: DownloadPhase.Installing } => (T("Installing"), i.Installed),
        { State: DownloadState.Running, Phase: DownloadPhase.Downloading } => (T("Downloading"), i.Fraction),
        { State: DownloadState.Running } => (T("Preparing the download"), i.Fraction is > 0 ? i.Fraction : null),
        _ => (state.Say(i), i.Fraction ?? 0)
    };
    public static string Facts(DownloadItem i)
    {
        var parts = new List<string>();
        if (i is { Phase: DownloadPhase.Installing, State: DownloadState.Running }) { if (i.Total is { } size) parts.Add(LauncherState.Size(size)); return string.Join(", ", parts); }
        if (i is { Total: { } all, Fraction: { } p }) parts.Add(T("{0} of {1}", LauncherState.Size(all * p), LauncherState.Size(all)));
        if (i.Speed is { } s) parts.Add(T("{0} each second", LauncherState.Size(s)));
        if (i.Left is { } t) parts.Add(LeftOf(t));
        return string.Join(", ", parts);
    }
    public static string LeftOf(TimeSpan t) => t.TotalHours >= 1 ? T("{0} h {1} min left", (int)t.TotalHours, t.Minutes) : T("{0} min left", Math.Max(1, (int)Math.Ceiling(t.TotalMinutes)));
}
