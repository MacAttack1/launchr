namespace Nightglass.Core.Windows;

public readonly record struct Box(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool Holds(Box b) => b.X >= X && b.Y >= Y && b.Right <= Right && b.Bottom <= Bottom;
}

/// <param name="Ours">Belongs to Nightglass.</param>
/// <param name="OfStore">Belongs to a program in the store's folder.</param>
/// <param name="Owned">A dialog of another window.</param>
public sealed record WindowFact(nint Id, bool Ours, bool OfStore, bool Owned, bool Resizable, bool Maximized, bool Minimized, Box Bounds);

public sealed record WindowStep(nint Id, Box? Place = null, bool Restore = false, bool Raise = false);

/// <summary>
/// Decides where another program's windows go while they are shown inside the launcher's frame. Windows does not bring
/// a window forward when its program took long to start, which is why store windows used to stay behind the launcher.
/// </summary>
/// <param name="before">Windows that were open earlier. They only take part if they belong to the store.</param>
public sealed class WindowArranger(IEnumerable<nint> before)
{
    readonly HashSet<nint> _before = [.. before];
    readonly Dictionary<nint, (Box Area, bool Settled)> _placed = [];
    readonly HashSet<nint> _raised = [];

    /// <summary>How many of the store's windows the user can see now.</summary>
    public int Showing { get; private set; }
    /// <summary>The one in front of the others, which gets what is typed. Zero when there is none.</summary>
    public nint Front { get; private set; }

    /// <param name="windows">In the order Windows stacks them, the front one first.</param>
    /// <param name="area">Null to only bring new windows forward and leave their size alone.</param>
    /// <param name="launcherInFront">True when the launcher covers the store, for example after a click on its frame.</param>
    public IReadOnlyList<WindowStep> Arrange(IReadOnlyList<WindowFact> windows, Box? area, bool launcherInFront)
    {
        var steps = new List<WindowStep>();
        var mine = windows.Where(w => !w.Ours && (w.OfStore || !_before.Contains(w.Id))).ToList();
        foreach (var gone in _raised.Except(mine.Select(w => w.Id)).ToList()) { _raised.Remove(gone); _placed.Remove(gone); }
        // One that the user minimises later stays minimised.
        var shown = mine.Where(w => !w.Minimized || !_raised.Contains(w.Id)).ToList();
        Showing = shown.Count;
        Front = shown.Count > 0 ? shown[0].Id : 0;
        var fresh = false;
        foreach (var w in Enumerable.Reverse(shown)) // the front window is handled last, so it ends in front
        {
            var isNew = _raised.Add(w.Id);
            fresh |= isNew;
            var place = area is { } a ? Place(w, a) : null;
            var restore = w.Minimized && isNew || w.Maximized && area is not null;
            if (isNew || place is not null || restore) steps.Add(new(w.Id, place, restore, isNew));
        }
        if (launcherInFront && !fresh && shown.Count > 0) steps.Add(new(shown[0].Id, Raise: true));
        return steps;
    }

    Box? Place(WindowFact w, Box area)
    {
        var known = _placed.TryGetValue(w.Id, out var last) && last.Area == area;
        if (w.Maximized || w.Minimized || !known)
        {
            _placed[w.Id] = (area, false);
            if (w.Resizable && !w.Owned) return area;
            return w.Owned && area.Holds(w.Bounds) ? null : Middle(w.Bounds, area);
        }
        if (last.Settled) return null;
        // Second look: some windows say they can be resized and then keep their own size.
        _placed[w.Id] = (area, true);
        var middle = Middle(w.Bounds, area);
        return w.Bounds.Width < area.Width - 8 || w.Bounds.Height < area.Height - 8 ? middle == w.Bounds ? null : middle : null;
    }

    /// <summary>Centred. A window larger than the area keeps its top left corner in view.</summary>
    static Box Middle(Box b, Box area) => b with { X = area.X + Math.Max(0, (area.Width - b.Width) / 2), Y = area.Y + Math.Max(0, (area.Height - b.Height) / 2) };
}
