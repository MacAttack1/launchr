using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Microsoft.Web.WebView2.Core;
using Nightglass.Core.Downloads;
using Nightglass.Core.Infrastructure;
using Nightglass.Launcher.UI;
using Nightglass.Launcher.UI.Text;
using Nightglass.Platform.Windows;

/// <summary>
/// Shows a store's own sign-in page in Windows' built-in browser part and hands the code that the store answers with to
/// the open source tool for that store. It is a program of its own so that the launcher and the page stay apart. The page
/// is not read or changed; only the address, and for Epic Games the final answer page, are looked at.
/// </summary>
static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        var paths = AppPaths.ForCurrentUser();
        var log = new Log(paths.Logs, "signin");
        try
        {
            L.Use(AppSettings.Load(paths.Settings).Language);
            if (args is ["page", var address])
            {
                if (!Uri.TryCreate(address, UriKind.Absolute, out var to) || to.Scheme != Uri.UriSchemeHttps) throw new ArgumentException("Not a web page");
                return Begin(() => new SignInApp(to.AbsoluteUri, null, log));
            }
            var windows = new StoreWindows(log.Info);
            var programs = new Programs(windows, log.Info);
            var tools = new ToolRunner(paths.Tools, new HttpClient(), programs.Tie, log.Info);
            var host = new WindowsStoreHost(log.Info);
            IStoreAccount account = args.FirstOrDefault() switch
            {
                "epic" => new EpicAccount(host, tools, programs), "gog" => new GogAccount(host, tools, programs, new HttpClient(), () => "en-US"),
                var other => throw new ArgumentException("Unknown store " + other)
            };
            return Begin(() => new SignInApp(account.SignInPage, account, log));
        }
        catch (Exception e) { log.Error("Sign-in", e); return 1; }
    }
    static int Begin(Func<SignInApp> app) => AppBuilder.Configure(app).UseWin32().UseSkia().With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] }).StartWithClassicDesktopLifetime([], ShutdownMode.OnMainWindowClose);
}

/// <param name="account">Null for a page that is only read, such as the guides to a game.</param>
sealed class SignInApp(string page, IStoreAccount? account, Log log) : NightglassApp
{
    public override void OnFrameworkInitializationCompleted()
    {
        ((IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!).MainWindow = new SignInWindow(page, account, log);
        Dispatcher.UIThread.UnhandledException += (_, e) => { log.Error("Sign-in window", e.Exception); e.Handled = true; };
        base.OnFrameworkInitializationCompleted();
    }
}

sealed class SignInWindow : Window
{
    readonly IStoreAccount? _account;
    readonly string _address;
    readonly Log _log;
    readonly BrowserHost _browser = new();
    readonly TextBlock _text = new() { FontSize = 22, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    bool _taken;

    public SignInWindow(string page, IStoreAccount? account, Log log)
    {
        (_address, _account, _log) = (page, account, log);
        Title = "LAUNCHR sign-in"; Width = 1100; Height = 720; SystemDecorations = SystemDecorations.None; // and it stays in the taskbar: otherwise Avalonia gives it an owner, and it would count as a dialog
        // The launcher puts store windows aside when the user goes back. This one is then no longer needed.
        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty && WindowState == WindowState.Minimized && !_taken) Close(); };
        KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) Close(); };
        Say(account is null ? L.T("Opening the page") : L.T("Opening the sign-in page"));
        Content = new Panel { Children = { _text, _browser } };
        _browser.Ready += async h => { try { await OpenAsync(h); } catch (Exception e) { _log.Error("Browser", e); _browser.IsVisible = false; Say(_account is null ? L.T("The page could not be opened. It needs Microsoft Edge WebView2, which is normally part of Windows.") : L.T("The sign-in page could not be opened. It needs Microsoft Edge WebView2, which is normally part of Windows.")); } };
    }
    void Say(string text) => _text.Text = text;

    async Task OpenAsync(nint window)
    {
        var folder = Path.Combine(AppPaths.ForCurrentUser().Root, "stores", "browser");
        var environment = await CoreWebView2Environment.CreateAsync(null, folder);
        var options = environment.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = true; // nothing of the visit stays behind
        var controller = await environment.CreateCoreWebView2ControllerAsync(window, options);
        var page = controller.CoreWebView2;
        page.Settings.AreDevToolsEnabled = false; page.Settings.IsPasswordAutosaveEnabled = false; page.Settings.IsGeneralAutofillEnabled = false; page.Settings.AreDefaultContextMenusEnabled = false;
        void Fit() { GetClientRect(window, out var r); controller.Bounds = new(0, 0, r.Right, r.Bottom); }
        Fit(); _browser.SizeChanged += (_, _) => Dispatcher.UIThread.Post(Fit, DispatcherPriority.Background);
        page.SourceChanged += (_, _) => Look(page, null);
        page.NavigationCompleted += async (_, _) =>
        {
            // Only Epic's answer page is read, and only at that address.
            string? text = null;
            if (Uri.TryCreate(page.Source, UriKind.Absolute, out var at) && at is { Host: "www.epicgames.com", AbsolutePath: "/id/api/redirect" })
                text = JsonSerializer.Deserialize<string>(await page.ExecuteScriptAsync("document.body ? document.body.innerText : ''"));
            Look(page, text);
        };
        controller.AcceleratorKeyPressed += (_, e) => { if (e is { KeyEventKind: CoreWebView2KeyEventKind.KeyDown, VirtualKey: 0x1B }) { e.Handled = true; Close(); } };
        page.WindowCloseRequested += (_, _) => Close();
        // A link that wants a window of its own stays in this one, and nothing but web pages is followed.
        if (_account is null)
        {
            page.NewWindowRequested += (_, e) => { e.Handled = true; if (e.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) page.Navigate(e.Uri); };
            page.NavigationStarting += (_, e) => { if (!e.Uri.StartsWith("http", StringComparison.OrdinalIgnoreCase) && e.Uri != "about:blank") e.Cancel = true; };
            page.DownloadStarting += (_, e) => e.Cancel = true;
        }
        page.Navigate(_address);
        controller.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
        Activated += (_, _) => controller.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
    }

    async void Look(CoreWebView2 page, string? text)
    {
        if (_taken || _account is null || _account.CodeFrom(page.Source, text) is not { } code) return;
        _taken = true;
        _browser.IsVisible = false;
        Say(L.T("Signed in. Getting ready to download your games"));
        try { await Task.Run(() => _account.SignInAsync(code)); _log.Info("Signed in"); Close(); }
        catch (Exception e) { _log.Error("Sign-in", e); Say(L.T("The sign-in did not work. Go back and try again.")); }
    }

    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32")] static extern bool GetClientRect(nint h, out Rect r);
}

/// <summary>A child window that the browser part draws into.</summary>
sealed class BrowserHost : NativeControlHost
{
    public event Action<nint>? Ready;
    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        var handle = base.CreateNativeControlCore(parent);
        Dispatcher.UIThread.Post(() => Ready?.Invoke(handle.Handle), DispatcherPriority.Background);
        return handle;
    }
}
