using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>A menu that bends around a glowing ball. Inside "Games" the ball shows the chosen game.</summary>
public sealed class OrbHome : HomePage
{
    const double Step = 64;
    // Where the ball is painted, which depends on the shape of the screen.
    double _x = 346, _y = 318, _ball = 216;
    double Round => _ball + 156;
    readonly Wheel _wheel;
    readonly Ellipse _glass = new() { Opacity = 0, IsHitTestVisible = false };
    readonly Pipes _pipes;
    bool _inside;
    int _menuAt, _gameAt, _turn;

    public override IReadOnlyList<(string, string)> Hints => _inside ? [.. base.Hints, ("B", T("Back"))] : base.Hints;

    public OrbHome(LauncherState state, Action selected) : base(state, selected)
    {
        _pipes = new(this);
        _wheel = new(d =>
        {
            var y = d * Step;
            return (_x + Math.Sqrt(Round * Round - Math.Min(y * y, Round * Round * .95)), _y + y - 27, d == 0 ? 1.1 : 1, Math.Abs(d) > 4 ? 0 : d == 0 ? 1 : .8 - Math.Abs(d) * .1);
        });
        _wheel.Chose += i => { if (_inside) _gameAt = i; else _menuAt = i; Told(); };
        var canvas = new Canvas { Children = { _glass } };
        Content = new Panel { Children = { _pipes, canvas, _wheel }, ClipToBounds = false };
        LayoutUpdated += (_, _) => Place();
        Fill();
    }

    void Place()
    {
        if (TopLevel.GetTopLevel(this) is not { } top || Bounds.Width < 1 || top.TranslatePoint(new(top.Bounds.Width * .27, top.Bounds.Height * .5), this) is not { } at || top.TranslatePoint(new(0, top.Bounds.Height * .77), this) is not { } foot) return;
        var ball = foot.Y - at.Y;
        if (Math.Abs(at.X - _x) + Math.Abs(at.Y - _y) + Math.Abs(ball - _ball) < .5 && _glass.Width > 0) return;
        (_x, _y, _ball) = (at.X, at.Y, ball);
        _glass.Width = _glass.Height = ball * 2 - 24; Canvas.SetLeft(_glass, _x - ball + 12); Canvas.SetTop(_glass, _y - ball + 12);
        _wheel.Arrange(); _pipes.InvalidateVisual();
    }

    Button Pill(string? icon, string text, string? detail, Action go, Game? g = null)
    {
        var name = Ui.Text(text, "strong"); name.FontSize = 22; name.MaxWidth = 420; name.VerticalAlignment = VerticalAlignment.Center;
        var b = Ui.Button(Ui.Line(13, icon is null ? null : new Icon(icon, 24), name), go, "solid");
        b.CornerRadius = new(27); b.MinWidth = 330; b.Padding = new(24, 8); b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Tag = g;
        Avalonia.Automation.AutomationProperties.SetName(b, detail is { Length: > 0 } ? $"{text}, {detail}" : text);
        return b;
    }

    void Fill()
    {
        List<Button> all = _inside
            ? [.. Games(60).Select(g => Pill(g.Installed ? null : "download", g.Title, Say(g), () => Play(g), g))]
            : [Pill("gamepad-2", T("Games"), T("{0} games", Total), () => Turn(true)), .. Pages.Select(p => Pill(p.Icon, p.Name(), PageDetail(p.Page), () => Go(p.Page))), Pill("power", T("Power"), null, () => Host.Push(new PowerDialog(State, desktop: true)))];
        if (all.Count == 0) all.Add(Pill("store", T("Choose your stores"), null, () => Go(Frame.Stores)));
        _wheel.Fill(all, _inside ? _gameAt : _menuAt);
        Note(_wheel.Item?.Tag as Game); Picture();
    }
    void Turn(bool inside) { _inside = inside; Fill(); UpdateLayout(); _wheel.Take(); Told(); }
    void Told() { Choose(_wheel.Item?.Tag as Game); Picture(); }

    async void Picture()
    {
        var turn = ++_turn;
        if (Current is not { } g) { _glass.Opacity = 0; return; }
        var picture = await State.Art.CoverAsync(g, 700) ?? await State.Art.BackgroundAsync(g, 900) ?? NightScene.Get(g.Key, 600, 600);
        if (turn != _turn) return;
        _glass.Fill = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
        _glass.OpacityMask = new RadialGradientBrush { GradientStops = { new(Colors.White, 0), new(Color.Parse("#E6FFFFFF"), .7), new(Color.Parse("#22FFFFFF"), 1) } };
        _glass.Opacity = .92;
    }

    public override void Rebuild()
    {
        var had = _wheel.IsKeyboardFocusWithin; var key = Current?.Key;
        Fill();
        if (_inside && _wheel.Items.ToList().FindIndex(b => (b.Tag as Game)?.Key == key) is > -1 and var at && at != _gameAt) { _gameAt = at; Fill(); }
        if (had && IsShown) Dispatcher.UIThread.Post(_wheel.Take, DispatcherPriority.Loaded);
    }
    public override void Rise() { if (_inside) Turn(false); else _wheel.Choose(0); }
    public override bool OnNav(Nav nav)
    {
        if (nav is Nav.Up or Nav.Down) { _wheel.Step(nav == Nav.Down ? 1 : -1); return true; }
        if (nav is Nav.Left or Nav.Right) { if (nav == Nav.Left && _inside) Turn(false); return true; }
        return base.OnNav(nav);
    }

    /// <summary>The lines that tie the menu to the ball.</summary>
    sealed class Pipes(OrbHome home) : Control
    {
        public override void Render(DrawingContext c)
        {
            var glow = Sky.Current.Lamp;
            for (var i = -4; i <= 4; i++)
            {
                double y = i * Step, x = Math.Sqrt(home.Round * home.Round - y * y), near = (home._ball + 3) / home.Round;
                Point from = new(home._x + x * near, home._y + y * near), to = new(home._x + x + 2, home._y + y);
                c.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb((byte)(i == 0 ? 220 : 90 - Math.Abs(i) * 10), glow.R, glow.G, glow.B)), i == 0 ? 7 : 3.5, lineCap: PenLineCap.Round), from, to);
            }
        }
    }
}
