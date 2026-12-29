using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
namespace Vela.Launcher.UI.Controls;

/// <summary>One full screen or dialog. The host routes controller and keyboard commands to the top one.</summary>
public abstract class Screen : UserControl
{
    public ScreenHost Host { get; internal set; } = null!;
    public virtual bool IsDialog => false;
    public virtual IReadOnlyList<(string Button, string Text)> Hints => [("A", "Select"), ("B", "Back")];
    /// <summary>Return true when handled.</summary>
    public virtual bool OnNav(Nav nav) => false;
    public virtual void OnShown() { }
    internal IInputElement? LastFocus;
}

/// <summary>A stack of screens, laid out for 1280 × 800 and scaled to any display, from handheld to 4K television.</summary>
public sealed class ScreenHost : Decorator
{
    readonly Panel _layers = new();
    readonly LayoutTransformControl _scale = new();
    readonly List<Screen> _stack = [];
    readonly double _userScale;
    readonly bool _fitWidth;

    /// <param name="fitWidth">False for side panels, which scale by height only.</param>
    public ScreenHost(double userScale, bool fitWidth = true) { (_userScale, _fitWidth) = (userScale, fitWidth); _scale.Child = _layers; Child = _scale; }
    public event Action? EmptyBack;
    public event Action? Changed;
    public Screen? Top => _stack.LastOrDefault();
    public int Depth => _stack.Count;

    protected override Size MeasureOverride(Size available)
    {
        if (!double.IsInfinity(available.Height))
        {
            var fit = _fitWidth ? Math.Min(available.Width / 1280, available.Height / 800) : available.Height / 800;
            var s = Math.Clamp(fit * _userScale, 0.6, 5);
            if (_scale.LayoutTransform is not ScaleTransform t || Math.Abs(t.ScaleX - s) > .001) _scale.LayoutTransform = new ScaleTransform(s, s);
        }
        return base.MeasureOverride(available);
    }

    public void Push(Screen screen)
    {
        if (Top is { } below)
        {
            below.LastFocus = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            if (!screen.IsDialog) below.IsVisible = false; else below.IsEnabled = false;
        }
        screen.Host = this;
        _stack.Add(screen);
        Control layer = screen;
        if (screen.IsDialog)
        {
            screen.HorizontalAlignment = HorizontalAlignment.Center;
            screen.VerticalAlignment = VerticalAlignment.Center;
            layer = new Border { Background = new SolidColorBrush(Color.Parse("#B3081D23")), Child = new Border { Background = Ui.Brush("Deep"), CornerRadius = new(10), Padding = new(28), Child = screen, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        }
        _layers.Children.Add(layer);
        screen.OnShown();
        FocusFirst(screen);
        Changed?.Invoke();
    }

    public void Pop()
    {
        if (_stack.Count == 0) return;
        _stack.RemoveAt(_stack.Count - 1);
        _layers.Children.RemoveAt(_layers.Children.Count - 1);
        if (Top is { } t)
        {
            t.IsVisible = t.IsEnabled = true;
            t.OnShown();
            var back = t.LastFocus;
            Dispatcher.UIThread.Post(() => { if (back is Visual v && v.IsAttachedToVisualTree() && back.Focus(NavigationMethod.Directional)) return; FocusFirst(t); }, DispatcherPriority.Loaded);
        }
        Changed?.Invoke();
    }

    public void Clear() { while (_stack.Count > 0) { _stack.RemoveAt(_stack.Count - 1); _layers.Children.RemoveAt(_layers.Children.Count - 1); } }

    static void FocusFirst(Screen s) => Dispatcher.UIThread.Post(() =>
    {
        if (s.IsAttachedToVisualTree() && !SpatialFocus.Targets(s).Any(b => b.IsFocused)) SpatialFocus.Targets(s).FirstOrDefault(b => !b.Classes.Contains("tab"))?.Focus(NavigationMethod.Directional);
    }, DispatcherPriority.Loaded);

    public void Navigate(Nav nav)
    {
        if (Top is not { } top || top.OnNav(nav)) return;
        var focused = SpatialFocus.Targets(top).FirstOrDefault(b => b.IsFocused);
        switch (nav)
        {
            case Nav.Left or Nav.Right when focused is ValueRow { Adjust: { } adjust }: adjust(nav == Nav.Left ? -5 : 5); break;
            case Nav.Up or Nav.Down or Nav.Left or Nav.Right: SpatialFocus.Move(top, nav); break;
            case Nav.Accept: focused?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); break;
            case Nav.Back: if (_stack.Count > 1) Pop(); else EmptyBack?.Invoke(); break;
        }
    }

    public static Nav? FromKey(Key key) => key switch
    {
        Key.Up => Nav.Up, Key.Down => Nav.Down, Key.Left => Nav.Left, Key.Right => Nav.Right, Key.Enter or Key.Space => Nav.Accept, Key.Escape or Key.BrowserBack => Nav.Back,
        Key.F2 or Key.Apps => Nav.Details, Key.F3 => Nav.Favorite, Key.PageUp => Nav.PreviousTab, Key.PageDown => Nav.NextTab, Key.F10 => Nav.Menu, _ => null
    };
}
