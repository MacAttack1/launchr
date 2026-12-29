using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Vela.Contracts;
using Vela.Core.Device;
using Vela.Core.Infrastructure;
using Vela.Core.Input;
using Vela.Launcher.UI.Controls;
namespace Vela.Launcher.UI.Screens;

public sealed class SettingsScreen : Screen
{
    readonly LauncherState _state;
    public SettingsScreen(LauncherState state) => _state = state;
    public override void OnShown() { if (Content is null) Build(); }

    void Build()
    {
        var s = _state.S.Settings;
        ValueRow Toggle(string label, Func<bool> get, Action<bool> set)
        {
            var row = new ValueRow(label, get() ? "On" : "Off");
            row.Click += (_, _) => { set(!get()); _state.S.SaveSettings(); row.Value = get() ? "On" : "Off"; _state.Raise(); };
            return row;
        }
        var scale = new ValueRow("Interface size", $"{s.InterfaceScale:P0}");
        scale.Click += (_, _) => Host.Push(new PickerDialog("Interface size", new[] { 0.85, 1, 1.15, 1.3 }.Select(v => ($"{v:P0}", Math.Abs(v - s.InterfaceScale) < .01, (Action)(() => { s.InterfaceScale = v; _state.S.SaveSettings(); scale.Value = $"{v:P0}"; _state.Tell("The new size is used the next time Gaming Mode starts."); })))));

        var left = Ui.Stack(4,
            Ui.Text("Sound and screen", "group"), ControlRows.Volume(_state), ControlRows.Brightness(_state), ControlRows.Display(_state, Host), scale,
            Toggle("Reduce motion", () => s.ReduceMotion, v => s.ReduceMotion = v),
            Ui.Text("Connections", "group"), ControlRows.Radio(_state, RadioKind.WiFi), Ui.Button("Wi-Fi networks", () => Host.Push(new WifiScreen(_state))),
            ControlRows.Radio(_state, RadioKind.Bluetooth), Ui.Button("Bluetooth devices", () => Host.Push(new BluetoothScreen(_state))));
        var right = Ui.Stack(4,
            Ui.Text("Performance", "group"), ControlRows.Profile(_state, Host), Toggle("Performance overlay", () => s.ShowPerformanceOverlay, v => s.ShowPerformanceOverlay = v),
            Ui.Text("Library", "group"), Ui.Button("Look for games again", async () => { await _state.RefreshAsync(); _state.Tell($"{_state.S.Library.Games.Count} games found"); }), Toggle("Download missing artwork", () => s.DownloadArtwork, v => s.DownloadArtwork = v),
            Ui.Text("Device", "group"), Ui.Button("Buttons", () => Host.Push(new ButtonsScreen(_state))), Ui.Button("Programs that start in Gaming Mode", () => Host.Push(new StartupScreen(_state))),
            Ui.Button("System information", () => Host.Push(new SystemInfoScreen(_state))), Ui.Button("Desktop Mode", () => _state.Send(new SwitchModeRequest(OperatingMode.Desktop))), Ui.Button("Power", () => Host.Push(new PowerDialog(_state))));
        var g = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 56, Margin = new(56, 0, 56, 40) };
        Grid.SetColumn(right, 1);
        g.Children.AddRange([left, right]);
        Content = new ScrollViewer { Content = g };
    }
}

public sealed class PowerDialog : Screen
{
    public override bool IsDialog => true;
    public PowerDialog(LauncherState state)
    {
        void Ask(string title, PowerAction action, string verb)
        {
            void Go() { Host.Pop(); state.Send(new PowerRequest(action)); }
            if (state.Running is { } r && action != PowerAction.Sleep) Host.Push(new ConfirmDialog(title, $"{r.Title} is running. Anything you have not saved in it will be lost.", (verb, Go, true), ("Cancel", null, false)));
            else Go();
        }
        Content = Ui.Stack(8, Ui.Text("Power", "heading"),
            Ui.Button("Sleep", () => Ask("Sleep?", PowerAction.Sleep, "Sleep"), "solid"),
            Ui.Button("Restart", () => Ask("Restart?", PowerAction.Restart, "Restart"), "solid"),
            Ui.Button("Shut down", () => Ask("Shut down?", PowerAction.ShutDown, "Shut down"), "solid"),
            Ui.Button("Sign out", () => Ask("Sign out?", PowerAction.SignOut, "Sign out"), "solid"),
            Ui.Button("Restart to Windows recovery", () => Ask("Restart to recovery?", PowerAction.RestartToRecovery, "Restart"), "solid"));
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
        rows.Children.Add(Ui.Paragraph("Reading device details"));
        var p = Ui.Stack(20, Ui.Text("System information", "heading"), _live, rows, Ui.Button("Done", () => Host.Pop(), "solid"));
        p.Margin = new(56, 24); p.HorizontalAlignment = HorizontalAlignment.Left; p.MinWidth = 640; p.MaxWidth = 900;
        Content = p;
        _timer.Tick += (_, _) => _live.Text = PerformanceText(state);
        AttachedToVisualTree += async (_, _) =>
        {
            _live.Text = PerformanceText(state); _timer.Start();
            var d = await Task.Run(state.S.System.Describe);
            rows.Children.Clear();
            foreach (var (k, v) in new[] { ("Device", d.Model), ("Processor", d.Processor), ("Graphics", d.Graphics), ("Memory", d.Memory), ("Storage", d.Storage), ("Windows", d.Windows), ("Vela", typeof(SystemInfoScreen).Assembly.GetName().Version!.ToString(3)) })
            {
                var g = new Grid { ColumnDefinitions = new("160,*") };
                var value = Ui.Text(v); value.TextWrapping = Avalonia.Media.TextWrapping.Wrap; Grid.SetColumn(value, 1);
                g.Children.AddRange([Ui.Text(k, "quiet"), value]);
                rows.Children.Add(g);
            }
        };
        DetachedFromVisualTree += (_, _) => _timer.Stop();
    }
    public static string PerformanceText(LauncherState st)
    {
        var s = st.S.System.Sample();
        var parts = new List<string> { $"CPU {s.CpuPercent:0}%" };
        if (s.GpuPercent is { } g) parts.Add($"GPU {g:0}%");
        parts.Add($"Memory {s.MemoryUsedGb:0.0} of {s.MemoryTotalGb:0} GB");
        if (st.S.System.Battery is { } b) parts.Add($"Battery {b.Percent}%");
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
            var row = new ValueRow(app.Name, s.GamingStartupApps.Contains(app.Name) ? "Starts" : "Off");
            row.Click += (_, _) => { if (!s.GamingStartupApps.Remove(app.Name)) s.GamingStartupApps.Add(app.Name); state.S.SaveSettings(); row.Value = s.GamingStartupApps.Contains(app.Name) ? "Starts" : "Off"; };
            list.Children.Add(row);
        }
        if (list.Children.Count == 0) list.Children.Add(Ui.Paragraph("No programs are set to start with Windows."));
        list.Children.Add(Ui.Button("Done", () => Host.Pop(), "solid"));
        var p = Ui.Stack(14, Ui.Text("Programs that start in Gaming Mode", "heading"), Ui.Paragraph("Windows starts these with the desktop. Turn on the ones your device needs for its own buttons or fans, and leave the rest off to save memory. Changes apply at the next start."), new ScrollViewer { Content = list, MaxHeight = 460 });
        p.Margin = new(56, 24); p.MaxWidth = 860; p.HorizontalAlignment = HorizontalAlignment.Left;
        Content = p;
    }
}

public sealed class ButtonsScreen : Screen
{
    readonly LauncherState _state;
    readonly StackPanel _rows = Ui.Stack(4);
    readonly TextBlock _status = Ui.Paragraph("Choose an action, then press the button you want for it. This works with buttons on the device itself, controllers and keyboards.");
    SystemAction? _learning;
    BindingSet _set;
    static readonly (SystemAction Action, string Name)[] Actions =
    [
        (SystemAction.QuickMenu, "Open quick menu"), (SystemAction.ToggleMode, "Switch between Gaming and Desktop Mode"), (SystemAction.GamingMode, "Go to Gaming Mode"), (SystemAction.DesktopMode, "Go to Desktop Mode"),
        (SystemAction.Home, "Go to Home"), (SystemAction.Settings, "Open settings"), (SystemAction.PerformanceOverlay, "Performance overlay"), (SystemAction.SystemInfo, "System information"), (SystemAction.PowerMenu, "Power menu")
    ];

    public ButtonsScreen(LauncherState state)
    {
        _state = state;
        _set = JsonStore.Load(state.S.Paths.Bindings, BindingSet.Default);
        var p = Ui.Stack(14, Ui.Text("Buttons", "heading"), _status, new ScrollViewer { Content = _rows, MaxHeight = 510 });
        p.Margin = new(56, 16); p.MaxWidth = 900; p.HorizontalAlignment = HorizontalAlignment.Left;
        Content = p;
        AttachedToVisualTree += (_, _) => state.S.Session.Received += OnMessage;
        DetachedFromVisualTree += (_, _) => state.S.Session.Received -= OnMessage;
        Build();
    }

    void Build()
    {
        _rows.Children.Clear();
        foreach (var (action, name) in Actions)
        {
            var all = _set.Bindings.Where(b => b.Action == action).Select(Describe).ToList();
            var row = new ValueRow(name, all.Count == 0 ? "Not set" : string.Join("  or  ", all.Take(2)) + (all.Count > 2 ? $"  and {all.Count - 2} more" : ""));
            row.Click += (_, _) => Host.Push(new PickerDialog(name,
            [
                ("Add a button, short press", false, () => Learn(action, PressKind.Tap)), ("Add a button, long press", false, () => Learn(action, PressKind.Hold)),
                ("Remove its buttons", false, () => { _set.Bindings.RemoveAll(b => b.Action == action && !IsEmergency(b)); Save(); })
            ]));
            _rows.Children.Add(row);
        }
        _rows.Children.Add(Ui.Button("Restore the original buttons", () => { _set = BindingSet.Default(); Save(); }));
    }

    // The keyboard route out of Gaming Mode always stays.
    static bool IsEmergency(Binding b) => b is { Action: SystemAction.ToggleMode, Buttons.Length: 4 } && b.Buttons.All(k => k.StartsWith("key:", StringComparison.Ordinal));

    PressKind _press;
    void Learn(SystemAction action, PressKind press) { (_learning, _press) = (action, press); _status.Text = "Press the button now. Waiting 8 seconds."; _state.Send(new LearnButtonRequest()); }

    void OnMessage(SessionMessage m) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        if (m is not ButtonLearned l || _learning is not { } action) return;
        _learning = null;
        if (l.ButtonId is null) { _status.Text = "No button was seen. If this button belongs to the device maker's own app, turn that app on under Programs that start in Gaming Mode, or change the button there first."; return; }
        if (l.ButtonId is "pad:a" or "pad:b" or "pad:x" or "pad:y" or "pad:up" or "pad:down" or "pad:left" or "pad:right" && _press == PressKind.Tap) { _status.Text = "Games use that button. Choose another, or set it as a long press."; return; }
        _set.Bindings.RemoveAll(b => b.Buttons is [var only] && only == l.ButtonId && b.Press == _press);
        _set.Bindings.Add(new(action, [l.ButtonId], _press));
        _status.Text = $"{l.DisplayName} is set.";
        Save();
    });

    void Save() { JsonStore.Save(_state.S.Paths.Bindings, _set); _state.Send(new ReloadBindingsRequest()); Build(); }

    static string Describe(Binding b)
    {
        static string One(string id) => id switch
        {
            "pad:guide" => "Guide", "pad:start" => "Menu", "pad:back" => "View", "key:11" => "Ctrl", "key:12" => "Alt", "key:10" => "Shift",
            _ when id.StartsWith("pad:", StringComparison.Ordinal) => id[4..].ToUpperInvariant(), _ when id.StartsWith("hid:", StringComparison.Ordinal) => "Device button",
            _ => Convert.ToInt32(id[4..], 16) is var k && k is >= 0x30 and <= 0x5A ? ((char)k).ToString() : k is >= 0x70 and <= 0x87 ? $"F{k - 0x6F}" : $"Key {id[4..]}"
        };
        return (b.Press == PressKind.Hold ? "Hold " : "") + string.Join(" + ", b.Buttons.Select(One));
    }
}
