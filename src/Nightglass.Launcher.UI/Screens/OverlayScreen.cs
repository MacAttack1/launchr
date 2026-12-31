using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Nightglass.Core.Performance;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>Everything about the performance overlay on one page. The overlay itself changes along while it is on.</summary>
public sealed class OverlayScreen : Screen
{
    readonly LauncherState _state;
    readonly double? _width;
    readonly StackPanel _rows = Ui.Stack(4);
    readonly TextBlock _status = Ui.Paragraph("", 760);
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly Dictionary<HudItem, ValueRow> _items = [];
    ValueRow? _driver;
    bool _installing;

    /// <param name="width">For the narrow quick menu. Null for a full page.</param>
    public OverlayScreen(LauncherState state, double? width = null)
    {
        (_state, _width) = (state, width);
        var p = Ui.Stack(12, Ui.Text(T("Performance overlay"), "heading"), _status, _rows);
        p.Margin = width is null ? new(56, 24, 56, 40) : new(28); p.Width = width ?? 860; p.HorizontalAlignment = HorizontalAlignment.Left;
        _status.Margin = new(0, 0, 0, 4);
        Content = new ScrollViewer { Content = p };
        _timer.Tick += (_, _) => Show();
        AttachedToVisualTree += (_, _) => { Show(); _timer.Start(); };
        DetachedFromVisualTree += (_, _) => _timer.Stop();
        Build();
    }

    Core.Infrastructure.AppSettings S => _state.S.Settings;

    void Build()
    {
        var at = SpatialFocus.Targets(_rows).ToList().FindIndex(b => b.IsFocused);
        if (at < 0) at = _last;
        _rows.Children.Clear(); _items.Clear(); _driver = null;
        void Row(string icon, string label, string value, Action click) { var r = new ValueRow(label, value, icon: icon); r.Click += (_, _) => { _last = SpatialFocus.Targets(_rows).ToList().IndexOf(r); click(); }; _rows.Children.Add(r); }
        void Pick<V>(string icon, string label, V now, params (string Name, V Value)[] all) where V : notnull =>
            Row(icon, label, all.FirstOrDefault(o => o.Value.Equals(now)).Name ?? T("Own choice"), () => Host.Push(new PickerDialog(label, all.Select(o => (o.Name, o.Value.Equals(now), (Action)(() => { _set[label](o.Value); Save(); }))))));

        Row("activity", T("Show the overlay"), S.ShowPerformanceOverlay ? T("On") : T("Off"), () => { S.ShowPerformanceOverlay ^= true; Save(); });
        if (File.Exists(Overlay.File)) Row("palette", T("Settings from"), Overlay.UsesFile(S) ? T("My MangoHud.conf") : Core.Infrastructure.Product.Name, () => { S.OverlayLevel = Overlay.UsesFile(S) ? 3 : Overlay.OwnFile; Save(); });
        if (!Overlay.UsesFile(S))
        {
            Row("library-big", T("Layout"), Overlay.Horizontal(S) ? T("Horizontal") : T("Vertical"), () => { S.OverlayHorizontal = !Overlay.Horizontal(S); Save(); });
            _set[T("Place")] = v => S.OverlayPlace = (HudPlace)v; _set[T("Size")] = v => S.OverlayScale = (double)v; _set[T("Background")] = v => S.OverlayOpacity = (double)v;
            _set[T("Set of items")] = v => { S.OverlayHorizontal = Overlay.Horizontal(S); S.OverlayItems = [.. HudConfig.Preset((int)v).Items]; };
            Pick("monitor", T("Place"), S.OverlayPlace, [.. Overlay.Places.Select(p => (Overlay.NameOf(p), p))]);
            Pick("search", T("Size"), S.OverlayScale, ("75%", 0.75), ("100%", 1.0), ("125%", 1.25), ("150%", 1.5));
            Pick("image", T("Background"), S.OverlayOpacity, (T("None"), 0.0), (T("Light"), 0.3), (T("Medium"), 0.5), (T("Dark"), 0.8));
            Pick("star", T("Set of items"), Overlay.PresetOf(S) ?? 0, [.. Overlay.Presets.Select(l => (Overlay.NameOf(l), l))]);
        }
        _driver = new ValueRow(T("Processor temperature"), "", icon: "gauge"); _driver.Click += (_, _) => { _last = SpatialFocus.Targets(_rows).ToList().IndexOf(_driver!); Driver(); };
        if (Core.Infrastructure.Machine.Linux) _driver = null; else _rows.Children.Add(_driver);
        if (!Overlay.UsesFile(S))
        {
            var title = Ui.Text(T("What it shows"), "group"); title.Margin = new(20, 18, 0, 6);
            _rows.Children.Add(title);
            var grid = new Avalonia.Controls.Primitives.UniformGrid { Columns = _width is null ? 2 : 1 };
            foreach (var item in Enum.GetValues<HudItem>())
            {
                var row = new ValueRow(Overlay.NameOf(item), "") { Margin = new(0, 0, 8, 2) };
                row.Click += (_, _) =>
                {
                    _last = SpatialFocus.Targets(_rows).ToList().IndexOf(row);
                    var chosen = Overlay.Items(S).ToHashSet();
                    if (!chosen.Remove(item)) chosen.Add(item);
                    S.OverlayHorizontal = Overlay.Horizontal(S); S.OverlayItems = [.. chosen.Order()];
                    Save();
                };
                _items[item] = row; grid.Children.Add(row);
            }
            _rows.Children.Add(grid);
        }
        Show();
        if (at >= 0) Dispatcher.UIThread.Post(() => { if (Host?.Top == this && SpatialFocus.Targets(_rows).ToList() is { Count: > 0 } all) all[Math.Clamp(at, 0, all.Count - 1)].Focus(Avalonia.Input.NavigationMethod.Directional); });
    }
    int _last = -1;
    readonly Dictionary<string, Action<object>> _set = [];

    void Save() { _state.S.SaveSettings(); _state.Raise(); Build(); }

    void Show()
    {
        var on = S.ShowPerformanceOverlay;
        _status.Text = !on ? Core.Infrastructure.Machine.Linux ? T("Shows how a game runs, over the game.") : T("Shows how a game runs, over the game. Games in exclusive full screen cover it.") : _state.S.Frames?.State switch
        {
            FeedState.Ready => Core.Infrastructure.Machine.Linux ? T("Everything works.") : T("Everything works. Games in exclusive full screen cover the overlay, so choose borderless there."),
            FeedState.NoCounter => Core.Infrastructure.Machine.Linux ? T("This device's graphics do not report a frame rate, so that part stays empty.") : T("The frame counter did not start. The watchdog log says why."),
            FeedState.NoService => T("LAUNCHR's service does not answer, so there is no frame rate of games. Restart the device."),
            _ => T("Connecting to the frame counter")
        };
        var (measured, sensors) = (_state.Measured, _state.Sensors);
        if (_driver is { } d)
        {
            d.IsVisible = on; // the sensors are read only while the overlay is on
            d.Value = _installing ? T("Installing") : !on ? "" : measured?.CpuCelsius is { } c ? $"{c:0} °C" : sensors is { Driver: false } ? T("Needs a driver") : T("Not reported");
        }
        if (_items.Count == 0) return;
        var chosen = Overlay.Items(S);
        foreach (var (item, row) in _items) row.Value = !chosen.Contains(item) ? T("Off") : on && measured is { } m && Missing(item, m) ? T("Not reported") : T("On");
    }
    bool Missing(HudItem i, Core.Device.PerformanceSample m) => i switch
    {
        HudItem.Gpu => m.GpuPercent is null, HudItem.GpuTemperature => m.GpuCelsius is null, HudItem.GpuWatts => m.GpuWatts is null, HudItem.GpuFan => m.GpuFanRpm is null, HudItem.CpuTemperature => m.CpuCelsius is null && m.DeviceCelsius is null,
        HudItem.CpuWatts => m.CpuWatts is null, HudItem.CpuClock => m.CpuMhz is null, HudItem.Vram => m.VramUsedGb is null, HudItem.Battery or HudItem.BatteryDetails => _state.S.System.Battery is null, _ => false
    };

    /// <summary>The processor's own sensor can only be read by a driver. That is the user's decision, so it is explained first.</summary>
    void Driver()
    {
        if (_installing) return;
        var there = _state.Sensors is { Driver: true };
        async void Go(bool remove)
        {
            _installing = true; Show();
            var result = await _state.S.Installer.SensorDriverAsync(remove);
            _installing = false; Show();
            _state.Tell(result switch
            {
                StoreInstallResult.Done => remove ? T("The driver was removed.") : T("The driver is installed. The temperature appears in a few seconds."), StoreInstallResult.Declined => T("Nothing was changed."),
                StoreInstallResult.NotReady => T("Windows' package manager is not ready yet. Try again later."), _ => T("That did not work. The setup log says why.")
            });
        }
        Host.Push(there
            ? new ConfirmDialog(T("Remove the temperature driver?"), T("PawnIO is installed. Fan control programs may use it too."), (T("Keep"), null, false), (T("Remove"), () => Go(true), true))
            : new ConfirmDialog(T("Install the temperature driver?"), T("Only a driver can read the processor's own temperature sensor on Windows. LAUNCHR uses PawnIO, a signed open source driver that fan control programs use as well. It runs deep in Windows, and an anti-cheat program could object to it. Windows asks for your permission. You can remove it here at any time."),
                (T("Install"), () => Go(false), false), (T("Not now"), null, false)));
    }
}
