using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nightglass.Contracts;
using Nightglass.Core.Stores;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>
/// Installs stores and opens them to sign in. Signing in always happens in the store's own program, so LAUNCHR never
/// sees a password. Used by the Stores page and by setup.
/// </summary>
public sealed class StoresPanel : UserControl
{
    static readonly Dictionary<string, (string Letter, string Colour)> Plates = new()
    {
        ["steam"] = ("S", "#1B3A5C"), ["epic"] = ("E", "#3A3A40"), ["gog"] = ("G", "#6B2F9C"), ["xbox"] = ("X", "#157A2D"), ["ubisoft"] = ("U", "#1A5FC4"), ["ea"] = ("EA", "#C22B3E"),
        ["battlenet"] = ("B", "#0E6FA8"), ["amazon"] = ("A", "#B85F13"), ["itch"] = ("i", "#C9364F"), ["rockstar"] = ("R", "#C08B12"),
    };
    readonly LauncherState _state;
    readonly WrapPanel _tiles = new();
    readonly TextBlock _status = Ui.Paragraph("", 700);
    readonly Button _install;
    readonly HashSet<string> _chosen = [];
    readonly double _tileWidth;
    readonly bool _compact;
    bool _busy;

    /// <param name="compact">For setup, where the button to install must stay in view below ten stores.</param>
    public StoresPanel(LauncherState state, double tileWidth, bool compact = false)
    {
        (_state, _tileWidth, _compact) = (state, tileWidth, compact);
        _install = Ui.Button("", Install, "solid");
        _install.HorizontalAlignment = HorizontalAlignment.Left;
        Content = compact ? Ui.Stack(12, _status, _tiles, _install) : Ui.Stack(14, _tiles, _install, _status);
        AttachedToVisualTree += (_, _) => { state.Changed += OnChanged; Build(); };
        DetachedFromVisualTree += (_, _) => state.Changed -= OnChanged;
    }
    public static Border Plate(IStoreProvider store, double size)
    {
        var (letter, colour) = Plates.GetValueOrDefault(store.Id, (store.DisplayName[..1], "#44506E"));
        return new Border { Width = size, Height = size, CornerRadius = Sky.Round(14), Background = new SolidColorBrush(Color.Parse(colour)), BorderBrush = Ui.Brush("Edge"), BorderThickness = new(1.2),
            Child = new TextBlock { Text = letter, FontSize = 24, FontWeight = FontWeight.ExtraBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
    }
    void OnChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(Build);

    void Build()
    {
        var focused = _tiles.Children.OfType<Button>().FirstOrDefault(b => b.IsFocused)?.Tag as string;
        _tiles.Children.Clear();
        foreach (var store in _state.S.Stores)
        {
            var present = store.IsPresent(_state.S.StoreHost);
            var games = _state.S.Library.Games.Count(g => g.Sources.Any(s => s.StoreId == store.Id));
            var account = _state.S.Account(store.Id);
            var opens = present || store.Id == "xbox" || account is not null; // the Xbox app comes with Windows, and some stores need no program
            var canInstall = !Core.Infrastructure.Machine.Linux && StorePackages.Winget.ContainsKey(store.Id); // Linux brings Steam along
            if (present && account is null) _chosen.Remove(store.Id);
            var chosen = _chosen.Contains(store.Id);
            var text = chosen ? T("Will be installed") : account is { SignedIn: false } ? T("Sign in to download") : opens ? games > 0 ? games == 1 ? T("1 game") : T("{0} games", games) : account is not null ? T("Signed in") : T("Open to sign in") : canInstall ? T("Not installed") : T("Install it in Desktop Mode");
            var plate = Plate(store, _compact ? 42 : 52);
            var names = Ui.Stack(1, Ui.Text(store.DisplayName, "strong"), Ui.Text(text, "quiet", "small")); names.VerticalAlignment = VerticalAlignment.Center;
            var tile = Ui.Button(Ui.Split(Ui.Line(14, plate, names), new Icon(chosen ? "check" : account is { SignedIn: false } ? "log-in" : opens ? "arrow-right" : canInstall ? "plus" : "monitor")), () =>
            {
                if (chosen) { _chosen.Remove(store.Id); Build(); }
                else if (account is { SignedIn: true }) Options(store, account, present && store.OpenClient(_state.S.StoreHost) is not null, canInstall);
                else if (account is not null) _state.SignIn(store);
                else if (opens) _state.OpenStore(store);
                else if (!canInstall) _state.Tell(T("Install it in Desktop Mode"));
                else { if (!_chosen.Remove(store.Id)) _chosen.Add(store.Id); Build(); }
            }, "solid");
            tile.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            tile.Width = _tileWidth; tile.Margin = new(0, 0, 14, _compact ? 8 : 14); tile.Padding = new(14, _compact ? 6 : 12); tile.Tag = store.Id; tile.IsEnabled = !_busy;
            _tiles.Children.Add(tile);
            if (focused == store.Id) Avalonia.Threading.Dispatcher.UIThread.Post(() => tile.Focus(Avalonia.Input.NavigationMethod.Directional), Avalonia.Threading.DispatcherPriority.Loaded);
        }
        _install.IsVisible = _chosen.Count > 0 || _busy;
        _install.IsEnabled = !_busy;
        _install.Content = Ui.IconText("download", _busy ? T("Installing") : _chosen.Count == 1 ? T("Install 1 store") : T("Install {0} stores", _chosen.Count));
        if (!_busy && _status.Text is null or "") _status.Text = T("Pick the stores you use. You sign in inside each store itself, so your passwords stay there.");
        if (_chosen.Count > 0 && !_busy) _status.Text = T("Windows will ask for permission once. Answer with touch, a mouse or a keyboard. By installing you accept each store's terms.");
    }

    void Options(IStoreProvider store, Core.Downloads.IStoreAccount account, bool present, bool canInstall)
    {
        if ((TopLevel.GetTopLevel(this) as MainWindow)?.Host is not { } host) return;
        var choices = new List<(string, bool, Action)> { (T("Look for new games"), false, async () => { _state.Tell(T("Reading your {0} library", store.DisplayName)); await _state.ReadLibraryAsync(store, null); }) };
        if (present) choices.Add((T("Open the {0} program", store.DisplayName), false, () => _state.OpenStore(store)));
        else if (canInstall) choices.Add((T("Install the {0} program too", store.DisplayName), false, () => { _chosen.Add(store.Id); Build(); }));
        choices.Add((T("Sign out"), false, async () =>
        {
            try { await Task.Run(account.SignOutAsync); _state.Tell(T("Signed out of {0}. Installed games stay.", store.DisplayName)); } catch (Exception e) { _state.S.Log("Sign out: " + e); _state.Tell(T("Something went wrong. The details are in the log.")); }
            await _state.RefreshAsync();
        }));
        host.Push(new PickerDialog(store.DisplayName, choices));
    }

    async void Install()
    {
        if (!_state.S.System.Online) { _status.Text = T("Connect to the internet first."); return; }
        _busy = true;
        _status.Text = T("This can take several minutes. Stores appear here as they finish.");
        var wanted = _chosen.ToList();
        Build();
        StoreInstallResult result;
        try { result = await _state.S.Installer.InstallAsync(wanted); }
        catch (Exception e) { _state.S.Log("Store install: " + e); result = StoreInstallResult.SomeFailed; }
        _busy = false;
        if (result != StoreInstallResult.Declined) _chosen.Clear();
        await _state.RefreshAsync();
        Build();
        _status.Text = result switch
        {
            StoreInstallResult.Done => T("Done. Open each store once to sign in."),
            StoreInstallResult.Declined => T("Nothing was installed, because Windows did not get permission."),
            StoreInstallResult.NotReady => T("Windows' package manager is not ready yet. It arrives with the first Microsoft Store updates, usually within an hour. Try again later, or install the store in Desktop Mode."),
            _ => T("Not every store could be installed. Try again, or install the missing ones in Desktop Mode.")
        };
        (_tiles.Children.OfType<Button>().FirstOrDefault(b => wanted.Contains(b.Tag as string ?? "")) ?? _tiles.Children.OfType<Button>().FirstOrDefault())?.Focus(Avalonia.Input.NavigationMethod.Directional);
    }
}

public sealed class StoresScreen : Screen
{
    public StoresScreen(LauncherState state)
    {
        var p = Ui.Stack(18, Ui.Text(T("Stores"), "heading"), new StoresPanel(state, 370));
        p.Margin = new(56, 12, 40, 40);
        Content = new ScrollViewer { Content = p };
    }
    public override IReadOnlyList<(string, string)> Hints => [("A", T("Select")), ("B", T("Home"))];
}
