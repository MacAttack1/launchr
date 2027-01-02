using System.Diagnostics;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Input;
using Nightglass.Core.Library;
using Nightglass.Core.Modes;
using Nightglass.Platform.Windows;
namespace Nightglass.Session;

/// <summary>
/// The Windows shell process. It has no interface of its own: it owns the mode, watches the launcher,
/// reads hardware buttons and starts games, so all of that survives a launcher crash.
/// </summary>
sealed class SessionHost
{
    static readonly TimeSpan LauncherStartLimit = TimeSpan.FromSeconds(45);
    readonly Log _log;
    readonly AppPaths _paths;
    readonly WindowsShell _shell;
    readonly ModeManager _modes;
    readonly BootGuard _guard;
    readonly InputSources _input;
    readonly List<MessageChannel> _clients = [];
    readonly CancellationTokenSource _stop = new();
    TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    MessageChannel? _launcher;
    readonly SystemControls _volume;
    RunningGame? _game;

    sealed record RunningGame(string Key, string Title, string? Folder, int? ProcessId)
    {
        public List<int> Processes => Folder is not null ? GameProcesses.Under(Folder) : ProcessId is { } id && GameProcesses.IsAlive(id) ? [id] : [];
    }

    public SessionHost(AppPaths paths, Log log)
    {
        (_paths, _log) = (paths, log);
        _volume = new(paths, log.Info);
        _shell = new(new ExplorerShell(log.Info), Path.Combine(AppContext.BaseDirectory, "Nightglass.Launcher.exe"), log.Info);
        _shell.Behind = again => _game is not null || again && (_modes!.Mode == OperatingMode.Desktop || StoreWindows.ScreenTaken());
        _modes = new(_shell, new CrashPolicy(TimeProvider.System), log.Info);
        _guard = new(paths.BootState);
        var router = new InputRouter(BindingSet.Default());
        _input = new(router, log.Info);
        router.Triggered += a => Run(() => OnActionAsync(a));
        router.KeyMoved += InputSources.MoveKey;
        // The volume buttons of a device or keyboard are Explorer's work, and in Gaming Mode there is no Explorer.
        _input.Volume += step => { if (!_shell.IsDesktopShellRunning) lock (_volume) { if (step == 0) _volume.Muted ^= true; else { if (_volume.Muted) _volume.Muted = false; _volume.Volume = Math.Clamp((_volume.Volume ?? 0) + step * 2, 0, 100); } } };
        _shell.LauncherExited += () => Run(async () => { ResetReady(); await _modes.OnLauncherExitedAsync(_stop.Token); if (_modes.Mode == OperatingMode.Gaming) WatchLauncherStart(); });
        _modes.NothingWorks += () => { log.Error("Neither the launcher nor the desktop works; leaving it to the watchdog"); Environment.Exit(3); };
        _modes.ModeChanged += m => Run(() => BroadcastAsync(new ModeChanged(m)));
    }

    public async Task RunAsync(bool desktopRequested)
    {
        if (_guard.WindowsChanged(SystemControls.WindowsBuild)) _log.Info($"Windows was updated to {SystemControls.WindowsBuild}");
        var reason = desktopRequested ? "it was asked for" : StartConditions.SafeMode ? "Windows is in Safe Mode" : StartConditions.ShiftHeld ? "Shift was held" : null;
        _input.Watch(LoadBindings());
        _input.Start();
        _ = AcceptAsync();
        Run(KeepTaskbarAwayAsync);

        if (reason is not null) { _log.Info($"Starting on the desktop because {reason}"); await _modes.StartAsync(OperatingMode.Desktop); }
        else if (!_guard.TryBegin())
        {
            _log.Error("Gaming Mode failed to start twice in a row; starting on the desktop");
            await _modes.StartAsync(OperatingMode.Desktop);
            _shell.NotifyUser("Gaming Mode did not start properly the last two times, so LAUNCHR opened the desktop.\n\nTo try again, open \"Gaming Mode\" on the desktop or restart.\nLogs are in " + _paths.Logs);
        }
        else
        {
            await _modes.StartAsync(OperatingMode.Gaming);
            WatchLauncherStart();
            StartChosenApps();
        }
        await Task.Delay(Timeout.Infinite, _stop.Token);
    }

    async Task KeepTaskbarAwayAsync()
    {
        while (true)
        {
            await Task.Delay(700, _stop.Token);
            try { await _modes.KeepTaskbarAwayAsync(_stop.Token); } catch (Exception e) when (e is not OperationCanceledException) { _log.Error("Taskbar", e); }
        }
    }

    void ResetReady() => _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // A launcher that runs but never shows its interface is as bad as one that crashed.
    void WatchLauncherStart()
    {
        var ready = _ready;
        Run(async () =>
        {
            if (await Task.WhenAny(ready.Task, Task.Delay(LauncherStartLimit, _stop.Token)) == ready.Task) return;
            if (ready != _ready || _modes.Mode != OperatingMode.Gaming) return;
            _log.Error("The launcher did not become ready in time");
            _shell.StopLauncher();
            ResetReady();
            await _modes.OnLauncherExitedAsync(_stop.Token);
            if (_modes.Mode == OperatingMode.Gaming) WatchLauncherStart();
        });
    }

    // Explorer normally runs these. Only programs the user chose are started, for example a device maker's button service.
    void StartChosenApps()
    {
        var chosen = AppSettings.Load(_paths.Settings).GamingStartupApps;
        if (chosen.Count == 0) return;
        foreach (var app in new SystemControls(_paths, _log.Info).StartupApps.Where(a => chosen.Contains(a.Name)))
            try
            {
                var command = Environment.ExpandEnvironmentVariables(app.Command).Trim();
                var quoted = command.StartsWith('"') && command.IndexOf('"', 1) > 0;
                var exe = quoted ? command[1..command.IndexOf('"', 1)] : command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) is var i and > 0 ? command[..(i + 4)] : command;
                var arguments = command[(quoted ? exe.Length + 2 : exe.Length)..].Trim();
                Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = true })?.Dispose();
                _log.Info($"Started {app.Name}");
            }
            catch (Exception e) { _log.Error($"Could not start {app.Name}", e); }
    }

    BindingSet LoadBindings() => BindingSet.Load(_paths.Bindings);

    async Task OnActionAsync(SystemAction action)
    {
        _log.Info($"Button action {action}");
        switch (action)
        {
            case SystemAction.ToggleMode: await _modes.ToggleAsync(_stop.Token); break;
            case SystemAction.GamingMode: await _modes.SwitchAsync(OperatingMode.Gaming, _stop.Token); break;
            case SystemAction.DesktopMode: await _modes.SwitchAsync(OperatingMode.Desktop, _stop.Token); break;
            default: if (_launcher is { } l) await l.SendAsync(new ActionTriggered(action), _stop.Token); break;
        }
    }

    async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
            try
            {
                var pipe = SessionPipe.CreateServer();
                await pipe.WaitForConnectionAsync(_stop.Token);
                Run(() => ServeAsync(new(pipe)));
            }
            catch (IOException e) { _log.Error("Pipe", e); await Task.Delay(500); }
    }

    async Task ServeAsync(MessageChannel client)
    {
        lock (_clients) _clients.Add(client);
        try { while (await client.ReceiveAsync(_stop.Token) is { } message) await HandleAsync(client, message); }
        catch (IOException) { }
        finally { lock (_clients) _clients.Remove(client); if (_launcher == client) _launcher = null; client.Dispose(); }
    }

    async Task HandleAsync(MessageChannel client, SessionMessage message)
    {
        try
        {
            switch (message)
            {
                case LauncherReady r:
                    if (r.ProcessId != _shell.LauncherId) break;
                    _launcher = client;
                    _ready.TrySetResult();
                    _guard.ConfirmHealthy();
                    _log.Info("Launcher is ready");
                    if (_game is { } g) await client.SendAsync(new GameStarted(g.Key, g.Title), _stop.Token); // first, or the launcher would come in front of it
                    await client.SendAsync(new ModeChanged(_modes.Mode), _stop.Token);
                    break;
                case SwitchModeRequest s: await _modes.SwitchAsync(s.Mode, _stop.Token); break;
                case LaunchGameRequest l: await LaunchAsync(l); break;
                case OpenStoreRequest o: await OpenStoreAsync(o); break;
                case StoreDoneRequest: if (_storeNeedsExplorer) { _storeNeedsExplorer = false; if (_modes.Mode == OperatingMode.Gaming) await _shell.StopDesktopShellAsync(_stop.Token); } break;
                case StopGameRequest s: if (_game is { } running) GameProcesses.Stop(running.Processes, s.Force); break;
                case PowerRequest p: _log.Info($"Power: {p.Action}"); Power.Do(p.Action); break;
                case ReloadBindingsRequest: _input.Watch(LoadBindings()); break;
                case LearnButtonRequest:
                    Run(async () =>
                    {
                        var button = await _input.LearnAsync(TimeSpan.FromSeconds(8));
                        await client.SendAsync(new ButtonLearned(button, button is null ? null : InputSources.Describe(button)), _stop.Token);
                    });
                    break;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _log.Error($"{message.GetType().Name} failed", e);
            await client.SendAsync(new RequestFailed(e.Message), _stop.Token);
        }
    }

    async Task LaunchAsync(LaunchGameRequest request)
    {
        if (_game is { } current) throw new InvalidOperationException($"{current.Title} is still running. Close it first.");
        _log.Info($"Launching {request.Title}: {request.Launch.Kind} {request.Launch.Target}");
        var (pid, hiddenExplorer) = await StartAsync(request.Launch);
        // Without a folder or a process there is nothing to watch, so the game is started but not tracked.
        if (request.Launch.ProcessRoot is null && pid is null) return;
        _game = new(request.GameKey, request.Title, request.Launch.ProcessRoot, pid);
        await BroadcastAsync(new GameStarted(request.GameKey, request.Title));
        Run(() => TrackAsync(_game, hiddenExplorer));
    }

    async Task<(int? ProcessId, bool HiddenExplorer)> StartAsync(LaunchSpec launch)
    {
        try { return (GameProcesses.Start(launch), false); }
        catch (Exception e) when (launch.Kind == LaunchKind.PackagedApp && !_shell.IsDesktopShellRunning)
        {
            // Some packaged apps need parts of the desktop that only Explorer provides.
            _log.Info($"Packaged app refused to start ({e.Message}); retrying with Explorer in the background");
            var hidden = await _shell.StartHiddenExplorerAsync(_stop.Token);
            return (GameProcesses.Start(launch), hidden);
        }
    }

    bool _storeNeedsExplorer;
    async Task OpenStoreAsync(OpenStoreRequest request)
    {
        _log.Info($"Opening {request.Name}: {request.Launch.Target} {request.Launch.Arguments}");
        _storeNeedsExplorer |= (await StartAsync(request.Launch)).HiddenExplorer;
    }

    async Task TrackAsync(RunningGame game, bool hiddenExplorer)
    {
        var tracker = new GameSessionTracker(DateTimeOffset.UtcNow);
        try
        {
            while (tracker.Current is GameSessionTracker.Status.Waiting or GameSessionTracker.Status.Running)
            {
                await Task.Delay(2000, _stop.Token);
                tracker.Observe(game.Processes.Count > 0, DateTimeOffset.UtcNow);
            }
        }
        finally { _game = null; }
        _log.Info($"{game.Title}: {tracker.Current}, played {tracker.Played.TotalMinutes:0.0} min");
        await BroadcastAsync(new GameEnded(game.Key, tracker.Played.TotalSeconds));
        if (hiddenExplorer && _modes.Mode == OperatingMode.Gaming) await _shell.StopDesktopShellAsync(_stop.Token);
    }

    async Task BroadcastAsync(SessionMessage message)
    {
        MessageChannel[] all;
        lock (_clients) all = [.. _clients];
        foreach (var c in all) try { await c.SendAsync(message, _stop.Token); } catch (Exception e) when (e is IOException or ObjectDisposedException) { }
    }

    void Run(Func<Task> work) => Task.Run(async () =>
    {
        try { await work(); } catch (OperationCanceledException) { } catch (Exception e) { _log.Error("Background work", e); }
    });
}
