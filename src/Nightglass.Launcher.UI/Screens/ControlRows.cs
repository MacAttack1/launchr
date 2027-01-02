using Avalonia.Controls;
using Avalonia.Threading;
using Nightglass.Contracts;
using Nightglass.Core.Device;
using Nightglass.Core.Performance;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <summary>Device controls used by both the quick menu and settings. A control the device lacks is left out.</summary>
public static class ControlRows
{
    public static ValueRow? Volume(LauncherState st)
    {
        var sys = st.S.System;
        if (sys.Volume is not { } v) return null;
        string Label() => sys.Muted ? T("Muted") : $"{sys.Volume ?? 0}%";
        ValueRow row = null!;
        void Show() { row.Percent = sys.Volume ?? 0; row.Value = Label(); }
        row = new ValueRow(T("Volume"), Label(), bar: true, icon: "volume-2") { Percent = v, Adjust = d => { if (sys.Muted) sys.Muted = false; sys.Volume = Math.Clamp((int)row.Percent + d, 0, 100); Show(); } };
        row.Click += (_, _) => { sys.Muted = !sys.Muted; Show(); };
        row.Refresh = Show;
        return row;
    }

    public static ValueRow? Brightness(LauncherState st)
    {
        if (st.S.System.Brightness is not { } v) return null;
        ValueRow row = null!;
        row = new ValueRow(T("Brightness"), $"{v}%", bar: true, icon: "sun") { Percent = v, Adjust = d => { var n = Math.Clamp((int)row.Percent + d, 5, 100); st.S.System.Brightness = n; row.Percent = n; row.Value = $"{n}%"; } };
        return row;
    }

    /// <summary>Appears once Windows confirms that the radio exists.</summary>
    public static ValueRow Radio(LauncherState st, RadioKind kind)
    {
        var row = new ValueRow(kind == RadioKind.WiFi ? T("Wi-Fi") : T("Bluetooth"), "", icon: kind == RadioKind.WiFi ? "wifi" : "bluetooth") { IsVisible = false };
        bool? on = null;
        void Show() => Dispatcher.UIThread.Post(() => { row.IsVisible = on is not null; row.Value = on == true ? T("On") : T("Off"); });
        async void Load() { on = await st.S.System.GetRadioAsync(kind); Show(); }
        row.Click += async (_, _) =>
        {
            if (on is not { } now) return;
            if (await st.S.System.SetRadioAsync(kind, !now)) on = !now; else st.Tell(T("Windows did not allow that change."));
            Show();
        };
        Load();
        return row;
    }

    public static ValueRow Profile(LauncherState st, ScreenHost host)
    {
        var sys = st.S.System;
        string Name() => sys.ActiveProfile is { } now ? NameOf(sys, now) : T("Windows default");
        var row = new ValueRow(T("Power profile"), Name(), icon: "gauge");
        row.Click += (_, _) => host.Push(new PickerDialog(T("Power profile"), Profiles(sys).Select(p => (NameOf(sys, p), p == sys.ActiveProfile, (Action)(() => Use(st, p, () => row.Value = Name()))))
            .Append((T("Windows default"), sys.ActiveProfile is null, () => Use(st, null, () => row.Value = Name())))));
        return row;
    }

    /// <summary>The device's own modes where it has them, otherwise LAUNCHR's profiles.</summary>
    public static IReadOnlyList<PerformanceProfile> Profiles(ISystemControls sys) => sys.HasDeviceModes ? DevicePower.Profiles : Enum.GetValues<PerformanceProfile>();
    static string Plain(ISystemControls sys, PerformanceProfile p) => sys.HasDeviceModes && p == PerformanceProfile.BatterySaver ? T("Quiet") : p.Name();
    public static string NameOf(ISystemControls sys, PerformanceProfile p) => Plain(sys, p) + (sys.Watts(p) is { } w ? $", {w} W" : "");

    /// <summary>Changes the profile without holding up the interface: the device takes a moment to answer.</summary>
    /// <param name="p">Null for the settings from before LAUNCHR.</param>
    public static async void Use(LauncherState st, PerformanceProfile? p, Action show)
    {
        bool ok;
        try { ok = await Task.Run(() => p is { } wanted ? st.S.System.ApplyProfile(wanted) : st.S.System.RestoreOriginalPower()); }
        catch (Exception e) { st.S.Log("Power profile: " + e); ok = false; }
        if (!ok) st.Tell(st.S.System.HasDeviceModes ? T("The device did not accept this power profile.") : T("Windows did not accept every setting in this profile."));
        if (!st.KeepForGame(p)) { st.S.Settings.Profile = p; st.S.SaveSettings(); }
        show();
    }

    /// <summary>The profiles side by side, one press each.</summary>
    public static Control PowerModes(LauncherState st, ScreenHost host, bool flat = false)
    {
        var sys = st.S.System;
        var place = new ContentControl { HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        void Build()
        {
            if (!sys.HasDeviceModes) { var row = Profile(st, host); if (flat) { row.Padding = new(22, 12); row.CornerRadius = default; } place.Content = flat ? row : Ui.Glass(row, 6); return; }
            var all = DevicePower.Profiles;
            var g = new Grid { ColumnDefinitions = new(string.Join(',', all.Select(_ => "*"))), ColumnSpacing = 4 };
            var marks = new List<Action>();
            for (var i = 0; i < all.Count; i++)
            {
                var p = all[i];
                var name = Ui.Text(Plain(sys, p), "small"); var watts = Ui.Text(sys.Watts(p) is { } w ? $"{w} W" : "", "strong");
                name.HorizontalAlignment = watts.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center; watts.IsVisible = watts.Text != "";
                var line = new Border { Height = 4, CornerRadius = new(2), Width = 44, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center };
                line.Bind(Border.BackgroundProperty, line.GetResourceObservable("Canvas"));
                var b = Ui.Button(Ui.Stack(3, watts, name, line), () => Use(st, p, () => marks.ForEach(m => m())));
                b.Padding = new(4, 10); b.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch; b.HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
                void Mark() { var now = sys.ActiveProfile == p; b.Classes.Set("chosen", now); line.Opacity = now ? 1 : 0; Avalonia.Automation.AutomationProperties.SetName(b, NameOf(sys, p) + (now ? ", " + T("Chosen") : "")); }
                marks.Add(Mark); Mark();
                Grid.SetColumn(b, i); g.Children.Add(b);
            }
            var title = Ui.IconText("gauge", T("Power profile")); title.Margin = new(flat ? 22 : 20, 8, 20, 4); if (flat) g.Margin = new(16, 0);
            var both = Ui.Stack(2, title, g); place.Content = flat ? both : Ui.Glass(both, 6);
        }
        Build();
        async void Look()
        {
            var before = (sys.HasDeviceModes, sys.ActiveProfile);
            await Task.Run(sys.LookAtPower);
            if ((sys.HasDeviceModes, sys.ActiveProfile) != before) Build();
        }
        Look();
        return place;
    }

    /// <summary>Leads to the overlay's own page.</summary>
    public static ValueRow Overlay(LauncherState st, ScreenHost host, double? width = null)
    {
        var row = new ValueRow(T("Performance overlay"), UI.Overlay.Summary(st.S.Settings), icon: "activity");
        row.Click += (_, _) => host.Push(new OverlayScreen(st, width));
        row.AttachedToVisualTree += (_, _) => row.Value = UI.Overlay.Summary(st.S.Settings);
        return row;
    }

    /// <summary>One row for a radio: shows whether it is on, and opens the page with its switch and what is in reach.</summary>
    public static ValueRow Network(LauncherState st, RadioKind kind, Action open, bool onlyIfThere = false)
    {
        var row = new ValueRow(kind == RadioKind.WiFi ? T("Wi-Fi") : T("Bluetooth"), "", icon: kind == RadioKind.WiFi ? "wifi" : "bluetooth");
        async void Load() { var on = await st.S.System.GetRadioAsync(kind); Dispatcher.UIThread.Post(() => { row.Value = on switch { true => T("On"), false => T("Off"), _ => T("Not found") }; row.IsVisible = on is not null || !onlyIfThere; }); }
        row.Click += (_, _) => open();
        row.AttachedToVisualTree += (_, _) => Load();
        return row;
    }

    public static ValueRow? Display(LauncherState st, ScreenHost host)
    {
        var sys = st.S.System;
        if (sys.CurrentDisplayMode is not { } current || sys.DisplayModes.Count < 2) return null;
        var row = new ValueRow(T("Display"), current.ToString(), icon: "monitor");
        row.Click += (_, _) => host.Push(new PickerDialog(T("Display"), sys.DisplayModes.Select(m => (m.ToString(), m == sys.CurrentDisplayMode, (Action)(() =>
        {
            var before = sys.CurrentDisplayMode!;
            if (!sys.SetDisplayMode(m)) { st.Tell(T("This screen does not support that mode.")); return; }
            // A mode the screen cannot show would leave no way back, so it is undone unless confirmed.
            var kept = false;
            var ask = new ConfirmDialog(T("Keep this display setting?"), T("It goes back in 12 seconds if you do not answer."), (T("Keep"), () => kept = true, false), (T("Go back"), null, false));
            host.Push(ask);
            void Revert() { if (!kept) sys.SetDisplayMode(before); row.Value = (sys.CurrentDisplayMode ?? before).ToString(); }
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
            timer.Tick += (_, _) => { timer.Stop(); if (host.Top == ask) host.Pop(); };
            ask.DetachedFromVisualTree += (_, _) => { timer.Stop(); Dispatcher.UIThread.Post(Revert); };
            timer.Start();
        })))));
        return row;
    }

    public static Button Capture(LauncherState st, Action hide, Action show) => Ui.Button(Ui.IconText("camera", T("Take a screenshot")), async () =>
    {
        hide();
        await Task.Delay(250); // let the menu disappear first
        try { st.Tell(T("Saved {0}", Path.GetFileName(await st.S.System.CaptureScreenAsync()))); } catch (Exception e) { st.S.Log("Capture: " + e); st.Tell(T("The screenshot could not be saved.")); }
        show();
    });
}
