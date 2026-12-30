using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>The curved edge of a page that lies behind the open one, with its name along it.</summary>
public sealed class Blade : Control
{
    readonly string _name;
    readonly bool _left;
    public Blade(string name, bool left, Action open) { (_name, _left, Width, Cursor) = (name, left, 50, new(StandardCursorType.Hand)); PointerPressed += (_, _) => open(); Avalonia.Automation.AutomationProperties.SetName(this, name); }

    public override void Render(DrawingContext c)
    {
        var (w, h, s) = (Bounds.Width, Bounds.Height, Sky.Current);
        // The edge bulges in the middle, away from the open page.
        double Edge(double y) => 15 * Math.Pow(Math.Abs(y / h - .5) * 2, 2);
        var g = new StreamGeometry();
        using (var d = g.Open())
        {
            const int n = 24;
            var (outer, inner) = _left ? (0.0, w) : (w, 0.0);
            var sign = _left ? 1 : -1;
            d.BeginFigure(new(outer + sign * Edge(0), 0), true);
            for (var i = 1; i <= n; i++) d.LineTo(new(outer + sign * Edge(h * i / n), h * i / n));
            for (var i = n; i >= 0; i--) d.LineTo(new(inner + sign * Edge(h * i / n), h * i / n));
            d.EndFigure(true);
        }
        Color A(Color k, byte a) => Color.FromArgb(a, k.R, k.G, k.B);
        c.DrawGeometry(new LinearGradientBrush { StartPoint = new(_left ? 0 : 1, 0, RelativeUnit.Relative), EndPoint = new(_left ? 1 : 0, 0, RelativeUnit.Relative), GradientStops = { new(A(Colors.White, s.Light ? (byte)235 : (byte)70), 0), new(A(s.Raised, 235), .35), new(A(s.Raised, 150), 1) } }, new Pen(new SolidColorBrush(A(s.Horizon, 200)), 1.4), g);
        var text = new FormattedText(_name, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Avalonia.Controls.Documents.TextElement.GetFontFamily(this), weight: FontWeight.SemiBold), 21, Ui.Brush("Canvas"));
        using (c.PushTransform(Matrix.CreateRotation(-Math.PI / 2) * Matrix.CreateTranslation(w / 2 - text.Height / 2 + (_left ? 3 : -3), h * .5 + text.Width / 2))) c.DrawText(text, default);
    }
}
