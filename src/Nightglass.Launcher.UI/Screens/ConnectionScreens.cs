using Avalonia;
using Avalonia.Controls;
using Nightglass.Core.Device;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

public sealed class WifiScreen : Screen
{
    readonly LauncherState _state;
    readonly StackPanel _list = Ui.Stack(4);
    readonly TextBlock _status = Ui.Paragraph(T("Looking for networks"));
    bool _busy;
    public WifiScreen(LauncherState state)
    {
        _state = state;
        var again = Ui.Button(Ui.IconText("refresh-cw", T("Search again")), Scan, "solid"); again.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        var p = Ui.Stack(14, Ui.Text(T("Wi-Fi"), "heading"), ControlRows.Radio(state, Nightglass.Core.Device.RadioKind.WiFi), _status, again, new ScrollViewer { Content = _list, MaxHeight = 440 });
        p.Margin = new(56, 40); p.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left; p.Width = 720;
        Content = p;
        Scan();
    }

    async void Scan()
    {
        if (_busy) return;
        _busy = true;
        _status.Text = T("Looking for networks");
        try
        {
            var found = await _state.S.System.ScanWifiAsync();
            _list.Children.Clear();
            foreach (var n in found)
                _list.Children.Add(Ui.Button(Ui.Split(Ui.IconText(n.Secured ? "lock" : "wifi", n.Name), Ui.Line(14, n.Connected ? Ui.Text(T("Connected"), "quiet") : null, new Bars(n.Bars))), () => Choose(n)));
            _status.Text = found.Count == 0 ? T("No networks found. Check that Wi-Fi is on, or plug in a network cable.") : T("Choose a network.");
        }
        catch (Exception e) { _state.S.Log("Wi-Fi scan: " + e); _status.Text = e is InvalidOperationException ? e.Message : T("Wi-Fi could not be searched. Check that Wi-Fi is on."); }
        finally { _busy = false; }
    }

    /// <summary>Raised when a network was joined.</summary>
    public event Action? Joined;

    void Choose(WifiNetwork n)
    {
        if (n.Connected) return;
        if (n.Secured) Host.Push(new TextDialog(T("Password for {0}", n.Name), "", p => Connect(n.Name, p), secret: true, doneLabel: T("Connect"))); else Connect(n.Name, null);
    }

    async void Connect(string name, string? password)
    {
        _status.Text = T("Connecting to {0}", name);
        try { var error = await _state.S.System.ConnectWifiAsync(name, password); if (error is null) { Scan(); Joined?.Invoke(); } else _status.Text = error; }
        catch (Exception e) { _state.S.Log("Wi-Fi connect: " + e.GetType().Name); _status.Text = T("Could not connect."); }
    }
}

public sealed class BluetoothScreen : Screen
{
    readonly LauncherState _state;
    readonly StackPanel _list = Ui.Stack(4);
    readonly TextBlock _status = Ui.Paragraph("");
    bool _busy;
    public BluetoothScreen(LauncherState state)
    {
        _state = state;
        var search = Ui.Button(Ui.IconText("search", T("Find a new device")), () => Load(search: true), "solid"); search.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        var p = Ui.Stack(14, Ui.Text(T("Bluetooth"), "heading"), ControlRows.Radio(state, Nightglass.Core.Device.RadioKind.Bluetooth), new ScrollViewer { Content = _list, MaxHeight = 330 }, _status, search);
        p.Width = 720; p.Margin = new(56, 40); p.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        Content = p;
        Load(search: false);
    }

    /// <summary>The paired devices are there at once. Looking for new ones takes half a minute, so that is a choice.</summary>
    async void Load(bool search)
    {
        if (_busy) return;
        _busy = true;
        if (search) _status.Text = T("Put the controller or headset in pairing mode.") + " " + T("Searching. This takes up to 30 seconds.");
        try
        {
            var found = search ? await _state.S.System.FindBluetoothAsync() : await _state.S.System.PairedBluetoothAsync();
            _list.Children.Clear();
            foreach (var d in found)
                _list.Children.Add(Ui.Button(Ui.Split(Ui.IconText("bluetooth", d.Name), Ui.Text(d.Connected ? T("Connected") : d.Paired ? T("Paired") : T("Pair"), "quiet")), () => { if (d.Paired) Offer(d); else Pair(d); }));
            _status.Text = found.Count > 0 ? search ? T("Choose a device to pair it.") : "" : search ? T("Nothing found. Check that the device is in pairing mode.") : T("No device is paired yet.");
        }
        catch (Exception e) { _state.S.Log("Bluetooth: " + e); _status.Text = T("Bluetooth could not be searched. Check that it is on."); }
        finally { _busy = false; }
    }
    async void Pair(BluetoothDevice d)
    {
        if (_busy) return;
        _status.Text = T("Pairing {0}", d.Name);
        try { if (await _state.S.System.PairBluetoothAsync(d.Id) is { } problem) { _status.Text = problem; return; } Load(search: false); _state.Tell(T("{0} is paired.", d.Name)); }
        catch (Exception e) { _state.S.Log("Pair: " + e); _status.Text = T("Pairing did not finish."); }
    }
    void Offer(BluetoothDevice d) => Host.Push(new ConfirmDialog(d.Name, d.Connected ? T("It is connected.") : T("It connects by itself when it is switched on."), (T("Done"), null, false), (T("Remove this device"), () => Forget(d), true)));
    async void Forget(BluetoothDevice d)
    {
        try { if (await _state.S.System.ForgetBluetoothAsync(d.Id) is { } problem) _status.Text = problem; else Load(search: false); }
        catch (Exception e) { _state.S.Log("Forget: " + e); _status.Text = T("The device could not be removed."); }
    }
}

/// <summary>Signal strength, one to four.</summary>
sealed class Bars : StackPanel
{
    public Bars(int count)
    {
        Orientation = Avalonia.Layout.Orientation.Horizontal; Spacing = 3; Height = 20; VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        for (var i = 1; i <= 4; i++)
        {
            var bar = new Border { Width = 5, Height = 5 * i, CornerRadius = new(2), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom, Opacity = i <= count ? 1 : .28 };
            bar.Bind(Border.BackgroundProperty, bar.GetResourceObservable("Canvas"));
            Children.Add(bar);
        }
    }
}
