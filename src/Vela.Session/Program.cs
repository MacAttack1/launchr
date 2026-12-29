using Vela.Contracts;
using Vela.Core.Infrastructure;
using Vela.Platform.Windows;
using Vela.Session;

var paths = VelaPaths.ForCurrentUser();
var log = new Log(paths.Logs, "session");
var gaming = args.Contains("--gaming");

using var single = new Mutex(true, @"Local\VelaSession", out var first);
if (!first)
{
    // Already running: this call comes from a shortcut and only passes the request on.
    if (await SessionPipe.ConnectAsync(TimeSpan.FromSeconds(5)) is { } session)
        using (session) await session.SendAsync(new SwitchModeRequest(gaming ? OperatingMode.Gaming : OperatingMode.Desktop));
    return;
}

try { await new SessionHost(paths, log).RunAsync(desktopRequested: args.Contains("--desktop")); }
catch (Exception e)
{
    // Last resort inside the process. If even this fails, the watchdog service starts Explorer.
    log.Error("Session host failed", e);
    await new ExplorerShell(log.Info).StartAsync(CancellationToken.None);
}
