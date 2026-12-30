using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>The product's sign: a lens with a horizon and one star in it.</summary>
public sealed class Mark : Control
{
    public Mark(double size) { Width = Height = size; VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center; }
    // Pages are built again after every change of theme, so an old one must not stay known to the theme.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); Sky.Changed += InvalidateVisual; }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); Sky.Changed -= InvalidateVisual; }
    public override void Render(DrawingContext c)
    {
        var s = Width / 32;
        var lamp = new SolidColorBrush(Sky.Current.Lamp);
        using (c.PushTransform(Matrix.CreateScale(s, s)))
        {
            using (c.PushGeometryClip(new EllipseGeometry(new(3, 3, 26, 26))))
            {
                c.FillRectangle(lamp, new(0, 19.5, 32, 14));
                c.DrawGeometry(new SolidColorBrush(Sky.Current.Deep), null, StreamGeometry.Parse("M0 23.5C5 21.5 9 25.5 14 23.5S24 21.5 32 24.5V26C24 23.5 19 27 14 25.5S5 23.5 0 25.5Z"));
            }
            c.DrawGeometry(lamp, null, StreamGeometry.Parse("M17.5 6.5C18 10 19 11 22.5 11.5C19 12 18 13 17.5 16.5C17 13 16 12 12.5 11.5C16 11 17 10 17.5 6.5Z"));
            c.DrawEllipse(null, new Pen(lamp, 2.4), new(16, 16), 13, 13);
        }
    }
}
