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
        string Name() => st.S.System.ActiveProfile?.Name() ?? T("Windows default");
        var row = new ValueRow(T("Power profile"), Name(), icon: "gauge");
        row.Click += (_, _) => host.Push(new PickerDialog(T("Power profile"), Enum.GetValues<PerformanceProfile>().Select(p => (p.Name(), p == st.S.System.ActiveProfile, (Action)(() =>
        {
            if (!st.S.System.ApplyProfile(p)) { st.Tell(T("Windows did not accept every setting in this profile.")); }
            st.S.Settings.Profile = p; st.S.SaveSettings(); row.Value = Name();
        }))).Append((T("Windows default"), st.S.System.ActiveProfile is null, () => { st.S.System.RestoreOriginalPower(); st.S.Settings.Profile = null; st.S.SaveSettings(); row.Value = Name(); }))));
        return row;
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
    public static ValueRow Network(LauncherState st, RadioKind kind, Action open)
    {
        var row = new ValueRow(kind == RadioKind.WiFi ? T("Wi-Fi") : T("Bluetooth"), "", icon: kind == RadioKind.WiFi ? "wifi" : "bluetooth");
        async void Load() { var on = await st.S.System.GetRadioAsync(kind); Dispatcher.UIThread.Post(() => row.Value = on switch { true => T("On"), false => T("Off"), _ => T("Not found") }); }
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
