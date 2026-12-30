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
        var p = Ui.Stack(14, Ui.Text(T("Bluetooth"), "heading"), ControlRows.Radio(state, Nightglass.Core.Device.RadioKind.Bluetooth), Ui.Paragraph(T("Put the controller or headset in pairing mode, then search.")), Ui.Button(T("Search"), Find, "solid"), _status, new ScrollViewer { Content = _list, MaxHeight = 400 });
        p.Width = 720; p.Margin = new(56, 40); p.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        Content = p;
    }
    async void Find()
    {
        if (_busy) return;
        _busy = true; _status.Text = T("Searching. This takes up to 30 seconds.");
        try
        {
            var found = await _state.S.System.FindBluetoothAsync();
            _list.Children.Clear();
            foreach (var d in found) _list.Children.Add(Ui.Button(Ui.Split(Ui.Text(d.Name), Ui.Text(d.Paired ? T("Paired") : T("Pair"), "quiet")), () => { if (!d.Paired) Pair(d); }));
            _status.Text = found.Count == 0 ? T("Nothing found. Check that the device is in pairing mode.") : T("Choose a device to pair it.");
        }
        catch (Exception e) { _state.S.Log("Bluetooth: " + e); _status.Text = T("Bluetooth could not be searched. Check that it is on."); }
        finally { _busy = false; }
    }
    async void Pair(BluetoothDevice d)
    {
        _status.Text = T("Pairing {0}", d.Name);
        try { _status.Text = await _state.S.System.PairBluetoothAsync(d.Id) ?? T("{0} is paired.", d.Name); } catch (Exception e) { _state.S.Log("Pair: " + e); _status.Text = T("Pairing did not finish."); }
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
