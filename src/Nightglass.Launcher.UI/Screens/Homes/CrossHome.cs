using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Library;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>
/// Categories from left to right and what is in them from top to bottom. Nothing like a cursor moves: the cross stays where
/// it is, and the signs slide through it.
/// </summary>
public sealed class CrossHome : HomePage
{
    const double X = 340, Y = 150, Step = 168, First = 268, Height0 = 78;
    readonly Canvas _signs = new();
    readonly Wheel _list;
    readonly List<Border> _heads = [];
    readonly Dictionary<int, int> _was = [];
    readonly (string Icon, string Name, Func<List<Button>> Fill)[] _kinds;
    int _kind = 2;

    public CrossHome(LauncherState state, Action selected) : base(state, selected)
    {
        _kinds =
        [
            ("settings", T("Settings"), Settings), ("newspaper", T("News"), News), ("gamepad-2", T("Games"), Titles), ("download", T("Downloads"), Loads), ("store", T("Stores"), Stores), ("power", T("Power"), Power)
        ];
        // The chosen entry lies just below the category. What was passed goes above it.
        _list = new(d => d == 0 ? (X - 38, First, 1.12, 1) : d > 0 ? (X - 38, First + 22 + d * Height0, .9, d > 4 ? 0 : .78 - d * .1) : (X - 38, Y - 108 + (d + 1) * Height0, .9, d < -2 ? 0 : .6));
        for (var i = 0; i < _kinds.Length; i++)
        {
            var index = i;
            var name = Ui.Text(_kinds[i].Name, "small"); name.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
            var head = new Border { Width = 160, Background = Brushes.Transparent, Child = Ui.Stack(6, new Icon(_kinds[i].Icon, 58) { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center }, name) };
            head.PointerPressed += (_, _) => Turn(index);
            _heads.Add(head); _signs.Children.Add(head);
            Canvas.SetTop(head, Y);
        }
        _list.Chose += i => { _was[_kind] = i; Told(); };
        Content = new Panel { Children = { _signs, _list }, ClipToBounds = true };
        Fill(); Slide(animate: false);
    }

    List<Button> Titles()
    {
        var all = Games(40).Select(g => Entry("", g.Title, Say(g), () => Play(g), g)).ToList();
        all.Add(all.Count == 0 ? Entry("store", T("Choose your stores"), T("Your games will appear here"), () => Go(Frame.Stores)) : Entry("library-big", T("All games"), T("{0} games", Total), () => Go(Frame.Library)));
        return all;
    }
    List<Button> Settings() => [.. SettingsScreen.Names().Select((g, i) => Entry(g.Icon, g.Name, null, () => { State.SettingsGroup = i; Go(Frame.Settings); }))];
    List<Button> News() => [Entry("newspaper", T("News"), T("What the makers of your games write"), () => Go(Frame.News))];
    List<Button> Loads() => [.. State.S.Downloads.Items.Take(12).Select(i => Entry("", i.Title, State.Say(i), () => Go(Frame.Downloads), State.S.Library.Games.FirstOrDefault(g => State.Download(g) == i))), Entry("download", T("Downloads"), null, () => Go(Frame.Downloads))];
    List<Button> Stores() => [.. State.S.Stores.Select(s => Entry("store", s.DisplayName, s.IsPresent(State.S.StoreHost) ? T("Installed") : null, () => Go(Frame.Stores)))];
    List<Button> Power() => [Entry("power", T("Power and Desktop Mode"), null, () => Host.Push(new PowerDialog(State, desktop: true)))];

    void Fill()
    {
        _list.Fill(_kinds[_kind].Fill(), _was.GetValueOrDefault(_kind));
        Note(_list.Item?.Tag as Game);
    }
    void Told() => Choose(_list.Item?.Tag as Game);

    void Turn(int to)
    {
        if (to < 0 || to >= _kinds.Length || to == _kind) return;
        _kind = to; Fill(); Slide(animate: true); _list.UpdateLayout(); _list.Take(); Told();
    }
    void Slide(bool animate)
    {
        for (var i = 0; i < _heads.Count; i++)
        {
            var h = _heads[i];
            if (!animate || Motion.Still) h.Transitions = null; else h.Transitions ??= [new DoubleTransition { Property = Canvas.LeftProperty, Duration = TimeSpan.FromMilliseconds(180), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }, new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(180) }];
            Canvas.SetLeft(h, X - 80 + (i - _kind) * Step);
            h.Opacity = i == _kind ? 1 : .55;
            ((StackPanel)h.Child!).Children[1].Opacity = i == _kind ? 1 : 0;
        }
    }

    public override void Rebuild()
    {
        var had = _list.IsKeyboardFocusWithin;
        var key = (_list.Item?.Tag as Game)?.Key;
        Fill();
        if (key is not null && _list.Items.ToList().FindIndex(b => (b.Tag as Game)?.Key == key) is >= 0 and var at && at != _list.Index) { _was[_kind] = at; Fill(); }
        if (had && IsShown) Dispatcher.UIThread.Post(_list.Take, DispatcherPriority.Loaded);
    }
    public override void Rise() { if (_kind != 2) Turn(2); else _list.Choose(0); }

    public override bool OnNav(Nav nav)
    {
        switch (nav)
        {
            case Nav.Up: _list.Step(-1); return true;
            case Nav.Down: _list.Step(1); return true;
            case Nav.Left: Turn(_kind - 1); return true;
            case Nav.Right: Turn(_kind + 1); return true;
            default: return base.OnNav(nav);
        }
    }
}
