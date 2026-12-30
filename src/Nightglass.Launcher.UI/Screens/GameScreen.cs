using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nightglass.Core.Library;
using Nightglass.Core.Performance;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

public sealed class GameScreen : Screen
{
    readonly LauncherState _state;
    readonly string _key;
    public GameScreen(LauncherState state, Game game) { (_state, _key) = (state, game.Key); Build(); }

    // Records are shared objects, but the entry itself is replaced on every refresh.
    Game? Current => _state.S.Library.Games.FirstOrDefault(g => g.Key == _key);

    void Change(Action<GameRecord> change) { _state.S.Library.Update(_key, change); _state.Raise(); Refocus(); }
    void Refocus()
    {
        var index = SpatialFocus.Targets(this).ToList().FindIndex(b => b.IsFocused);
        Build();
        Avalonia.Threading.Dispatcher.UIThread.Post(() => { var all = SpatialFocus.Targets(this).ToList(); if (all.Count > 0) all[Math.Clamp(index, 0, all.Count - 1)].Focus(Avalonia.Input.NavigationMethod.Directional); }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    public override void OnShown() { if (Current is { } g) _state.ShowBehind(g, View.Full); }

    void Build()
    {
        if (Current is not { } g) { Content = Ui.Paragraph(T("This game is no longer installed.")); return; }
        var r = g.Record;
        var play = Ui.Button(Ui.IconText("play", T("Play")), () => _state.Play(g), "play");
        play.HorizontalAlignment = HorizontalAlignment.Left; play.MinWidth = 230; play.HorizontalContentAlignment = HorizontalAlignment.Center;
        play.Background = new SolidColorBrush(_accent ?? NightScene.For(g.Key).Glow);
        Tint(g, play);

        var rows = Ui.Stack(2);
        rows.Children.Add(Row("star", T("Favourite"), r.Favorite ? T("Yes") : T("No"), () => Change(x => x.Favorite = !x.Favorite)));
        if (g.Sources.Count > 1)
            rows.Children.Add(Row("store", T("Start from"), _state.StoreName(g.Preferred.StoreId), () => Host.Push(new PickerDialog(T("Start from"), g.Sources.DistinctBy(s => s.StoreId).Select(s => (_state.StoreName(s.StoreId), s == g.Preferred, (Action)(() => Change(x => x.PreferredStore = s.StoreId))))))));
        rows.Children.Add(Row("gauge", T("Performance"), Enum.TryParse<PerformanceProfile>(r.PerformanceProfile, out var p) ? p.Name() : T("Same as system"), () => Host.Push(new PickerDialog(T("Performance"),
            Enum.GetValues<PerformanceProfile>().Select(v => (v.Name(), r.PerformanceProfile == v.ToString(), (Action)(() => Change(x => x.PerformanceProfile = v.ToString())))).Prepend((T("Same as system"), r.PerformanceProfile is null, () => Change(x => x.PerformanceProfile = null)))))));
        if (g.AcceptsArguments)
            rows.Children.Add(Row("wrench", T("Launch options"), r.LaunchArguments == "" ? T("None") : r.LaunchArguments, () => Host.Push(new TextDialog(T("Launch options"), r.LaunchArguments, t => Change(x => x.LaunchArguments = t.Trim()), doneLabel: T("Save")))));
        rows.Children.Add(Row("folder", T("Collections"), r.Collections.Count == 0 ? T("None") : string.Join(", ", r.Collections), () => PickCollections(g)));
        rows.Children.Add(Row("eye-off", T("Hidden from Home"), r.Hidden ? T("Yes") : T("No"), () => Change(x => x.Hidden = !x.Hidden)));
        if (g.Sources.FirstOrDefault(s => s.StoreId == "manual") is { } manual)
            rows.Children.Add(Ui.Button(Ui.IconText("trash", T("Remove from library")), () => Host.Push(new ConfirmDialog(T("Remove {0}?", g.Title), T("The game's own files stay on this device."), (T("Remove"), () => { _state.S.Library.RemoveManual(manual.GameId); _state.Raise(); Host.Pop(); }, true), (T("Cancel"), null, false))), "danger"));

        var title = Ui.Text(g.Title, "title"); title.MaxLines = 2; title.FontSize = g.Title.Length > 26 ? 52 : 68; title.LineHeight = title.FontSize * 1.08;
        var chips = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var (icon, text) in HomeScreen.Facts(_state, g).Concat(g.Preferred.ControllerSupport is { } c ? [("gamepad-2", T("Controller: {0}", c))] : [])) { var chip = HomeScreen.Chip(icon, text); chip.Margin = new(0, 0, 10, 10); chips.Children.Add(chip); }
        var about = g.Description is { } d ? Ui.Paragraph(d, 600) : null;
        if (about is not null) { about.MaxLines = 4; about.LineHeight = 28; about.Foreground = Ui.Brush("Canvas"); }
        var main = Ui.Stack(18, title, chips, about, play, Ui.Glass(rows, 10));
        main.Width = 640; main.HorizontalAlignment = HorizontalAlignment.Left; main.Margin = new(56, 56, 0, 40);
        var cover = Ui.Glass(new Cover(g, _state.Art, 270, 405), 10); cover.HorizontalAlignment = HorizontalAlignment.Right; cover.VerticalAlignment = VerticalAlignment.Center; cover.Margin = new(0, 0, 90, 0);
        Content = new Panel { Children = { cover, new ScrollViewer { Content = main } } };
    }

    Color? _accent;
    async void Tint(Game g, Button play)
    {
        _accent ??= await _state.Art.AccentAsync(g);
        play.Background = new SolidColorBrush(_accent.Value);
    }

    static ValueRow Row(string icon, string label, string value, Action click) { var row = new ValueRow(label, value, icon: icon); row.Click += (_, _) => click(); return row; }

    void PickCollections(Game g)
    {
        var all = _state.S.Library.Games.SelectMany(x => x.Record.Collections).Distinct().Order().ToList();
        var options = all.Select(c => (g.Record.Collections.Contains(c) ? T("Remove from {0}", c) : T("Add to {0}", c), false, (Action)(() => Change(x => { if (!x.Collections.Remove(c)) x.Collections.Add(c); }))));
        Host.Push(new PickerDialog(T("Collections"), options.Append((T("New collection"), false, () => Host.Push(new TextDialog(T("Name the collection"), "", t => { if (t.Trim() is { Length: > 0 } n) Change(x => { if (!x.Collections.Contains(n)) x.Collections.Add(n); }); }, doneLabel: T("Create")))))));
    }
}
