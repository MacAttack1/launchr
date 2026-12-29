using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Vela.Core.Library;
using Vela.Core.Performance;
using Vela.Launcher.UI.Controls;
namespace Vela.Launcher.UI.Screens;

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

    void Build()
    {
        if (Current is not { } g) { Content = Ui.Paragraph("This game is no longer installed."); return; }
        var r = g.Record;
        var rows = Ui.Stack(4, Ui.Button("Play", () => _state.Play(g), "solid"));
        rows.Children.Add(Row("Favourite", r.Favorite ? "Yes" : "No", () => Change(x => x.Favorite = !x.Favorite)));
        if (g.Sources.Count > 1)
            rows.Children.Add(Row("Start from", _state.StoreName(g.Preferred.StoreId), () => Host.Push(new PickerDialog("Start from", g.Sources.DistinctBy(s => s.StoreId).Select(s => (_state.StoreName(s.StoreId), s == g.Preferred, (Action)(() => Change(x => x.PreferredStore = s.StoreId))))))));
        rows.Children.Add(Row("Performance profile", Enum.TryParse<PerformanceProfile>(r.PerformanceProfile, out var p) ? p.Name() : "Same as system", () => Host.Push(new PickerDialog("Performance profile",
            Enum.GetValues<PerformanceProfile>().Select(v => (v.Name(), r.PerformanceProfile == v.ToString(), (Action)(() => Change(x => x.PerformanceProfile = v.ToString())))).Prepend(("Same as system", r.PerformanceProfile is null, () => Change(x => x.PerformanceProfile = null)))))));
        if (g.AcceptsArguments)
            rows.Children.Add(Row("Launch options", r.LaunchArguments == "" ? "None" : r.LaunchArguments, () => Host.Push(new TextDialog("Launch options", r.LaunchArguments, t => Change(x => x.LaunchArguments = t.Trim()), doneLabel: "Save"))));
        rows.Children.Add(Row("Collections", r.Collections.Count == 0 ? "None" : string.Join(", ", r.Collections), () => PickCollections(g)));
        rows.Children.Add(Row("Hidden from Home", r.Hidden ? "Yes" : "No", () => Change(x => x.Hidden = !x.Hidden)));
        if (g.Sources.FirstOrDefault(s => s.StoreId == "manual") is { } manual)
            rows.Children.Add(Ui.Button("Remove from library", () => Host.Push(new ConfirmDialog($"Remove {g.Title}?", "The game's own files stay on this device.", ("Remove", () => { _state.S.Library.RemoveManual(manual.GameId); _state.Raise(); Host.Pop(); }, true), ("Cancel", null, false))), "danger"));

        var facts = Ui.Stack(4, Ui.Text(_state.StoreName(g.Preferred.StoreId)), LauncherState.Played(g) is { Length: > 0 } t ? Ui.Text(t, "quiet") : null, Ui.Text(LauncherState.Last(g, DateTimeOffset.Now), "quiet"), LauncherState.State(g) is { Length: > 0 } s ? Ui.Text(s) : null,
            g.Preferred.ControllerSupport is { } c ? Ui.Text("Controller: " + c, "quiet") : null);
        var side = Ui.Stack(18, new Cover(g, _state.Art, 260, 390), facts);
        var title = Ui.Text(g.Title, "title"); title.FontSize = 48; title.LineHeight = 57; title.MaxLines = 2;
        var main = Ui.Stack(16, title, g.Description is { } d ? Ui.Paragraph(d) : null, rows);
        ((Control?)main.Children.OfType<TextBlock>().Skip(1).FirstOrDefault())?.SetValue(TextBlock.MaxLinesProperty, 4);
        var grid = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 48, Margin = new(56, 24, 56, 0) };
        var scroll = new ScrollViewer { Content = main };
        Grid.SetColumn(scroll, 1);
        grid.Children.AddRange([side, scroll]);
        Content = grid;
    }

    static ValueRow Row(string label, string value, Action click) { var row = new ValueRow(label, value); row.Click += (_, _) => click(); return row; }

    void PickCollections(Game g)
    {
        var all = _state.S.Library.Games.SelectMany(x => x.Record.Collections).Distinct().Order().ToList();
        var options = all.Select(c => (g.Record.Collections.Contains(c) ? $"Remove from {c}" : $"Add to {c}", false, (Action)(() => Change(x => { if (!x.Collections.Remove(c)) x.Collections.Add(c); }))));
        Host.Push(new PickerDialog("Collections", options.Append(("New collection", false, () => Host.Push(new TextDialog("Name the collection", "", t => { if (t.Trim() is { Length: > 0 } n) Change(x => { if (!x.Collections.Contains(n)) x.Collections.Add(n); }); }, doneLabel: "Create"))))));
    }
}
