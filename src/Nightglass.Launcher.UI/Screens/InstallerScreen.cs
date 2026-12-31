using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nightglass.Core.Infrastructure;
using Nightglass.Launcher.UI.Controls;
namespace Nightglass.Launcher.UI.Screens;

/// <param name="Holds">What is on it now, for example "SteamOS". Null when nothing was recognised.</param>
public sealed record TargetDisk(string Path, string Name, long Bytes, bool Removable, string? Holds, bool TooSmall)
{
    public string Size => $"{Bytes / 1e9:0} GB";
}

/// <summary>What the Linux ISO's first screen needs from the system.</summary>
public interface IDiskInstaller
{
    Task<IReadOnlyList<TargetDisk>> DisksAsync();
    /// <summary>Erases the disk and puts LAUNCHR on it. Null on success, otherwise the reason.</summary>
    /// <param name="progress">0 to 1.</param>
    Task<string?> InstallAsync(TargetDisk disk, IProgress<double> progress);
    void Restart();
    void TurnOff();
}

/// <summary>The window of the ISO: which disk, a clear warning, and the installation. Nothing is written before the warning is accepted.</summary>
public sealed class InstallerWindow : Window
{
    readonly ScreenHost _host = new(1);
    public InstallerWindow(IDiskInstaller installer)
    {
        Title = Product.Name; Width = 1280; Height = 800; WindowState = WindowState.FullScreen; SystemDecorations = SystemDecorations.None;
        L.Use("en");
        var picture = new Image { Source = NightScene.Get("open water", 1280, 800), Stretch = Stretch.UniformToFill };
        Content = new Panel { Children = { picture, new Border { Background = new SolidColorBrush(Color.Parse("#C0060A1C")) }, _host } };
        _host.Push(new WelcomePage(installer));
        KeyDown += (_, e) => { if (ScreenHost.FromKey(e.Key) is { } nav) { e.Handled = true; Navigate(nav); } };
    }
    public void Navigate(Nav nav) => _host.Navigate(nav);
    public Screen? Top => _host.Top;

    static StackPanel Page(string title, string text, params Control?[] rest)
    {
        var all = Ui.Stack(18, [new Mark(38, name: true), Ui.Text(title, "heading"), Ui.Paragraph(text, 760), .. rest]);
        all.Children[0].HorizontalAlignment = HorizontalAlignment.Left; all.Children[0].Margin = new(0, 0, 0, 22);
        all.VerticalAlignment = VerticalAlignment.Center; all.HorizontalAlignment = HorizontalAlignment.Center; all.Width = 800;
        return all;
    }

    sealed class WelcomePage : Screen
    {
        readonly IDiskInstaller _installer;
        public override IReadOnlyList<(string, string)> Hints => [("A", T("Select"))];
        public WelcomePage(IDiskInstaller installer) { _installer = installer; Show(); }
        void Show()
        {
            var names = Ui.Line(8);
            foreach (var l in L.All)
            {
                var b = Ui.Button(l == L.Current ? Ui.IconText("check", l.Name, 18) : l.Name, () => { L.Use(l.Code); Show(); Dispatcher.UIThread.Post(() => SpatialFocus.Targets(this).FirstOrDefault(t => (string?)t.Tag == l.Code)?.Focus(Avalonia.Input.NavigationMethod.Directional), DispatcherPriority.Loaded); }, "solid");
                b.Tag = l.Code; names.Children.Add(b);
            }
            names.Margin = new(0, 14, 0, 0);
            Content = Page(T("Install {0} on this device", Product.Name), T("It replaces what is on the disk that you choose. Nothing is changed until you confirm the disk."),
                Ui.Button(Ui.IconText("download", T("Choose a disk")), () => Host.Push(new DiskPage(_installer)), "solid"),
                Ui.Button(Ui.IconText("power", T("Turn off")), _installer.TurnOff, "solid"), names);
        }
    }

    sealed class DiskPage : Screen
    {
        readonly IDiskInstaller _installer;
        public DiskPage(IDiskInstaller installer) { _installer = installer; Content = Page(T("Where should {0} go?", Product.Name), T("Looking for disks")); Dispatcher.UIThread.Post(Look); }
        async void Look()
        {
            var disks = await _installer.DisksAsync();
            var rows = Ui.Stack(8);
            foreach (var d in disks)
            {
                var about = string.Join(", ", new[] { d.Size, d.Removable ? T("Removable") : null, d.TooSmall ? T("too small, {0} GB are needed", 40) : d.Holds is { } h ? T("{0} is on it now", h) : null }.OfType<string>());
                var b = Ui.Button(Ui.Split(Ui.Stack(2, Ui.Text(d.Name, "strong"), Ui.Text(about, "quiet", "small")), new Icon("arrow-right")), () => Host.Push(new WarningPage(_installer, d)), "solid");
                b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.IsEnabled = !d.TooSmall;
                rows.Children.Add(b);
            }
            var again = Ui.Button(Ui.IconText("refresh-cw", T("Look again")), () => { Content = Page(T("Where should {0} go?", Product.Name), T("Looking for disks")); Look(); }, "solid");
            Content = Page(T("Where should {0} go?", Product.Name), disks.Count > 0 ? T("The disk that you choose will be erased.") : T("No disk was found."), rows, again);
            Dispatcher.UIThread.Post(() => SpatialFocus.Targets(this).FirstOrDefault(b => b.IsEnabled)?.Focus(Avalonia.Input.NavigationMethod.Directional), DispatcherPriority.Loaded);
        }
    }

    /// <summary>The last stop. The way back is chosen at first, so that a press too many erases nothing.</summary>
    sealed class WarningPage : Screen
    {
        public WarningPage(IDiskInstaller installer, TargetDisk disk)
        {
            var card = Ui.Glass(Ui.Stack(4, Ui.Text($"{disk.Name}, {disk.Size}", "group"), disk.Holds is { } h ? Ui.Text(T("{0} is on it now", h), "quiet") : null), 22);
            card.BorderBrush = Ui.Brush("Flare"); card.BorderThickness = new(2);
            Content = Page(T("Erase this disk?"), T("Everything on it will be deleted for good: the system, games, saves and files. This cannot be undone. Copy what you want to keep first."), card,
                Ui.Button(Ui.IconText("arrow-left", T("Go back")), () => Host.Pop(), "solid", "chosen"),
                Ui.Button(Ui.IconText("trash", T("Erase it and install {0}", Product.Name)), () => Host.Push(new WorkPage(installer, disk)), "solid", "danger"));
        }
    }

    sealed class WorkPage : Screen
    {
        readonly LoadingBar _bar = new(12);
        readonly TextBlock _text = Ui.Text("", "quiet");
        bool _busy = true;
        public override IReadOnlyList<(string, string)> Hints => [];
        public WorkPage(IDiskInstaller installer, TargetDisk disk)
        {
            _bar.Share = null;
            Content = Page(T("Installing {0}", Product.Name), T("This takes 5 to 20 minutes. Keep the device plugged in and leave the USB stick where it is."), _bar, _text);
            Run(installer, disk);
        }
        public override bool OnNav(Nav nav) => _busy || nav == Nav.Back; // neither during the work nor after it is there a way back
        async void Run(IDiskInstaller installer, TargetDisk disk)
        {
            string? error;
            try { error = await installer.InstallAsync(disk, new Progress<double>(v => { if (!_busy) return; _bar.Share = v; _text.Text = $"{v:P0}"; })); }
            catch (Exception e) { error = e.Message; }
            _busy = false;
            Content = error is null
                ? Page(T("{0} is installed", Product.Name), T("Restart the device and take the USB stick out when the screen goes dark."), Ui.Button(Ui.IconText("rotate-ccw", T("Restart")), installer.Restart, "solid"), Ui.Button(Ui.IconText("power", T("Turn off")), installer.TurnOff, "solid"))
                : Page(T("The installation did not work"), error, Ui.Button(Ui.IconText("rotate-ccw", T("Restart")), installer.Restart, "solid"), Ui.Button(Ui.IconText("power", T("Turn off")), installer.TurnOff, "solid"));
            Dispatcher.UIThread.Post(() => SpatialFocus.Targets(this).FirstOrDefault()?.Focus(Avalonia.Input.NavigationMethod.Directional), DispatcherPriority.Loaded);
        }
    }
}
