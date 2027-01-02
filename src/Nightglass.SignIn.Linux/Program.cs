using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Nightglass.Core.Downloads;
using Nightglass.Core.Infrastructure;
using Nightglass.Platform.Linux;

/// <summary>
/// Shows a store's own sign-in page in WebKit, the system's browser part, and hands the code that the store answers with to
/// the open source tool for that store. The page is not read or changed; only the address, and for Epic Games the final
/// answer page, are looked at. Nothing of the visit stays behind.
/// </summary>
static unsafe class Program
{
    const string Gtk = "libgtk-3.so.0", Object = "libgobject-2.0.so.0", GLib = "libglib-2.0.so.0", Web = "libwebkit2gtk-4.1.so.0", Script = "libjavascriptcoregtk-4.1.so.0";
    [DllImport(Gtk)] static extern bool gtk_init_check(nint argc, nint argv);
    [DllImport(Gtk)] static extern nint gtk_window_new(int type);
    [DllImport(Gtk)] static extern void gtk_window_set_title(nint w, [MarshalAs(UnmanagedType.LPUTF8Str)] string title);
    [DllImport(Gtk)] static extern void gtk_window_set_default_size(nint w, int width, int height);
    [DllImport(Gtk)] static extern void gtk_window_set_decorated(nint w, bool on);
    [DllImport(Gtk)] static extern void gtk_window_fullscreen(nint w);
    [DllImport(Gtk)] static extern void gtk_container_add(nint c, nint w);
    [DllImport(Gtk)] static extern void gtk_container_remove(nint c, nint w);
    [DllImport(Gtk)] static extern void gtk_widget_show_all(nint w);
    [DllImport(Gtk)] static extern nint gtk_label_new([MarshalAs(UnmanagedType.LPUTF8Str)] string text);
    [DllImport(Gtk)] static extern void gtk_main();
    [DllImport(Gtk)] static extern void gtk_main_quit();
    [DllImport(Object)] static extern ulong g_signal_connect_data(nint o, string signal, nint handler, nint data, nint destroy, int flags);
    [DllImport(Object)] static extern nint g_object_ref(nint o);
    [DllImport(Object)] static extern void g_object_unref(nint o);
    [DllImport(GLib)] static extern uint g_idle_add(nint handler, nint data);
    [DllImport(GLib)] static extern void g_free(nint p);
    [DllImport(Web)] static extern nint webkit_web_context_new_ephemeral();
    [DllImport(Web)] static extern nint webkit_web_view_new_with_context(nint context);
    [DllImport(Web)] static extern void webkit_web_view_load_uri(nint view, string address);
    [DllImport(Web)] static extern nint webkit_web_view_get_uri(nint view);
    [DllImport(Web)] static extern void webkit_web_view_evaluate_javascript(nint view, [MarshalAs(UnmanagedType.LPUTF8Str)] string script, nint length, string? world, string? source, nint cancel, nint ready, nint data);
    [DllImport(Web)] static extern nint webkit_web_view_evaluate_javascript_finish(nint view, nint result, nint error);
    [DllImport(Web)] static extern nint webkit_navigation_action_get_request(nint action);
    [DllImport(Web)] static extern nint webkit_uri_request_get_uri(nint request);
    [DllImport(Script)] static extern nint jsc_value_to_string(nint value);

    /// <summary>Null for a page that is only read, such as the guides to a game.</summary>
    static IStoreAccount? s_account;
    static Log s_log = null!;
    static nint s_window, s_view;
    static bool s_taken;

    static int Main(string[] args)
    {
        var paths = Begin.Here();
        s_log = new(paths.Logs, "signin");
        try
        {
            var (programs, host) = (new Programs(s_log.Info), new LinuxStoreHost(s_log.Info));
            var tools = new ToolRunner(paths.Tools, new HttpClient(), programs.Tie, s_log.Info);
            string? page = null;
            if (args is ["page", var address]) page = Uri.TryCreate(address, UriKind.Absolute, out var to) && to.Scheme == Uri.UriSchemeHttps ? to.AbsoluteUri : throw new ArgumentException("Not a web page");
            else s_account = args.FirstOrDefault() switch
            {
                "epic" => new EpicAccount(host, tools, programs), "gog" => new GogAccount(host, tools, programs, new HttpClient(), () => "en-US"),
                var other => throw new ArgumentException("Unknown store " + other)
            };
            if (!gtk_init_check(0, 0)) throw new IOException("There is no screen");
            s_window = gtk_window_new(0);
            gtk_window_set_title(s_window, "LAUNCHR sign-in"); gtk_window_set_default_size(s_window, 1100, 720); gtk_window_set_decorated(s_window, false);
            g_signal_connect_data(s_window, "destroy", (nint)(delegate* unmanaged[Cdecl]<nint, nint, void>)&Quit, 0, 0, 0);
            s_view = webkit_web_view_new_with_context(webkit_web_context_new_ephemeral());
            g_signal_connect_data(s_view, "notify::uri", (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, void>)&Moved, 0, 0, 0);
            g_signal_connect_data(s_view, "load-changed", (nint)(delegate* unmanaged[Cdecl]<nint, int, nint, void>)&Loaded, 0, 0, 0);
            if (page is not null) g_signal_connect_data(s_view, "create", (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, nint>)&Another, 0, 0, 0);
            gtk_container_add(s_window, s_view);
            gtk_widget_show_all(s_window);
            webkit_web_view_load_uri(s_view, page ?? args.Skip(1).FirstOrDefault() ?? s_account!.SignInPage);
            gtk_main();
            return 0;
        }
        catch (Exception e) { s_log.Error("Sign-in", e); return 1; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] static void Quit(nint w, nint data) { if (!s_taken) gtk_main_quit(); }
    /// <summary>A link that wants a window of its own stays in this one.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static nint Another(nint view, nint action, nint data)
    {
        if (Marshal.PtrToStringUTF8(webkit_uri_request_get_uri(webkit_navigation_action_get_request(action))) is { } to && to.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) webkit_web_view_load_uri(view, to);
        return 0;
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] static void Moved(nint view, nint spec, nint data) => Look(null);
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Loaded(nint view, int state, nint data)
    {
        if (state != 3 || s_account is null) return;
        // Only Epic's answer page is read, and only at that address.
        if (Uri.TryCreate(Address(), UriKind.Absolute, out var at) && at is { Host: "www.epicgames.com", AbsolutePath: "/id/api/redirect" })
            webkit_web_view_evaluate_javascript(view, "document.body ? document.body.innerText : ''", -1, null, null, 0, (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, void>)&Answered, 0);
        else Look(null);
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Answered(nint view, nint result, nint data)
    {
        var value = webkit_web_view_evaluate_javascript_finish(view, result, 0);
        if (value == 0) return;
        var text = jsc_value_to_string(value);
        Look(Marshal.PtrToStringUTF8(text));
        g_free(text); g_object_unref(value);
    }
    static string Address() => Marshal.PtrToStringUTF8(webkit_web_view_get_uri(s_view)) ?? "";

    static void Look(string? text)
    {
        try
        {
            if (s_taken || s_account is not { } account || account.CodeFrom(Address(), text) is not { } code) return;
            s_taken = true;
            g_idle_add((nint)(delegate* unmanaged[Cdecl]<nint, int>)&Cover, 0);
            Task.Run(() =>
            {
                try { account.SignInAsync(code).GetAwaiter().GetResult(); s_log.Info("Signed in"); } catch (Exception e) { s_log.Error("Sign-in", e); }
                g_idle_add((nint)(delegate* unmanaged[Cdecl]<nint, int>)&End, 0);
            });
        }
        catch (Exception e) { s_log.Error("Sign-in page", e); }
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] static int Cover(nint data) { gtk_container_remove(s_window, s_view); gtk_container_add(s_window, gtk_label_new("…")); gtk_widget_show_all(s_window); return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] static int End(nint data) { gtk_main_quit(); return 0; }
}
