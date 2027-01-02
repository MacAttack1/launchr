using Nightglass.Contracts;
using Nightglass.Core.Input;
namespace Nightglass.Tests;

public class InputTests
{
    readonly List<SystemAction> _seen = [];
    readonly InputRouter _r;
    DateTimeOffset _t = DateTimeOffset.UnixEpoch;
    public InputTests() { _r = new(BindingSet.Default()); _r.Triggered += _seen.Add; }
    void Down(string b) => _r.Press(b, _t);
    void Up(string b) => _r.Release(b, _t);
    void Wait(int ms) { for (var i = 0; i < ms; i += 16) { _t += TimeSpan.FromMilliseconds(16); _r.Tick(_t); } }

    [Fact] public void The_left_button_opens_the_main_menu_and_the_right_one_the_quick_menu() { Down("pad:quick"); Wait(100); Up("pad:quick"); Down("pad:legion"); Up("pad:legion"); Down("pad:guide"); Down("pad:a"); Up("pad:a"); Up("pad:guide"); Assert.Equal([SystemAction.QuickMenu, SystemAction.MainMenu, SystemAction.QuickMenu], _seen); }
    [Fact] public void A_button_can_stand_for_a_key_for_as_long_as_it_is_held()
    {
        var keys = new List<(string, bool)>(); _r.KeyMoved += (k, d) => keys.Add((k, d));
        Down("pad:y1"); Wait(2000); Assert.Equal([("7C", true)], keys); Down("pad:a"); Up("pad:a"); Up("pad:y1"); Assert.Equal([("7C", true), ("7C", false)], keys);
        Down("pad:y2"); _r.ReleaseAll("pad:"); Assert.Equal(("7D", false), keys[^1]); Assert.Empty(_seen);
    }
    [Fact] public void The_buttons_of_a_legion_go_s_are_read_while_its_sensors_stream()
    {
        static byte[] Report(byte front, byte back, byte motion) { var r = new byte[65]; (r[1], r[3], r[21]) = (front, back, motion); return r; }
        Assert.Equal([], KnownPads.Read(Report(0, 0, 9))); Assert.Equal(["pad:legion"], KnownPads.Read(Report(1, 0, 8))); Assert.Equal(["pad:quick", "pad:y1", "pad:y2"], KnownPads.Read(Report(2, 3, 7)));
        Assert.Equal([], KnownPads.Read(Report(0xFC, 0xFC, 7))); Assert.Null(KnownPads.Read(new byte[9])); // A, B, sticks and the like come from Windows itself
        Assert.Equal(["pad:y2"], KnownPads.Read(Report(0, 2, 0).AsSpan(1)));
        Assert.True(KnownPads.Reads(0x1A86, 0xE310, 0xFFA0, 1, @"\\?\HID#VID_1A86&PID_E310&MI_06#7&1")); Assert.False(KnownPads.Reads(0x1A86, 0xE310, 0xFFA0, 1, @"\\?\hid#vid_1a86&pid_e310&mi_03#7&1"));
        Assert.False(KnownPads.Reads(0x17EF, 0xE310, 0xFFA0, 1, "")); Assert.False(KnownPads.Reads(0x1A86, 0xE310, 0xFFA0, 2, ""));
    }
    [Fact] public void A_set_from_before_the_main_menu_is_brought_up_to_date_once()
    {
        using var d = new TempDir(); var file = d.File("b.json"); d.Write("b.json", """{ "Bindings": [ { "Action": "QuickMenu", "Buttons": ["pad:guide"], "Press": "Tap" }, { "Action": "Home", "Buttons": ["pad:y1"], "Press": "Tap" }, { "Action": "QuickMenu", "Buttons": ["key:77"], "Press": "Tap" } ], "HoldMilliseconds": 700 }""");
        var set = BindingSet.Load(file); string Of(string b) => string.Join(",", set.Bindings.Where(x => x.Buttons is [var o] && o == b).Select(x => x.Action));
        Assert.Equal(("MainMenu", "Home", "QuickMenu", "MainMenu,ToggleMode", "QuickMenu", "PressKey"), (Of("pad:guide"), Of("pad:y1"), Of("key:77"), Of("pad:legion"), Of("pad:quick"), Of("pad:y2")));
        set.Bindings.RemoveAll(b => b.Buttons is ["pad:quick"]); Nightglass.Core.Infrastructure.JsonStore.Save(file, set); Assert.DoesNotContain(BindingSet.Load(file).Bindings, b => b.Buttons is ["pad:quick"]);
    }
    [Fact] public void Menu_buttons_change_sides_in_sets_from_0_8_6_and_0_8_7()
    {
        var old = new BindingSet([new(SystemAction.MainMenu, ["pad:guide"]), new(SystemAction.QuickMenu, ["pad:quick"]), new(SystemAction.ToggleMode, ["pad:guide"], PressKind.Hold), new(SystemAction.PowerMenu, ["pad:guide", "pad:start"])], Version: 2);
        string Of(BindingSet s, params string[] b) => string.Join(",", s.Bindings.Where(x => x.Buttons.SequenceEqual(b)).Select(x => $"{x.Action} {x.Press}"));
        var set = old.Renewed(); Assert.Equal(("QuickMenu Tap", "MainMenu Tap,ToggleMode Hold", "PowerMenu Tap", "MainMenu Tap,ToggleMode Hold"), (Of(set, "pad:quick"), Of(set, "pad:legion"), Of(set, "pad:legion", "pad:start"), Of(set, "pad:guide")));
        Assert.Same(set, set.Renewed());
        var own = new BindingSet([new(SystemAction.Home, ["pad:guide"]), new(SystemAction.Screenshot, ["pad:quick"])], Version: 2).Renewed(); Assert.Equal(("Screenshot Tap", "Home Tap"), (Of(own, "pad:quick"), Of(own, "pad:legion")));
        var last = new BindingSet([new(SystemAction.MainMenu, ["pad:quick"]), new(SystemAction.QuickMenu, ["pad:legion"]), new(SystemAction.ToggleMode, ["pad:quick"], PressKind.Hold)], Version: 3).Renewed(); Assert.Equal(("QuickMenu Tap", "MainMenu Tap,ToggleMode Hold"), (Of(last, "pad:quick"), Of(last, "pad:legion")));
        var chosen = new BindingSet([new(SystemAction.Home, ["pad:quick"]), new(SystemAction.QuickMenu, ["pad:legion"])], Version: 3).Renewed(); Assert.Equal(("Home Tap", "QuickMenu Tap"), (Of(chosen, "pad:quick"), Of(chosen, "pad:legion")));
    }
    [Fact] public void View_and_menu_belong_to_games_where_the_device_has_menu_buttons() { _r.OwnButtons = true; Down("pad:back"); Down("pad:start"); Wait(3000); Up("pad:back"); Up("pad:start"); Assert.Empty(_seen); Down("pad:legion"); Up("pad:legion"); Assert.Equal([SystemAction.MainMenu], _seen); }
    [Fact] public void A_sign_button_that_windows_reports_twice_counts_once()
    {
        var seen = new List<string>(); var f = new GuideFilter(b => seen.Add("+" + b), b => seen.Add("-" + b)) { Active = true };
        f.Down("pad:guide", 1000); f.Own(1010); f.Tick(1100); f.Up("pad:guide", 1200); Assert.Empty(seen); // Windows first
        f.Own(2000); f.Down("pad:guide", 2016); f.Own(2020); f.Up("pad:guide", 2050); Assert.Empty(seen); // the device first
        f.Down("pad:guide", 9000); f.Tick(9016); Assert.Empty(seen); f.Tick(9070); f.Up("pad:guide", 9100); Assert.Equal(["+pad:guide", "-pad:guide"], seen); // another controller
        f.Down("pad:guide", 9500); f.Up("pad:guide", 9520); Assert.Equal(4, seen.Count);
        f.Active = false; f.Down("pad:guide", 1); f.Down("pad:a", 1); f.Up("pad:guide", 2); Assert.Equal(["+pad:guide", "+pad:a", "-pad:guide"], seen[4..]);
    }
    [Fact] public void Lenovo_modes_follow_the_profiles()
    {
        var s = new Nightglass.Core.Device.DeviceModel("LENOVO", "83L3", "Legion Go S 8APU1"); var go = new Nightglass.Core.Device.DeviceModel("LENOVO", "83E1", "Legion Go 8APU1"); var pc = new Nightglass.Core.Device.DeviceModel("Micro-Star", "MS-7E", "");
        Assert.Equal([8, 16, 25], Nightglass.Core.Device.DevicePower.Profiles.Select(p => Nightglass.Core.Device.DevicePower.Watts(s, Nightglass.Core.Device.DevicePower.ModeOf(p)) ?? 0));
        Assert.Equal((20, null), (Nightglass.Core.Device.DevicePower.Watts(go, 3), Nightglass.Core.Device.DevicePower.Watts(pc, 3))); Assert.Equal((4, 0, 0), (s.Buttons.Count, go.Buttons.Count, pc.Buttons.Count));
        Assert.Equal([0, 1, 3, null, null, null], new[] { "?", "1", " 3", "4", "", "1 & del" }.Select(Nightglass.Core.Device.DevicePower.ReadRequest));
        Assert.Equal((2, null, null), (Nightglass.Core.Device.DevicePower.ReadAnswer("2"), Nightglass.Core.Device.DevicePower.ReadAnswer("-"), Nightglass.Core.Device.DevicePower.ReadAnswer(null)));
    }
    [Fact] public void Hold_switches_mode_once_and_is_not_also_a_tap() { Down("pad:guide"); Wait(3000); Up("pad:guide"); Assert.Equal([SystemAction.ToggleMode], _seen); }
    [Fact] public void Chord_beats_tap() { Down("pad:guide"); Wait(50); Down("pad:start"); Up("pad:start"); Up("pad:guide"); Assert.Equal([SystemAction.PowerMenu], _seen); }
    [Fact] public void Normal_play_triggers_nothing()
    {
        Down("pad:a"); Wait(2000); Down("pad:x"); Up("pad:a"); Up("pad:x"); Down("pad:start"); Up("pad:start"); Down("pad:back"); Wait(2000); Up("pad:back");
        Assert.Empty(_seen);
    }
    [Fact] public void Back_and_start_need_holding() { Down("pad:back"); Down("pad:start"); Wait(200); Up("pad:back"); Up("pad:start"); Assert.Empty(_seen); Down("pad:back"); Down("pad:start"); Wait(800); Assert.Equal([SystemAction.QuickMenu], _seen); }
    [Fact] public void Key_repeat_is_ignored() { foreach (var k in new[] { "key:11", "key:12", "key:10", "key:44", "key:44", "key:44" }) Down(k); Assert.Equal([SystemAction.ToggleMode], _seen); }
    [Fact] public void Disconnect_clears_held_buttons() { Down("pad:guide"); _r.ReleaseAll("pad:"); Wait(2000); Assert.Empty(_seen); Down("pad:guide"); Up("pad:guide"); Assert.Single(_seen); }
    [Fact] public void Guide_and_a_from_a_linux_handheld_are_its_second_button()
    {
        var log = new List<string>(); var c = new QuickCombo(b => log.Add("+" + b), b => log.Add("-" + b), () => log.Add("forget"));
        c.Down("pad:guide"); c.Down("pad:a"); c.Up("pad:a"); c.Up("pad:guide"); Assert.Equal(["+pad:guide", "forget", "+pad:quick", "-pad:quick"], log); log.Clear();
        c.Down("pad:guide"); c.Down("pad:a"); c.Up("pad:guide"); c.Up("pad:a"); Assert.Equal(["+pad:guide", "forget", "+pad:quick", "-pad:quick"], log); log.Clear();
        c.Down("pad:guide"); c.Up("pad:guide"); c.Down("pad:a"); c.Up("pad:a"); Assert.Equal(["+pad:guide", "-pad:guide", "+pad:a", "-pad:a"], log); log.Clear();
        c.Down("pad:guide"); c.Lost(); c.Down("pad:a"); Assert.Equal(["+pad:guide", "forget", "+pad:a"], log); log.Clear(); c.Lost(); log.Clear();
        c.Down("pad:legion"); c.Down("pad:a"); c.Up("pad:a"); c.Up("pad:legion"); Assert.Equal(["+pad:legion", "forget", "+pad:quick", "-pad:quick"], log); // Legion L and R
    }
    [Fact] public void A_steam_deck_has_its_own_buttons_and_watts()
    {
        var deck = new Nightglass.Core.Device.DeviceModel("Valve", "Galileo", "1");
        Assert.Equal(["Steam", "•••", "L4", "R4", "L5", "R5"], deck.Buttons.Select(b => b.Name)); Assert.False(new Nightglass.Core.Device.DeviceModel("Other", "Galileo", "").SteamDeck);
        Assert.Equal([8, 12, 15], Nightglass.Core.Device.DevicePower.Profiles.Select(p => Nightglass.Core.Device.DevicePower.Watts(deck, Nightglass.Core.Device.DevicePower.ModeOf(p)) ?? 0));
    }
}
