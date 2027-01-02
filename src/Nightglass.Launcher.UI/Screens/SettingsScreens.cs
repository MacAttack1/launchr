using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Nightglass.Contracts;
using Nightglass.Core.Device;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Input;
using Nightglass.Core.Updates;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>Settings in groups. Moving through the rail shows each group at once; Right or A goes into it.</summary>
public sealed class SettingsScreen : Screen
{
    readonly LauncherState _state;
    readonly StackPanel _rail = Ui.Stack(2);
    readonly ScrollViewer _panel = new();
    int _group { get => _state.SettingsGroup; set => _state.SettingsGroup = value; }
    public SettingsScreen(LauncherState state) => _state = state;
    public override IReadOnlyList<(string, string)> Hints => [("A", T("Select")), ("B", _deep || _panel.IsKeyboardFocusWithin ? T("Back") : T("Home"))];

    (string Icon, string Name, Func<Control?[]> Rows)[] Groups => [
        ("palette", T("Appearance"), Appearance), ("monitor", T("Sound and screen"), SoundAndScreen), ("wifi", T("Connections"), Connections), ("gamepad-2", T("Games"), Games), ("info", T("System"), System)];

    /// <summary>The groups by name, for a menu that lists them itself.</summary>
    public static (string Icon, string Name)[] Names() => [.. new SettingsScreen(null!).Groups.Select(g => (g.Icon, g.Name))];
    public override void OnShown() { if (Content is null) { if (Sky.Current.Theme.Layout == Core.Themes.Arrangement.Blocks) BuildRing(); else Build(); } }

    void Build()
    {
        for (var i = 0; i < Groups.Length; i++)
        {
            var index = i;
            var b = Ui.Button(Ui.IconText(Groups[i].Icon, Groups[i].Name), () => { if (_group != index) { Open(index); _panel.UpdateLayout(); } SpatialFocus.Targets(_panel).FirstOrDefault()?.Focus(Avalonia.Input.NavigationMethod.Directional); });
            b.Padding = new(14, 8);
            b.GotFocus += (_, _) => { if (_group != index) Open(index); };
            _rail.Children.Add(b);
        }
        var rail = Ui.Glass(_rail, 10); if (Sky.Current.Theme.Layout is Core.Themes.Arrangement.Cross or Core.Themes.Arrangement.Shelf or Core.Themes.Arrangement.Strip or Core.Themes.Arrangement.Orb) rail.Classes.Clear(); rail.VerticalAlignment = VerticalAlignment.Top;
        var g = new Grid { ColumnDefinitions = new("290,*"), ColumnSpacing = 36, Margin = new(46, 8, 56, 0) };
        Grid.SetColumn(_panel, 1);
        g.Children.AddRange([rail, _panel]);
        Content = g;
        _panel.GotFocus += (_, _) => { var i = SpatialFocus.Targets(_panel).ToList().FindIndex(b => b.IsFocused); if (i >= 0) _row = i; };
        Open(_group);
    }

    void Open(int index)
    {
        _group = index;
        if (_ring is not null) { Turn(rows: true, _row); return; }
        for (var i = 0; i < _rail.Children.Count; i++) _rail.Children[i].Classes.Set("chosen", i == index);
        var rows = Ui.Stack(4, [Ui.Text(Groups[index].Name, "heading"), .. Groups[index].Rows()]);
        ((Control)rows.Children[0]).Margin = new(20, 0, 0, 12);
        rows.MaxWidth = 860; rows.HorizontalAlignment = HorizontalAlignment.Stretch; rows.Margin = new(0, 0, 0, 40);
        _panel.Content = rows;
    }
    /// <summary>Builds the rows again after a choice and returns to the same one.</summary>
    void Reopen()
    {
        var at = _row;
        Open(_group);
        if (_ring is not null) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (Host.Top is Frame or SettingsScreen && SpatialFocus.Targets(_panel).ToList() is { Count: > 0 } all) all[Math.Clamp(at, 0, all.Count - 1)].Focus(Avalonia.Input.NavigationMethod.Directional); });
    }
    int _row;
    public void OpenUpdates() { OnShown(); Open(4); Host.Push(new UpdatesScreen(_state)); }

    /// <summary>Returns to the rail first, and only then leaves the page.</summary>
    public override bool OnNav(Nav nav)
    {
        if (_ring is { } ring)
        {
            if (nav is Nav.Up or Nav.Down) { Step(nav == Nav.Down ? 1 : -1); return true; }
            ring.Wake();
            return nav is Nav.Left or Nav.Right && _choices[ring.Chosen] is not ValueRow { Adjust: not null };
        }
        // Up and down stay in the open group: at its end, the nearest control would be one in the rail.
        if (nav is Nav.Up or Nav.Down && _panel.IsKeyboardFocusWithin) { SpatialFocus.Move(_panel, nav); return true; }
        if (nav == Nav.Left && _panel.IsKeyboardFocusWithin && SpatialFocus.Targets(_panel).FirstOrDefault(b => b.IsFocused) is not ValueRow { Adjust: not null }) { return Back(); }
        return false;
    }
    public bool Back() { if (_ring is not null) { if (!_deep) return false; Turn(rows: false, _group); return true; } if (!_panel.IsKeyboardFocusWithin) return false; _rail.Children[_group].Focus(Avalonia.Input.NavigationMethod.Directional); return true; }

    // As a ring of glass blocks: first one block for each group, then one for each setting in it.
    BlockRing? _ring;
    bool _deep;
    readonly List<Button> _choices = [];
    readonly Panel _words = new() { Width = 440, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _where = Ui.Text("", "group"), _near = Ui.Text("", "quiet", "small");
    void BuildRing()
    {
        _ring = new() { Width = 600, Height = 560, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new(120, 0, 0, 0) };
        _where.Foreground = Ui.Brush("Signal"); _where.FontSize = 27; _where.Margin = new(0, 0, 0, 12);
        var signs = Ui.Stack(2, new Icon("arrow-up", 20), new Icon("arrow-down", 20)); signs.Opacity = .7; signs.VerticalAlignment = VerticalAlignment.Center;
        _near.Margin = new(0, 14, 0, 0);
        var side = Ui.Stack(0, _where, Ui.Line(20, _words, signs), _near); side.HorizontalAlignment = HorizontalAlignment.Left; side.VerticalAlignment = VerticalAlignment.Center; side.Margin = new(752, 0, 0, 0);
        var both = new Panel { Children = { _ring, side } };
        both.SizeChanged += (_, e) => { var x = e.NewSize.Width * .36 - 341; _ring.Margin = new(x, 0, 0, 0); side.Margin = new(x + 632, 0, 0, 0); }; // over the clock in the background
        Content = both;
        Turn(rows: false, _group);
    }
    void Turn(bool rows, int at)
    {
        _deep = rows;
        _choices.Clear();
        if (rows) _choices.AddRange(Groups[_group].Rows().OfType<Button>());
        else for (var i = 0; i < Groups.Length; i++) { var index = i; _choices.Add(Ui.Button(Ui.IconText(Groups[i].Icon, Groups[i].Name), () => { _row = 0; Open(index); })); }
        _words.Children.Clear();
        foreach (var b in _choices) { b.Classes.Add("bare"); b.Classes.Add("words"); foreach (var i in Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(b).OfType<Icon>()) i.IsVisible = false; /* the block shows it */ b.HorizontalAlignment = HorizontalAlignment.Stretch; _words.Children.Add(b); }
        _where.Text = rows ? Groups[_group].Name : T("System settings");
        at = Math.Clamp(at, 0, _choices.Count - 1);
        _ring!.Show(_choices.Select(b => Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(b).OfType<Icon>().FirstOrDefault()?.Sign ?? "settings"), at);
        Show(at);
    }
    void Step(int by) { _ring!.Turn(by); Show(_ring.Chosen); }
    void Show(int at)
    {
        if (_deep) _row = at; else _group = at;
        for (var i = 0; i < _choices.Count; i++) { _choices[i].IsVisible = i == at; _choices[i].Classes.Set("chosen", i == at); }
        _near.Text = $"{at + 1} / {_choices.Count}";
        _words.UpdateLayout();
        if (Host?.Top is Frame { Page: Frame.Settings } or SettingsScreen) _choices[at].Focus(Avalonia.Input.NavigationMethod.Directional);
    }

    AppSettings S => _state.S.Settings;
    static string OnOff(bool on) => on ? T("On") : T("Off");
    ValueRow Toggle(string icon, string label, Func<bool> get, Action<bool> set)
    {
        var row = new ValueRow(label, OnOff(get()), icon: icon);
        row.Click += (_, _) => { set(!get()); _state.S.SaveSettings(); row.Value = OnOff(get()); _state.Raise(); };
        return row;
    }
    static ValueRow Pick(string icon, string label, Func<string> value, Action click) { var row = new ValueRow(label, value(), icon: icon); row.Click += (_, _) => click(); return row; }

    Control?[] Appearance() =>
    [
        Pick("globe", T("Language"), () => L.Current.Name, () => Host.Push(new PickerDialog(T("Language"), L.All.Select(l => (l.Name, l == L.Current, (Action)(() => _state.UseLanguage(l.Code))))))),
        Pick("palette", T("Theme"), () => ThemesScreen.NameOf(Sky.Current.Theme), () => Host.Push(new ThemesScreen(_state))),
        Pick("image", T("Behind the games on Home"), () => _state.SceneOnHome ? T("The theme's background") : T("The game's picture"), () => { S.SceneOnHome = !_state.SceneOnHome; _state.S.SaveSettings(); Reopen(); }),
        Pick("search", T("Interface size"), () => $"{S.InterfaceScale:P0}", () => Host.Push(new PickerDialog(T("Interface size"), new[] { 0.85, 1, 1.15, 1.3 }.Select(v => ($"{v:P0}", Math.Abs(v - S.InterfaceScale) < .01, (Action)(() => { S.InterfaceScale = v; _state.S.SaveSettings(); Open(_group); _state.Tell(T("The new size is used the next time Gaming Mode starts.")); })))))),
        Toggle("activity", T("Reduce motion"), () => S.ReduceMotion, v => S.ReduceMotion = v),
    ];
    Control?[] SoundAndScreen() => [ControlRows.Volume(_state), ControlRows.Brightness(_state), ControlRows.Display(_state, Host), Toggle("bell", T("Interface sounds"), () => S.Sounds, v => Sounds.On = S.Sounds = v),
        MusicRows.Loudness(_state), Pick("music", T("Music for this theme"), () => MusicRows.Chosen(_state), () => MusicRows.Choose(_state, Host, () => Open(_group))),
        Pick("bell", T("Sounds for this theme"), () => _state.Packs.NameOf(Sky.Current.Theme) ?? Product.Name, () => MusicRows.ChooseSounds(_state, Host, () => Open(_group)))];
    Control?[] Connections() =>
    [
        ControlRows.Network(_state, RadioKind.WiFi, () => Host.Push(new WifiScreen(_state))),
        ControlRows.Network(_state, RadioKind.Bluetooth, () => Host.Push(new BluetoothScreen(_state)))
    ];
    Control?[] Games() =>
    [
        ControlRows.Overlay(_state, Host), ControlRows.Profile(_state, Host),
        Toggle("download", T("Download artwork and game news"), () => S.DownloadArtwork, v => S.DownloadArtwork = v),
        Ui.Button(Ui.IconText("refresh-cw", T("Look for games again")), async () => { await _state.RefreshAsync(); _state.Tell(T("{0} games found", _state.S.Library.Games.Count)); })
    ];
    Control?[] System() =>
    [
        Ui.Button(Ui.IconText("gamepad-2", T("Buttons")), () => Host.Push(new ButtonsScreen(_state))),
        Machine.Linux ? null : Ui.Button(Ui.IconText("rocket", T("Programs that start in Gaming Mode")), () => Host.Push(new StartupScreen(_state))),
        Machine.Linux ? null : Ui.Button(Ui.IconText("trash", T("Windows' extra apps")), () => Host.Push(new ExtrasScreen(_state))),
        Pick("refresh-cw", T("Updates"), () => UpdatesPanel.Short(_state), () => Host.Push(new UpdatesScreen(_state))),
        Ui.Button(Ui.IconText("info", T("System information")), () => Host.Push(new SystemInfoScreen(_state))),
        Ui.Button(Ui.IconText("rotate-ccw", T("Run setup again")), () => Host.Push(new SetupScreen(_state, 0))),
        Ui.Button(Ui.IconText("power", T("Power and Desktop Mode")), () => Host.Push(new PowerDialog(_state, desktop: true)))
    ];
}

public sealed class UpdatesScreen : Screen
{
    public UpdatesScreen(LauncherState state)
    {
        var p = Ui.Stack(18, Ui.Text(T("Updates"), "heading"), new UpdatesPanel(state));
        p.Margin = new(56, 40); p.Width = 860; p.HorizontalAlignment = HorizontalAlignment.Left;
        Content = new ScrollViewer { Content = p };
    }
}

/// <summary>Shows what the update service is doing. The service works by itself; this only reads its status.</summary>
public sealed class UpdatesPanel : UserControl
{
    /// <summary>For a row in the settings.</summary>
    public static string Short(LauncherState st) => st.S.Updates.Status is { State: UpdateState.Ready } s ? T("Version {0} is ready", s.Version) : Product.Version.ToString();
    readonly LauncherState _state;
    readonly TextBlock _headline = Ui.Text("", "group"), _detail = Ui.Paragraph("", 760), _notes = Ui.Paragraph("", 760);
    readonly Button _restart;
    readonly Avalonia.Threading.DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    DateTimeOffset _asked;

    public UpdatesPanel(LauncherState state)
    {
        _state = state;
        var updates = state.S.Updates;
        var auto = new ValueRow(T("Update automatically"), updates.Automatic ? T("On") : T("Off"), icon: "download");
        auto.Click += (_, _) =>
        {
            try { updates.Automatic = !updates.Automatic; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { state.S.Log("Update switch: " + e.Message); state.Tell(Words.NotAllowed); }
            auto.Value = updates.Automatic ? T("On") : T("Off");
        };
        _restart = Ui.Button(Ui.IconText("rotate-ccw", T("Restart and update")), () => _state.Send(new PowerRequest(PowerAction.Restart)), "solid");
        _restart.HorizontalAlignment = HorizontalAlignment.Left;
        var check = Ui.Button(Ui.IconText("refresh-cw", T("Check now")), () =>
        {
            try { updates.RequestCheck(); _asked = DateTimeOffset.Now; Show(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { state.S.Log("Update check: " + e.Message); state.Tell(Words.NotAllowed); }
        });
        var text = Ui.Glass(Ui.Stack(10, _headline, _detail, _notes, _restart), 20); text.Margin = new(0, 0, 0, 12); _headline.Margin = default;
        Content = Ui.Stack(4, text, check, auto);
        _timer.Tick += (_, _) => Show();
        AttachedToVisualTree += (_, _) => { Show(); _timer.Start(); };
        DetachedFromVisualTree += (_, _) => _timer.Stop();
    }

    void Show()
    {
        var s = _state.S.Updates.Status;
        var version = Product.Version.ToString();
        var waiting = DateTimeOffset.Now - _asked < TimeSpan.FromSeconds(12) && s.State is not (UpdateState.Ready or UpdateState.Downloading) && !(s.Checked > _asked);
        _headline.Text = waiting ? T("Checking for updates") : s.State switch
        {
            UpdateState.Ready => T("Version {0} is ready", s.Version), UpdateState.Downloading => T("Downloading version {0}, {1:P0}", s.Version, s.Progress), UpdateState.Checking => T("Checking for updates"),
            UpdateState.Failed => T("The last check did not work"), UpdateState.UpToDate => T("You have the latest version"), UpdateState.Unavailable => T("No updates are published yet"), _ => T("Not checked yet")
        };
        var last = s.Checked is { } c ? " " + T("Last checked {0}.", c.LocalDateTime.ToString("g")) : "";
        _detail.Text = s.State switch
        {
            UpdateState.Ready => T("It is installed when the device restarts. Shutting down is not enough."),
            UpdateState.Failed => (s.Message switch { "offline" => T("The update server could not be reached."), "damaged" => T("The download was damaged and has been thrown away."), _ => T("The details are in the watchdog log.") }) + last,
            _ => T("This is version {0}.", version) + last
        };
        _notes.Text = s.State is UpdateState.Ready or UpdateState.UpToDate ? s.Notes : null; _notes.IsVisible = _notes.Text is { Length: > 0 };
        _restart.IsVisible = s.State == UpdateState.Ready;
    }
}

public sealed class PowerDialog : Screen
{
    public override bool IsDialog => true;
    /// <summary>Does it at once, or asks first when a game could lose something.</summary>
    public static void Ask(LauncherState state, ScreenHost host, string title, PowerAction action, string verb, Action close)
    {
        void Go() { close(); state.Send(new PowerRequest(action)); }
        if (state.Running is { } r && action != PowerAction.Sleep) host.Push(new ConfirmDialog(title, T("{0} is running. Anything you have not saved in it will be lost.", r.Title), (verb, Go, true), (T("Cancel"), null, false)));
        else Go();
    }
    public PowerDialog(LauncherState state, bool desktop = false)
    {
        void Ask(string title, PowerAction action, string verb) => PowerDialog.Ask(state, Host, title, action, verb, () => Host.Pop());
        static Button Item(string icon, string text, Action go) { var b = Ui.Button(Ui.IconText(icon, text), go, "solid"); b.HorizontalContentAlignment = HorizontalAlignment.Left; return b; }
        Content = Ui.Stack(10, Ui.Text(T("Power"), "heading"),
            desktop ? Item("monitor", T("Go to Desktop Mode"), () => { Host.Pop(); state.Send(new SwitchModeRequest(OperatingMode.Desktop)); }) : null,
            Item("moon", T("Sleep"), () => Ask(T("Sleep?"), PowerAction.Sleep, T("Sleep"))),
            Item("rotate-ccw", T("Restart"), () => Ask(T("Restart?"), PowerAction.Restart, T("Restart"))),
            Item("power", T("Shut down"), () => Ask(T("Shut down?"), PowerAction.ShutDown, T("Shut down"))),
            Machine.Linux ? null : Item("log-out", T("Sign out"), () => Ask(T("Sign out?"), PowerAction.SignOut, T("Sign out"))),
            Machine.Linux ? null : Item("wrench", T("Restart to Windows recovery"), () => Ask(T("Restart to recovery?"), PowerAction.RestartToRecovery, T("Restart"))));
        MinWidth = 420;
    }
}

public sealed class SystemInfoScreen : Screen
{
    readonly TextBlock _live = Ui.Text("");
    readonly Avalonia.Threading.DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    public SystemInfoScreen(LauncherState state)
    {
        var rows = Ui.Stack(14);
        rows.Children.Add(Ui.Paragraph(T("Reading device details")));
        var p = Ui.Stack(20, Ui.Text(T("System information"), "heading"), _live, Ui.Glass(rows, 24), Ui.Line(12, Ui.Button(T("Done"), () => Host.Pop(), "solid"), Ui.Button(Ui.IconText("download", T("Save a report")), () => Save(state), "solid")),
            Ui.Paragraph(Words.Report, 760));
        p.Margin = new(56, 40); p.HorizontalAlignment = HorizontalAlignment.Left; p.MinWidth = 640; p.MaxWidth = 900;
        Content = p;
        _timer.Tick += (_, _) => _live.Text = PerformanceText(state);
        AttachedToVisualTree += async (_, _) =>
        {
            _live.Text = PerformanceText(state); _timer.Start();
            var d = await Task.Run(state.S.System.Describe);
            rows.Children.Clear();
            foreach (var (k, v) in new[] { (T("Device"), d.Model), (T("Processor"), d.Processor), (T("Graphics"), d.Graphics), (T("Memory"), d.Memory), (T("Storage"), d.Storage), (Machine.Linux ? T("System") : "Windows", d.Windows), (Product.Name, Product.Version.ToString()) })
            {
                var g = new Grid { ColumnDefinitions = new("160,*") };
                var value = Ui.Text(v); value.TextWrapping = Avalonia.Media.TextWrapping.Wrap; Grid.SetColumn(value, 1);
                g.Children.AddRange([Ui.Text(k, "quiet"), value]);
                rows.Children.Add(g);
            }
        };
        DetachedFromVisualTree += (_, _) => _timer.Stop();
    }
    bool _saving;
    async void Save(LauncherState state)
    {
        if (_saving) return;
        _saving = true; state.Tell(T("Writing the report"));
        try { var file = await state.S.System.SaveReportAsync(state.ShareFolders()[0].Path); Host.Push(new ConfirmDialog(T("The report is saved"), T("{0} is in Downloads.", Path.GetFileName(file)), (T("Done"), null, false))); }
        catch (Exception e) { state.S.Log("Report: " + e); state.Tell(T("The report could not be saved.")); }
        finally { _saving = false; }
    }
    public static string PerformanceText(LauncherState st)
    {
        var s = st.S.System.Sample();
        var parts = new List<string> { $"CPU {s.CpuPercent:0}%" };
        if (s.GpuPercent is { } g) parts.Add($"GPU {g:0}%");
        parts.Add(T("Memory {0:0.0} of {1:0} GB", s.MemoryUsedGb, s.MemoryTotalGb));
        if (st.S.System.Battery is { } b) parts.Add(T("Battery {0}%", b.Percent));
        return string.Join("    ", parts);
    }
}

public sealed class StartupScreen : Screen
{
    public StartupScreen(LauncherState state)
    {
        var s = state.S.Settings;
        var list = Ui.Stack(4);
        foreach (var app in state.S.System.StartupApps)
        {
            var row = new ValueRow(app.Name, s.GamingStartupApps.Contains(app.Name) ? T("Starts") : T("Off"));
            row.Click += (_, _) => { if (!s.GamingStartupApps.Remove(app.Name)) s.GamingStartupApps.Add(app.Name); state.S.SaveSettings(); row.Value = s.GamingStartupApps.Contains(app.Name) ? T("Starts") : T("Off"); };
            list.Children.Add(row);
        }
        if (list.Children.Count == 0) list.Children.Add(Ui.Paragraph(T("No programs are set to start with Windows.")));
        list.Children.Add(Ui.Button(T("Done"), () => Host.Pop(), "solid"));
        var p = Ui.Stack(14, Ui.Text(T("Programs that start in Gaming Mode"), "heading"), Ui.Paragraph(T("Windows starts these with the desktop. Turn on the ones your device needs for its own buttons or fans, and leave the rest off to save memory. Changes apply at the next start.")), new ScrollViewer { Content = list, MaxHeight = 460 });
        p.Margin = new(56, 40); p.MaxWidth = 860; p.HorizontalAlignment = HorizontalAlignment.Left;
        Content = p;
    }
}

/// <summary>Takes away what Windows brings along and a gaming device does not need, and shows the way back.</summary>
public sealed class ExtrasScreen : Screen
{
    readonly LauncherState _state;
    readonly StackPanel _rows = Ui.Stack(8);
    bool _working;
    public ExtrasScreen(LauncherState state)
    {
        _state = state;
        var p = Ui.Stack(18, Ui.Text(T("Windows' extra apps"), "heading"), Ui.Paragraph(T("Windows 11 brings apps that a gaming device does not need. Some of them work in the background and use memory. The Microsoft Store, Xbox, Edge, OneDrive, Photos, drivers and your maker's programs always stay."), 800), _rows);
        p.Margin = new(56, 40); p.MaxWidth = 860; p.HorizontalAlignment = HorizontalAlignment.Left;
        Content = new ScrollViewer { Content = p };
        AttachedToVisualTree += (_, _) => Load();
    }
    async void Load()
    {
        _rows.Children.Clear(); _rows.Children.Add(Ui.Paragraph(T("Looking for apps")));
        var found = await _state.S.Installer.ExtrasAsync();
        _rows.Children.Clear();
        if (found.Installed.Count > 0) _rows.Children.Add(Ui.Glass(Ui.Paragraph(string.Join(", ", found.Installed.Select(a => a.Title)), 760), 20));
        else _rows.Children.Add(Ui.Paragraph(T("None of these apps are on this device.")));
        if (found.Installed.Count > 0 || !found.Tuned)
            _rows.Children.Add(Ui.Button(Ui.IconText("trash", found.Installed.Count > 0 ? T("Remove these {0} apps", found.Installed.Count) : T("Keep them from coming back")), () => Host.Push(new ConfirmDialog(T("Remove Windows' extra apps?"),
                T("Data that is only in these apps is lost, such as a mail account in Outlook. LAUNCHR also turns off widgets, Copilot, Recall, suggestions and Edge in the background. You can put the settings back here and get the apps from the Microsoft Store again. Windows asks for your permission, and it takes a few minutes."),
                (T("Remove"), () => Change(false), true), (T("Cancel"), null, false))), "solid"));
        if (found.Tuned) _rows.Children.Add(Ui.Button(Ui.IconText("rotate-ccw", T("Put the settings back")), () => Change(true), "solid"));
        if (found.Removed.Count > 0)
        {
            _rows.Children.Add(Ui.Text(T("Removed. Choose one to get it from the Microsoft Store again."), "quiet"));
            foreach (var a in found.Removed.Where(a => a.StorePage is not null)) { var row = new ValueRow(a.Title, T("Open the Store"), icon: "store"); row.Click += (_, _) => Fetch(a); _rows.Children.Add(row); }
        }
        _rows.Children.Add(Ui.Button(T("Done"), () => Host.Pop(), "solid"));
        Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (Host?.Top == this) SpatialFocus.Targets(_rows).FirstOrDefault()?.Focus(Avalonia.Input.NavigationMethod.Directional); });
    }
    void Fetch(Core.Setup.WindowsExtra app)
    {
        var page = new LaunchSpec(LaunchKind.Uri, app.StorePage!);
        if (_state.Store("xbox") is { } store) _state.Visit(store, page); else _state.S.StoreWindows.Start(page);
    }
    async void Change(bool back)
    {
        if (_working) return;
        _working = true;
        _rows.Children.Clear(); _rows.Children.Add(Ui.Paragraph(back ? T("Putting the settings back") : T("Removing the apps. This takes a few minutes, and you can go on using LAUNCHR.")));
        var result = await _state.S.Installer.ChangeExtrasAsync(back);
        _working = false;
        _state.Tell(result switch { StoreInstallResult.Done => back ? T("The settings are back as they were.") : T("The extra apps are removed."), StoreInstallResult.Declined => T("Nothing was changed."), _ => T("Some apps could not be removed. The setup log says why.") });
        if (Avalonia.VisualTree.VisualExtensions.IsAttachedToVisualTree(this)) Load();
    }
}

public sealed class ButtonsScreen : Screen
{
    readonly LauncherState _state;
    readonly StackPanel _rows = Ui.Stack(4);
    readonly TextBlock _status = Ui.Paragraph(T("Choose an action, then press the button you want for it. This works with buttons on the device itself, controllers and keyboards."));
    SystemAction? _learning;
    BindingSet _set;
    static (SystemAction Action, string Name)[] Actions =>
    [
        (SystemAction.MainMenu, T("Open main menu")), (SystemAction.QuickMenu, T("Open quick menu")), (SystemAction.Screenshot, T("Take a screenshot")), (SystemAction.ToggleMode, T("Switch between Gaming and Desktop Mode")), (SystemAction.GamingMode, T("Go to Gaming Mode")), (SystemAction.DesktopMode, T("Go to Desktop Mode")),
        (SystemAction.Home, T("Go to Home")), (SystemAction.Settings, T("Open settings")), (SystemAction.PerformanceOverlay, T("Performance overlay")), (SystemAction.SystemInfo, T("System information")), (SystemAction.PowerMenu, T("Power menu"))
    ];

    /// <summary>What the buttons of this device do, one line for each button.</summary>
    public static IReadOnlyList<(string Keys, string Does)> Overview(LauncherState state)
    {
        var all = BindingSet.Load(state.S.Paths.Bindings).Bindings;
        var own = state.S.System.ExtraButtons.Select(b => b.Button).ToHashSet();
        // The menu buttons of the device itself, or those of a controller where it has none. Keys only matter on the keyboard.
        return [.. all.Where(b => b.Action != SystemAction.PressKey && !b.Buttons.Any(k => k.StartsWith("key:", StringComparison.Ordinal)) && (own.Count > 0 ? b.Buttons.Any(own.Contains) : !b.Buttons.Any(k => k is KnownPads.LegionL || k == KnownPads.LegionR && !Machine.Linux || k is KnownPads.BackLeft or KnownPads.BackRight)))
            .GroupBy(Describe).Select(g => (g.Key, string.Join(", ", g.Select(b => Actions.FirstOrDefault(a => a.Action == b.Action).Name)))).Take(6)];
    }

    public ButtonsScreen(LauncherState state)
    {
        _state = state;
        _set = BindingSet.Load(state.S.Paths.Bindings);
        var p = Ui.Stack(14, Ui.Text(T("Buttons"), "heading"), _status, new ScrollViewer { Content = _rows, MaxHeight = 540 });
        p.Margin = new(56, 36); p.MaxWidth = 900; p.HorizontalAlignment = HorizontalAlignment.Left;
        Content = p;
        AttachedToVisualTree += (_, _) => state.S.Session.Received += OnMessage;
        DetachedFromVisualTree += (_, _) => state.S.Session.Received -= OnMessage;
        Build();
    }

    // Linux hears of some of these buttons only as a short press, however long they are held.
    bool CanBeHeld(string button) => Machine.Linux ? button is KnownPads.Guide or KnownPads.LegionL : button is KnownPads.LegionL or KnownPads.LegionR;

    void Build()
    {
        _rows.Children.Clear();
        // The device's own buttons first, by the names that are printed on them.
        foreach (var (button, name) in _state.S.System.ExtraButtons)
            foreach (var press in CanBeHeld(button) ? new[] { PressKind.Tap, PressKind.Hold } : [PressKind.Tap])
            {
                var now = _set.Bindings.FirstOrDefault(b => b.Press == press && b.Buttons is [var only] && only == button);
                string Say(Binding? b) => b is null ? T("Nothing") : b.Action == SystemAction.PressKey ? T("Key {0}", KeyName(b.Key)) : Actions.FirstOrDefault(a => a.Action == b.Action).Name;
                var row = new ValueRow(press == PressKind.Hold ? $"{name}, {T("hold")}" : name, Say(now), icon: "gamepad-2");
                void Give(Binding? b) { _set.Bindings.RemoveAll(x => x.Press == press && x.Buttons is [var only] && only == button); if (b is not null) _set.Bindings.Add(b); Save(); }
                row.Click += (_, _) => Host.Push(new PickerDialog(name,
                [
                    .. Actions.Select(a => (a.Name, now?.Action == a.Action, (Action)(() => Give(new(a.Action, [button], press))))),
                    .. press == PressKind.Tap ? new[] { (Words.KeyForGames, now?.Action == SystemAction.PressKey, (Action)(() => Host.Push(new PickerDialog(name, Keys.Select(k => (KeyName(k), now?.Key == k, (Action)(() => Give(new(SystemAction.PressKey, [button], Key: k))))))))) } : [],
                    (T("Nothing"), now is null, () => Give(null))
                ]));
                _rows.Children.Add(row);
            }
        if (_rows.Children.Count > 0) _rows.Children.Add(Ui.Text(T("All actions"), "group"));
        foreach (var (action, name) in Actions)
        {
            var all = _set.Bindings.Where(b => b.Action == action).Select(Describe).ToList();
            var row = new ValueRow(name, all.Count == 0 ? T("Not set") : string.Join(" / ", all.Take(2)) + (all.Count > 2 ? $"  +{all.Count - 2}" : ""));
            row.Click += (_, _) => Host.Push(new PickerDialog(name,
            [
                (T("Add a button, short press"), false, () => Learn(action, PressKind.Tap)), (T("Add a button, long press"), false, () => Learn(action, PressKind.Hold)),
                (T("Remove its buttons"), false, () => { _set.Bindings.RemoveAll(b => b.Action == action && !IsEmergency(b)); Save(); })
            ]));
            _rows.Children.Add(row);
        }
        _rows.Children.Add(Ui.Button(T("Restore the original buttons"), () => { _set = BindingSet.Default(); Save(); }));
    }

    // F13 and F14 are on no keyboard, so only what the user ties to them reacts.
    static readonly string[] Keys = ["7C", "7D", "7E", "7F", "0D", "1B", "20", "09", "10", "11", "12", "45", "46", "47", "49", "4D", "51", "52", "31", "32", "33", "34", "21", "22", "74", "78"];
    static string KeyName(string? key) => key switch
    {
        "0D" => "Enter", "1B" => "Esc", "20" => T("Space"), "09" => "Tab", "10" => "Shift", "11" => "Ctrl", "12" => "Alt", "21" => "Page Up", "22" => "Page Down",
        { Length: 2 } when Convert.ToInt32(key, 16) is var k => k is >= 0x70 and <= 0x87 ? $"F{k - 0x6F}" : ((char)k).ToString(), _ => "?"
    };

    // The keyboard route out of Gaming Mode always stays.
    static bool IsEmergency(Binding b) => b is { Action: SystemAction.ToggleMode, Buttons.Length: 4 } && b.Buttons.All(k => k.StartsWith("key:", StringComparison.Ordinal));

    public static bool UsedByGames(string id) => id is "pad:a" or "pad:b" or "pad:x" or "pad:y" or "pad:up" or "pad:down" or "pad:left" or "pad:right" or "pad:lb" or "pad:rb" or "pad:lt" or "pad:rt";
    PressKind _press;
    void Learn(SystemAction action, PressKind press) { (_learning, _press) = (action, press); _status.Text = T("Press the button now. Waiting 8 seconds."); _state.Send(new LearnButtonRequest()); }

    void OnMessage(SessionMessage m) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        if (m is not ButtonLearned l || _learning is not { } action) return;
        _learning = null;
        if (l.ButtonId is null) { _status.Text = T("No button was seen. If this button belongs to the device maker's own app, turn that app on under Programs that start in Gaming Mode, or change the button there first."); return; }
        if (_press == PressKind.Tap && UsedByGames(l.ButtonId)) { _status.Text = T("Games use that button. Choose another, or set it as a long press."); return; }
        _set.Bindings.RemoveAll(b => b.Buttons is [var only] && only == l.ButtonId && b.Press == _press);
        _set.Bindings.Add(new(action, [l.ButtonId], _press));
        _status.Text = T("{0} is set.", l.DisplayName);
        Save();
    });

    void Save() { JsonStore.Save(_state.S.Paths.Bindings, _set); _state.Send(new ReloadBindingsRequest()); Build(); }

    public static string Describe(Binding b)
    {
        static string One(string id) => id switch
        {
            "pad:guide" => "Guide", KnownPads.LegionL => "Legion L", KnownPads.LegionR => KnownPads.QuickName, "pad:start" => "Menu", "pad:back" => "View", "key:11" => "Ctrl", "key:12" => "Alt", "key:10" => "Shift",
            _ when id.StartsWith("pad:", StringComparison.Ordinal) => id[4..].ToUpperInvariant(), _ when id.StartsWith("hid:", StringComparison.Ordinal) => T("Device button"),
            _ => Convert.ToInt32(id[4..], 16) is var k && k is >= 0x30 and <= 0x5A ? ((char)k).ToString() : k is >= 0x70 and <= 0x87 ? $"F{k - 0x6F}" : $"Key {id[4..]}"
        };
        return (b.Press == PressKind.Hold ? T("Hold") + " " : "") + string.Join(" + ", b.Buttons.Select(One));
    }
}
