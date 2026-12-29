using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
namespace Vela.Launcher.UI.Controls;

/// <summary>Short constructors for the few element types the screens use.</summary>
public static class Ui
{
    public static IBrush Brush(string name) => (IBrush)Application.Current!.FindResource(name)!;

    public static TextBlock Text(string text, params string[] classes) { var t = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis }; t.Classes.AddRange(classes); return t; }
    public static TextBlock Paragraph(string text, double width = 720) { var t = Text(text, "quiet"); t.TextWrapping = TextWrapping.Wrap; t.MaxWidth = width; t.HorizontalAlignment = HorizontalAlignment.Left; return t; }
    public static StackPanel Stack(double spacing, params Control?[] children) { var p = new StackPanel { Spacing = spacing }; p.Children.AddRange(children.OfType<Control>()); return p; }
    public static StackPanel Line(double spacing, params Control?[] children) { var p = Stack(spacing, children); p.Orientation = Orientation.Horizontal; return p; }

    public static Button Button(object content, Action action, params string[] classes)
    {
        var b = new Button { Content = content };
        b.Classes.AddRange(classes);
        b.Click += (_, _) => action();
        return b;
    }

    /// <summary>A label with a value at the right edge.</summary>
    public static Grid Split(Control left, Control right)
    {
        var g = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 16 };
        left.VerticalAlignment = right.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(right, 1);
        g.Children.AddRange([left, right]);
        return g;
    }
}

/// <summary>A row that shows a value. Left and Right change it when <see cref="Adjust"/> is set.</summary>
public sealed class ValueRow : Button
{
    readonly TextBlock _value = new() { TextAlignment = TextAlignment.Right };
    readonly Border? _fill;
    protected override Type StyleKeyOverride => typeof(Button);
    public Action<int>? Adjust { get; init; }

    public ValueRow(string label, string value, bool bar = false)
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        var row = Ui.Split(Ui.Text(label), _value);
        if (!bar) { Content = row; Value = value; return; }
        _fill = new Border { Height = 6, CornerRadius = new(3), HorizontalAlignment = HorizontalAlignment.Left };
        _fill.Bind(Border.BackgroundProperty, this.GetObservable(ForegroundProperty));
        var track = new Border { Height = 6, CornerRadius = new(3), Background = new SolidColorBrush(Color.Parse("#40808080")), Child = _fill, HorizontalAlignment = HorizontalAlignment.Stretch };
        track.SizeChanged += (_, e) => { _width = e.NewSize.Width; Fill(); };
        Content = Ui.Stack(8, row, track);
        Value = value;
        PointerPressed += (_, e) => PointerAdjust(e.GetPosition(track).X);
        PointerMoved += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) PointerAdjust(e.GetPosition(track).X); };
    }
    double _width, _percent;
    public string Value { set => _value.Text = value; }
    public double Percent { get => _percent; set { _percent = Math.Clamp(value, 0, 100); Fill(); } }
    void Fill() { if (_fill is not null) _fill.Width = _width * _percent / 100; }
    void PointerAdjust(double x) { if (_width > 0) Adjust?.Invoke((int)Math.Round(x / _width * 100 - _percent)); }
}
