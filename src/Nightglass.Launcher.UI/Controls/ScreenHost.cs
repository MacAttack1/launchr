using Nightglass.Core.Music;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nightglass.Launcher.UI.Screens;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>One full screen or dialog. The host routes controller and keyboard commands to the top one.</summary>
public abstract class Screen : UserControl
{
    public ScreenHost Host { get; internal set; } = null!;
    public virtual bool IsDialog => false;
    /// <summary>The first control is taken first, and not the one that is chosen in a list.</summary>
    public virtual bool FromTop => false;
    /// <summary>What is taken first, where the screen knows better.</summary>
    public virtual Button? Opening => null;
    public virtual IReadOnlyList<(string Button, string Text)> Hints => [("A", T("Select")), ("B", T("Back"))];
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
            if (!_fitWidth) { screen.MinWidth = 0; screen.Width = double.NaN; screen.MaxWidth = 388; screen.HorizontalAlignment = HorizontalAlignment.Stretch; } // the panel is narrower than these were made for
            layer = new Border { Background = new SolidColorBrush(Color.Parse("#A6000006")), Child = new Border { Background = Ui.Brush("Panel"), BorderBrush = Ui.Brush("Edge"), BorderThickness = new(1.2), CornerRadius = Sky.Round(24), Padding = new(30), MaxHeight = 760, MinWidth = _fitWidth ? 0 : 440, Child = screen, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        }
        else if (_fitWidth && screen is not (Frame or SetupScreen))
        {
            // These two draw their own foot; every other full screen gets its button hints here.
            var hints = Ui.Line(26); hints.Margin = new(56, 14, 0, 22);
            foreach (var (b, t) in screen.Hints) hints.Children.Add(Ui.Hint(b, t));
            DockPanel.SetDock(hints, Dock.Bottom);
            var dock = new DockPanel { Children = { hints, screen } };
            dock.Bind(IsVisibleProperty, screen.GetObservable(IsVisibleProperty));
            layer = dock;
            if (Shop.Here && screen is LaunchScreen) { dock.Children.Clear(); hints.VerticalAlignment = VerticalAlignment.Bottom; OnPicture.Bright(hints); var over = new Panel { Children = { screen, hints } }; over.Bind(IsVisibleProperty, screen.GetObservable(IsVisibleProperty)); layer = over; }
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

    /// <summary>Swaps the first screen for a new version of it, below whatever is open.</summary>
    public void ReplaceBottom(Screen screen)
    {
        (_stack[0] as Frame)?.Retire();
        screen.Host = this;
        screen.IsVisible = _stack.Count == 1;
        _stack[0] = screen;
        _layers.Children[0] = screen;
        screen.OnShown();
        while (_stack.Count > 1 && _stack[^1] is PickerDialog) Pop();
        if (_stack.Count == 1) FocusFirst(screen); else _stack[^1].OnShown();
    }

    public void Clear() { while (_stack.Count > 0) { _stack.RemoveAt(_stack.Count - 1); _layers.Children.RemoveAt(_layers.Children.Count - 1); } }

    static void FocusFirst(Screen s) => Dispatcher.UIThread.Post(() =>
    {
        if (s.IsAttachedToVisualTree() && !SpatialFocus.Targets(s).Any(b => b.IsFocused)) (s.Opening ?? SpatialFocus.Targets(s).FirstOrDefault(b => !s.FromTop && b.Classes.Contains("chosen")) ?? SpatialFocus.Targets(s).FirstOrDefault(b => !b.Classes.Contains("tab")))?.Focus(NavigationMethod.Directional);
    }, DispatcherPriority.Loaded);

    public void Navigate(Nav nav)
    {
        if (Top is not { } top) return;
        var before = SpatialFocus.Targets(top).FirstOrDefault(b => b.IsFocused);
        var depth = _stack.Count;
        if (!top.OnNav(nav)) Act(top, nav);
        if (nav == Nav.Accept) Sounds.Play(Cue.Select);
        else if (nav == Nav.Back && _stack.Count < depth) Sounds.Play(Cue.Back);
        else if (_stack.Count == depth && !ReferenceEquals(before, SpatialFocus.Targets(top).FirstOrDefault(b => b.IsFocused))) Sounds.Play(Cue.Move);
    }

    void Act(Screen top, Nav nav)
    {
        var focused = SpatialFocus.Targets(top).FirstOrDefault(b => b.IsFocused);
        switch (nav)
        {
            case Nav.Left or Nav.Right when focused is ValueRow { Adjust: { } adjust } row: adjust(nav == Nav.Left ? -row.Step : row.Step); break;
            case Nav.Up or Nav.Down or Nav.Left or Nav.Right: SpatialFocus.Move(top, nav); break;
            case Nav.Accept: focused?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); break;
            case Nav.Back: if (_stack.Count > 1) Pop(); else EmptyBack?.Invoke(); break;
        }
    }

    public static Nav? FromKey(Key key) => key switch
    {
        Key.Up => Nav.Up, Key.Down => Nav.Down, Key.Left => Nav.Left, Key.Right => Nav.Right, Key.Enter or Key.Space => Nav.Accept, Key.Escape or Key.BrowserBack => Nav.Back,
        Key.F2 or Key.Apps => Nav.Details, Key.F3 => Nav.Favorite, Key.PageUp => Nav.PreviousTab, Key.PageDown => Nav.NextTab, Key.F10 => Nav.Menu, Key.F4 or Key.Home => Nav.Areas, _ => null
    };
}
