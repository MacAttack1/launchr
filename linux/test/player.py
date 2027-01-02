"""A music player that only says what it plays, as real ones do on the session bus."""
from gi.repository import Gio, GLib
XML = """<node><interface name="org.mpris.MediaPlayer2"><property name="Identity" type="s" access="read"/></interface>
<interface name="org.mpris.MediaPlayer2.Player"><method name="PlayPause"/><method name="Next"/><method name="Previous"/><property name="PlaybackStatus" type="s" access="read"/><property name="Metadata" type="a{sv}" access="read"/></interface></node>"""
def get(bus, sender, path, interface, name):
    return {"Identity": GLib.Variant("s", "Test player"), "PlaybackStatus": GLib.Variant("s", "Playing"),
            "Metadata": GLib.Variant("a{sv}", {"xesam:title": GLib.Variant("s", "Harbour lights"), "xesam:artist": GLib.Variant("as", ["The Testers"])})}[name]
def call(bus, sender, path, interface, name, what, answer): print(name, flush=True); answer.return_value(None)
def ready(bus, name):
    for i in Gio.DBusNodeInfo.new_for_xml(XML).interfaces: bus.register_object("/org/mpris/MediaPlayer2", i, call, get, None)
Gio.bus_own_name(Gio.BusType.SESSION, "org.mpris.MediaPlayer2.test", Gio.BusNameOwnerFlags.NONE, ready, None, None)
GLib.MainLoop().run()
