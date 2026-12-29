using Avalonia;
using Avalonia.Controls;
using Vela.Core.Device;
using Vela.Launcher.UI.Controls;
namespace Vela.Launcher.UI.Screens;

public sealed class WifiScreen : Screen
{
    readonly LauncherState _state;
    readonly StackPanel _list = Ui.Stack(4);
    readonly TextBlock _status = Ui.Paragraph("Looking for networks");
    bool _busy;
    public WifiScreen(LauncherState state)
    {
        _state = state;
        var p = Ui.Stack(14, Ui.Text("Wi-Fi", "heading"), _status, Ui.Button("Search again", Scan, "solid"), new ScrollViewer { Content = _list, MaxHeight = 440 });
        p.MaxWidth = 760; p.Margin = new(56, 24); p.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left; p.MinWidth = 640;
        Content = p;
        Scan();
    }

    async void Scan()
    {
        if (_busy) return;
        _busy = true;
        _status.Text = "Looking for networks";
        try
        {
            var found = await _state.S.System.ScanWifiAsync();
            _list.Children.Clear();
            foreach (var n in found)
                _list.Children.Add(Ui.Button(Ui.Split(Ui.Text(n.Name), Ui.Text(n.Connected ? "Connected" : $"{(n.Secured ? "Password" : "Open")}, signal {n.Bars} of 4", "quiet")), () => Choose(n)));
            _status.Text = found.Count == 0 ? "No networks found. Check that Wi-Fi is on, or plug in a network cable." : "Choose a network.";
        }
        catch (Exception e) { _state.S.Log("Wi-Fi scan: " + e); _status.Text = e is InvalidOperationException ? e.Message : "Wi-Fi could not be searched. Check that Wi-Fi is on."; }
        finally { _busy = false; }
    }

    void Choose(WifiNetwork n)
    {
        if (n.Connected) return;
        if (n.Secured) Host.Push(new TextDialog($"Password for {n.Name}", "", p => Connect(n.Name, p), secret: true, doneLabel: "Connect")); else Connect(n.Name, null);
    }

    async void Connect(string name, string? password)
    {
        _status.Text = $"Connecting to {name}";
        try { var error = await _state.S.System.ConnectWifiAsync(name, password); if (error is null) Scan(); else _status.Text = error; }
        catch (Exception e) { _state.S.Log("Wi-Fi connect: " + e.GetType().Name); _status.Text = "Could not connect."; }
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
        var p = Ui.Stack(14, Ui.Text("Bluetooth devices", "heading"), Ui.Paragraph("Put the controller or headset in pairing mode, then search."), Ui.Button("Search", Find, "solid"), _status, new ScrollViewer { Content = _list, MaxHeight = 400 });
        p.MaxWidth = 760; p.MinWidth = 640; p.Margin = new(56, 24); p.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        Content = p;
    }
    async void Find()
    {
        if (_busy) return;
        _busy = true; _status.Text = "Searching. This takes up to 30 seconds.";
        try
        {
            var found = await _state.S.System.FindBluetoothAsync();
            _list.Children.Clear();
            foreach (var d in found) _list.Children.Add(Ui.Button(Ui.Split(Ui.Text(d.Name), Ui.Text(d.Paired ? "Paired" : "Pair", "quiet")), () => { if (!d.Paired) Pair(d); }));
            _status.Text = found.Count == 0 ? "Nothing found. Check that the device is in pairing mode." : "Choose a device to pair it.";
        }
        catch (Exception e) { _state.S.Log("Bluetooth: " + e); _status.Text = "Bluetooth could not be searched. Check that it is on."; }
        finally { _busy = false; }
    }
    async void Pair(BluetoothDevice d)
    {
        _status.Text = $"Pairing {d.Name}";
        try { _status.Text = await _state.S.System.PairBluetoothAsync(d.Id) ?? $"{d.Name} is paired."; } catch (Exception e) { _state.S.Log("Pair: " + e); _status.Text = "Pairing did not finish."; }
    }
}
