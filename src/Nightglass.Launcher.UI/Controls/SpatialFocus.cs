using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
namespace Nightglass.Launcher.UI.Controls;

/// <summary>Moves focus to the nearest control in a direction, which is what a stick or D-pad expects.</summary>
public static class SpatialFocus
{
    public static IEnumerable<Button> Targets(Visual scope) =>
        scope.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled && b.Focusable);

    public static bool Move(Visual scope, Nav direction)
    {
        var all = Targets(scope).ToList();
        if (all.FirstOrDefault(b => b.IsFocused) is not { } current) return all.FirstOrDefault()?.Focus(NavigationMethod.Directional) ?? false;
        var from = Bounds(current, scope);
        var best = all.Where(b => b != current).Select(b => (Button: b, Score: Score(from, Bounds(b, scope), direction)))
            .Where(x => x.Score is not null).OrderBy(x => x.Score).FirstOrDefault();
        if (best.Button is null) return false;
        best.Button.Focus(NavigationMethod.Directional);
        best.Button.BringIntoView();
        return true;
    }

    // Layout position only: a focused cover is drawn higher than it sits, and that must not affect the choice.
    static Rect Bounds(Visual v, Visual scope)
    {
        double x = 0, y = 0;
        for (var p = v; p is not null && p != scope; p = p.GetVisualParent()) { x += p.Bounds.X; y += p.Bounds.Y; }
        return new(x, y, v.Bounds.Width, v.Bounds.Height);
    }

    public static double? Score(Rect from, Rect to, Nav direction)
    {
        var horizontal = direction is Nav.Left or Nav.Right;
        var ahead = direction switch { Nav.Left => from.Left - to.Right, Nav.Right => to.Left - from.Right, Nav.Up => from.Top - to.Bottom, _ => to.Top - from.Bottom };
        if (ahead < -1) return null;
        var (a1, a2, b1, b2) = horizontal ? (from.Top, from.Bottom, to.Top, to.Bottom) : (from.Left, from.Right, to.Left, to.Right);
        var gap = Math.Max(0, Math.Max(b1 - a2, a1 - b2));
        // Sideways moves stay in the same row; otherwise Right at the end of a row would jump to another one.
        if (horizontal && gap > 0) return null;
        return ahead + gap * 3 + Math.Abs((a1 + a2) / 2 - (b1 + b2) / 2) * 0.1;
    }
}
