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

    [Fact] public void Tap_opens_quick_menu() { Down("pad:guide"); Wait(100); Up("pad:guide"); Assert.Equal([SystemAction.QuickMenu], _seen); }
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
}
