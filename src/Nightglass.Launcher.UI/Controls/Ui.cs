using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>Short constructors for the few element types the screens use.</summary>
public static class Ui
{
    public static IBrush Brush(string name) => (IBrush)Application.Current!.FindResource(name)!;

    public static TextBlock Text(string text, params string[] classes) { var t = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis }; t.Classes.AddRange(classes); return t; }
    public static TextBlock Paragraph(string text, double width = 720) { var t = Text(text, "quiet"); t.TextWrapping = TextWrapping.Wrap; t.MaxWidth = width; t.HorizontalAlignment = HorizontalAlignment.Left; return t; }
    public static StackPanel Stack(double spacing, params Control?[] children) { var p = new StackPanel { Spacing = spacing }; p.Children.AddRange(children.OfType<Control>()); return p; }
    public static StackPanel Line(double spacing, params Control?[] children) { var p = Stack(spacing, children); p.Orientation = Orientation.Horizontal; return p; }

    /// <summary>A panel of smoked glass.</summary>
    public static Border Glass(Control child, double padding = 20) { var b = new Border { Child = child, Padding = new(padding) }; b.Classes.Add("glass"); return b; }
    public static StackPanel IconText(string icon, string text, double size = 22) { var t = Text(text); t.VerticalAlignment = VerticalAlignment.Center; return Line(12, new Icon(icon, size), t); }

    /// <summary>The same for a row with something at its right: long words get a second line or end in dots, and never lie under it.</summary>
    public static Control IconRow(string? icon, string text, int lines = 1)
    {
        var t = Text(text); t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis; t.MaxLines = lines; if (lines > 1) t.TextWrapping = TextWrapping.Wrap;
        if (icon is null) return t;
        var sign = new Icon(icon, 22) { Margin = new(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(sign, Dock.Left);
        return new DockPanel { Children = { sign, t } };
    }

    /// <summary>A controller button as it is printed on the controller, with what it does.</summary>
    public static StackPanel Hint(string button, string text)
    {
        var colour = button switch { "A" => "#7FE08A", "B" => "#FF8A80", "X" => "#7DB9FF", "Y" => "#FFD666", _ => "#F5F3EC" };
        var cap = new Border { Background = new SolidColorBrush(Color.Parse(Sky.Current.Light ? "#E6161A22" : "#66000000")), BorderBrush = new SolidColorBrush(Color.Parse(colour), .55), BorderThickness = new(1.5), CornerRadius = new(15), MinWidth = 30, Height = 30, Padding = new(9, 0),
            Child = new TextBlock { Text = button, FontSize = 16, FontWeight = FontWeight.ExtraBold, Foreground = new SolidColorBrush(Color.Parse(colour)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        if (button.Length == 1) { cap.Width = 30; cap.Padding = default; }
        var label = Text(text, "small"); label.VerticalAlignment = VerticalAlignment.Center;
        return Line(9, cap, label);
    }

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
    readonly Border? _fill, _knob;
    protected override Type StyleKeyOverride => typeof(Button);
    public Action<int>? Adjust { get; init; }
    /// <summary>How far one press of Left or Right goes, in percent.</summary>
    public int Step { get; set; } = 5;
    /// <summary>Shows the value that the device has now, where something else can change it.</summary>
    public Action? Refresh { get; set; }

    public ValueRow(string label, string value, bool bar = false, string? icon = null, string[]? marks = null)
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        var row = Ui.Split(Ui.IconRow(icon, label), _value);
        if (!bar) { Content = row; Value = value; return; }
        _fill = new Border { Height = 8, CornerRadius = new(4), HorizontalAlignment = HorizontalAlignment.Left };
        _fill.Bind(Border.BackgroundProperty, this.GetObservable(ForegroundProperty));
        // The dot shows where the value is and is what a finger takes hold of.
        _knob = new Border { Width = Knob, Height = Knob, CornerRadius = new(Knob / 2), HorizontalAlignment = HorizontalAlignment.Left, BoxShadow = BoxShadows.Parse("0 1 5 0 #80000000"), IsHitTestVisible = false };
        _knob.Bind(Border.BackgroundProperty, this.GetObservable(ForegroundProperty));
        var track = new Border { Margin = new(Knob / 2, 0), Height = 8, CornerRadius = new(4), Background = new SolidColorBrush(Color.Parse("#40808080")), Child = _fill, HorizontalAlignment = HorizontalAlignment.Stretch };
        track.SizeChanged += (_, e) => { _width = e.NewSize.Width; Fill(); };
        var slide = new Panel { Height = Knob, Background = Brushes.Transparent, Children = { track, _knob } };
        Panel? scale = null;
        if (marks is not null)
        {
            // The words stand under the places where the dot stops.
            scale = new Panel { Height = 20 };
            foreach (var m in marks) scale.Children.Add(new TextBlock { Text = m, FontSize = 14, FontWeight = FontWeight.SemiBold, Width = 110, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Opacity = .85 });
            track.SizeChanged += (_, e) => { for (var i = 0; i < marks.Length; i++) { var x = Knob / 2 + (marks.Length == 1 ? 0 : e.NewSize.Width * i / (marks.Length - 1)); var t = (TextBlock)scale.Children[i]; var left = Math.Clamp(x - 55, 0, Math.Max(0, e.NewSize.Width + Knob - 110)); t.TextAlignment = x - 55 < 0 ? TextAlignment.Left : x + 55 > e.NewSize.Width + Knob ? TextAlignment.Right : TextAlignment.Center; t.Margin = new(left, 0, 0, 0); } };
        }
        Content = Ui.Stack(6, row, slide, scale);
        Value = value;
        // Taken before the button sees it, so that sliding does not also press the row, which would mute the sound.
        slide.PointerPressed += (_, e) => { if (!e.GetCurrentPoint(slide).Properties.IsLeftButtonPressed) return; e.Handled = true; Focus(); e.Pointer.Capture(slide); PointerAdjust(e.GetPosition(track).X); };
        slide.PointerMoved += (_, e) => { if (e.Pointer.Captured == slide) { e.Handled = true; PointerAdjust(e.GetPosition(track).X); } };
        slide.PointerReleased += (_, e) => { if (e.Pointer.Captured == slide) { e.Handled = true; e.Pointer.Capture(null); } };
    }
    const double Knob = 24;
    double _width, _percent;
    public string Value { set => _value.Text = value; }
    public double Percent { get => _percent; set { _percent = Math.Clamp(value, 0, 100); Fill(); } }
    void Fill() { if (_fill is null || _knob is null) return; var x = _width * _percent / 100; _fill.Width = x; _knob.Margin = new(x, 0, 0, 0); }
    void PointerAdjust(double x) { if (_width > 0) Adjust?.Invoke((int)Math.Round(x / _width * 100 - _percent)); }
}

/// <summary>A row with a switch. What the device cannot do is shown, but cannot be switched, and says why.</summary>
public sealed class SwitchRow : Button
{
    readonly Border _track = new() { Width = 46, Height = 26, CornerRadius = new(13), VerticalAlignment = VerticalAlignment.Center }, _dot = new() { Width = 20, Height = 20, CornerRadius = new(10), Margin = new(3, 0), VerticalAlignment = VerticalAlignment.Center, Background = Brushes.White, BoxShadow = BoxShadows.Parse("0 1 3 0 #80000000") };
    readonly TextBlock _note = Ui.Text("", "small", "quiet");
    readonly string _label;
    protected override Type StyleKeyOverride => typeof(Button);
    bool _on;
    public bool On { get => _on; set { _on = value; _dot.HorizontalAlignment = value ? HorizontalAlignment.Right : HorizontalAlignment.Left; _track.Background = new SolidColorBrush(Color.Parse(value ? "#2BA9D9" : "#60808A9A")); Avalonia.Automation.AutomationProperties.SetName(this, $"{_label}, {(value ? T("On") : T("Off"))}"); } }
    public string Note { set { _note.Text = value; _note.IsVisible = value != ""; } }
    public SwitchRow(string label, bool on, Action<bool> change, string? icon = null, string note = "")
    {
        _label = label; HorizontalAlignment = HorizontalAlignment.Stretch;
        _track.Child = _dot; _note.TextWrapping = TextWrapping.Wrap;
        Content = Ui.Stack(2, Ui.Split(Ui.IconRow(icon, label, 2), _track), _note);
        (On, Note) = (on, note);
        Click += (_, _) => { On = !On; change(On); };
    }
}

/// <summary>Sets white letters inside a dark label that lies on a picture, whatever the theme's own text colour is.</summary>
public static class OnPicture
{
    public static T Bright<T>(T control) where T : Control { Avalonia.Controls.Documents.TextElement.SetForeground(control, Brushes.White); return control; }
}
