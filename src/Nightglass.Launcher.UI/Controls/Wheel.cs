using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>
/// A list in which the chosen entry stays in its place and the others move past it. Where an entry lies, how large and how
/// bright it is depends only on how far it is from the chosen one.
/// </summary>
/// <param name="lean">How far an entry is turned away: its slope in degrees and its width compared with the front. Entries nearer to the chosen one then cover the others.</param>
public sealed class Wheel(Func<int, (double X, double Y, double Scale, double Light)> place, Func<int, (double Slope, double Narrow)>? lean = null) : Canvas
{
    readonly List<Button> _items = [];
    public int Index { get; private set; }
    public int Count => _items.Count;
    public IReadOnlyList<Button> Items => _items;
    public Button? Item => _items.ElementAtOrDefault(Index);
    public event Action<int>? Chose;

    public void Fill(IEnumerable<Button> items, int at)
    {
        Children.Clear(); _items.Clear(); _items.AddRange(items);
        for (var i = 0; i < _items.Count; i++)
        {
            var (b, index) = (_items[i], i);
            b.RenderTransformOrigin = new(0, .5, RelativeUnit.Relative);
            b.GotFocus += (_, _) => { if (Index != index) Choose(index); };
            Children.Add(b);
        }
        Index = Math.Clamp(at, 0, Math.Max(0, _items.Count - 1));
        Arrange();
        if (!Motion.Still) Dispatcher.UIThread.Post(() => { foreach (var b in _items) b.Transitions = [new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(170), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }, new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(170) }]; }, DispatcherPriority.Background);
    }

    /// <summary>False when the list ends there.</summary>
    public bool Step(int by) { var to = Index + by; if (to < 0 || to >= _items.Count) return false; Choose(to); return true; }
    public void Choose(int index)
    {
        if (index < 0 || index >= _items.Count) return;
        Index = index; Arrange();
        _items[index].Focus(NavigationMethod.Directional);
        Chose?.Invoke(index);
    }
    public void Take() => Item?.Focus(NavigationMethod.Directional);

    public void Arrange()
    {
        for (var i = 0; i < _items.Count; i++)
        {
            var (x, y, scale, light) = place(i - Index);
            var b = _items[i];
            b.IsVisible = light > .01; b.Opacity = light;
            b.Classes.Set("chosen", i == Index); // the focus returns here after another page
            if (lean is not null) b.ZIndex = 100 - Math.Abs(i - Index);
            var (slope, narrow) = lean?.Invoke(i - Index) ?? (0, 1);
            b.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse(lean is null ? string.Create(CultureInfo.InvariantCulture, $"scale({scale:0.###}) translate({x:0.#}px,{y:0.#}px)")
                : string.Create(CultureInfo.InvariantCulture, $"skew(0deg,{slope:0.#}deg) scale({scale * narrow:0.###},{scale:0.###}) translate({x:0.#}px,{y:0.#}px)"));
        }
    }
}
