using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Nightglass.Core.Library;
namespace Nightglass.Launcher.UI.Controls;

public enum View { Sky, Glass, Home, Full }

/// <summary>
/// What lies behind every screen. A night glass is a ship's telescope for the dark, so setup and an empty Home look
/// through a large lens. A chosen game fills the whole screen with its own picture.
/// </summary>
public sealed class Backdrop : Panel
{
    readonly Panel _room = new(), _full = new();
    readonly Lens _lens = new() { Opacity = 0 };
    readonly Starfield _stars = new();
    readonly Border _shadeSide = new() { Opacity = 0 }, _shadeFoot = new();
    string? _key;
    View _view;
    int _turn;

    public Backdrop()
    {
        ClipToBounds = true;
        Children.AddRange([_stars, _room, _full, _shadeSide, _shadeFoot, _lens]);
        Paint();
        Sky.Changed += Paint;
        if (!Motion.Still) foreach (var c in new Control[] { _lens, _shadeSide, _full, _room }) c.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(260) }];
    }

    static LinearGradientBrush Gradient(double x1, double y1, double x2, double y2, params (Color, double)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = new(x1, y1, RelativeUnit.Relative), EndPoint = new(x2, y2, RelativeUnit.Relative) };
        foreach (var (c, at) in stops) b.GradientStops.Add(new(c, at));
        return b;
    }
    void Paint()
    {
        var d = Sky.Current.Deep;
        Color A(byte a) => Color.FromArgb(a, d.R, d.G, d.B);
        _shadeFoot.Background = Gradient(0, 1, 0, 0, (A(255), 0), (A(200), .22), (A(60), .55), (A(20), .8), (A(150), 1));
        _shadeSide.Background = Gradient(0, 0, 1, 0, (A(245), 0), (A(215), .38), (A(40), .78), (A(0), 1));
    }

    protected override Size ArrangeOverride(Size s)
    {
        _lens.Width = _lens.Height = s.Height * .6;
        _lens.HorizontalAlignment = HorizontalAlignment.Right; _lens.VerticalAlignment = VerticalAlignment.Top;
        _lens.Margin = new(0, s.Height * .105, s.Width * .05, 0);
        _lens.Measure(s);
        return base.ArrangeOverride(s);
    }

    public async void Show(Game? game, ArtLoader art, View view)
    {
        var turn = ++_turn;
        if (_key == (game?.Key ?? (view == View.Glass ? "" : null)) && _view == view) return;
        if (_key != game?.Key && !Motion.Still) await Task.Delay(110); // do not decode art for games that are only being passed
        if (turn != _turn) return;
        (_key, _view) = (game?.Key, view);
        if (game is null) { Replace(_room, null, 0); Replace(_full, null, 0); _lens.Opacity = _shadeSide.Opacity = 0; if (view == View.Glass) { _key = ""; _lens.Picture = NightScene.Get("setup open water", 800, 800); _lens.Opacity = 1; } return; }
        var picture = await art.BackgroundAsync(game, 1600) ?? await art.CoverAsync(game, 700) ?? NightScene.Get(game.Key, 1280, 800);
        var soft = await art.BackgroundAsync(game, 12) ?? await art.CoverAsync(game, 8) ?? NightScene.Get(game.Key, 10, 6);
        if (turn != _turn) return;
        Replace(_room, soft, .62);
        Replace(_full, view is View.Full or View.Home ? picture : null, .96);
        _lens.Picture = picture;
        _lens.Opacity = view == View.Glass ? 1 : 0;
        _shadeSide.Opacity = view == View.Full ? 1 : view == View.Home ? .55 : 0;
    }

    static void Replace(Panel layer, Bitmap? next, double opacity)
    {
        var old = layer.Children.ToList();
        if (next is not null)
        {
            var image = new Image { Source = next, Stretch = Stretch.UniformToFill, Opacity = Motion.Still ? opacity : 0 };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
            layer.Children.Add(image);
            if (!Motion.Still)
            {
                // A slow drift that ends by itself, so a resting screen costs no power.
                image.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse("scale(1)");
                Dispatcher.UIThread.Post(() => image.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse("scale(1.07)"), DispatcherPriority.Loaded);
                image.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(320) }, new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromSeconds(14), Easing = new Avalonia.Animation.Easings.SineEaseOut() }];
                Dispatcher.UIThread.Post(() => image.Opacity = opacity, DispatcherPriority.Loaded);
            }
        }
        if (Motion.Still || next is null) { foreach (var o in old) layer.Children.Remove(o); return; }
        DispatcherTimer.RunOnce(() => { foreach (var o in old) layer.Children.Remove(o); }, TimeSpan.FromMilliseconds(340));
    }
}

/// <summary>A round pane of glass with a picture behind it.</summary>
public sealed class Lens : Panel
{
    readonly Ellipse _picture = new();
    public Lens()
    {
        static LinearGradientBrush Rim(params (string, double)[] stops) { var b = new LinearGradientBrush { StartPoint = new(.15, .05, RelativeUnit.Relative), EndPoint = new(.85, .95, RelativeUnit.Relative) }; foreach (var (c, at) in stops) b.GradientStops.Add(new(Color.Parse(c), at)); return b; }
        Children.AddRange(
        [
            new Ellipse { Margin = new(-16), Fill = new SolidColorBrush(Color.Parse("#22FFFFFF")), Stroke = Rim(("#66FFFFFF", 0), ("#10FFFFFF", .5), ("#40FFFFFF", 1)), StrokeThickness = 1.5 },
            _picture,
            // Darker towards the edge, as light falls off in real optics.
            new Ellipse { Fill = new RadialGradientBrush { GradientStops = { new(Color.Parse("#00000000"), 0), new(Color.Parse("#00000000"), .72), new(Color.Parse("#8C000010"), 1) } } },
            new Ellipse { Fill = new LinearGradientBrush { StartPoint = new(.2, 0, RelativeUnit.Relative), EndPoint = new(.6, .7, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#4DFFFFFF"), 0), new(Color.Parse("#0DFFFFFF"), .38), new(Color.Parse("#00FFFFFF"), .39) } } },
            new Ellipse { Stroke = Rim(("#F2FFFFFF", 0), ("#33FFFFFF", .35), ("#1AFFFFFF", .65), ("#B3FFFFFF", 1)), StrokeThickness = 3 },
        ]);
    }
    public Bitmap? Picture { set => _picture.Fill = value is null ? null : new ImageBrush(value) { Stretch = Stretch.UniformToFill }; }
}

/// <summary>The night behind everything: sky, stars and a glow where the sea would begin.</summary>
public sealed class Starfield : Control
{
    static Starfield() => AffectsRender<Starfield>(BoundsProperty);
    public Starfield() => Sky.Changed += InvalidateVisual;
    public override void Render(DrawingContext c)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        var s = Sky.Current;
        c.FillRectangle(new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(s.High, 0), new(s.Deep, .55), new(s.Deep, 1) } }, new(0, 0, w, h));
        c.DrawEllipse(new RadialGradientBrush { GradientStops = { new(Color.FromArgb(0x70, s.Horizon.R, s.Horizon.G, s.Horizon.B), 0), new(Color.FromArgb(0, s.Horizon.R, s.Horizon.G, s.Horizon.B), 1) } }, null, new(w * .72, h * .42), w * .62, h * .62);
        var random = new Random(41);
        for (var i = 0; i < 190; i++)
        {
            var bright = random.NextDouble();
            var r = h / 800 * (.5 + bright * bright * 1.4);
            c.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(40 + bright * 170), 255, 255, 255)), null, new(random.NextDouble() * w, random.NextDouble() * h * .85), r, r);
        }
    }
}
