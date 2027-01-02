using System.Diagnostics;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Input;
using Nightglass.Core.Library;
using Nightglass.Core.Modes;
using Nightglass.Platform.Linux;

var paths = Begin.Here();
var log = new Log(paths.Logs, "session");
AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Error("Session crashed", e.ExceptionObject as Exception);
return await new SessionHost(paths, log, args.Contains("--software")).RunAsync();

/// <summary>
/// The program that LAUNCHR's session runs. It has no interface of its own: it watches the launcher, reads the buttons and
/// starts games, so all of that survives a launcher crash. When it ends, the session ends.
/// </summary>
sealed class SessionHost(AppPaths paths, Log log, bool software)
{
    static readonly TimeSpan LauncherStartLimit = TimeSpan.FromSeconds(45);
    /// <summary>Proton prepares itself before the first start of a game, and Steam may bring it first.</summary>
    static readonly TimeSpan GameStartLimit = TimeSpan.FromMinutes(12);
    readonly CrashPolicy _crashes = new(TimeProvider.System);
    readonly BootGuard _guard = new(paths.BootState);
    readonly InputRouter _router = new(BindingSet.Default());
    readonly List<MessageChannel> _clients = [];
    readonly TaskCompletionSource<int> _end = new(TaskCreationOptions.RunContinuationsAsynchronously);
    TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    MessageChannel? _launcher;
    Process? _process;
    RunningGame? _game;
    volatile bool _leaving;
    volatile Action<string>? _learn;
    readonly Uinput _keys = new(log.Info);

    sealed record RunningGame(string Key, string Title, string? Folder, int? ProcessId)
    {
        public List<int> Processes => Folder is not null ? Nightglass.Platform.Linux.Processes.Under(Folder) : ProcessId is { } id && Nightglass.Platform.Linux.Processes.IsAlive(id) ? [id] : [];
    }

    public async Task<int> RunAsync()
    {
        log.Info($"LAUNCHR session on {SystemControls.Model}");
        _router.Triggered += a => Run(() => OnActionAsync(a));
        _router.KeyMoved += _keys.Hold;
        _router.Load(LoadBindings());
        _router.OwnButtons = SystemControls.Device.Buttons.Count > 0;
        if (SystemControls.Device.Buttons.Count > 0) _keys.PrepareKeys(); // the window system needs a moment to notice a new keyboard
        new Thread(ReadButtons) { IsBackground = true, Name = "Buttons" }.Start();
        _ = AcceptAsync();
        if (_guard.TryBegin()) StartLauncher();
        else { log.Error("Gaming Mode failed to start twice in a row; starting on the desktop"); await LeaveAsync(OperatingMode.Desktop); }
        var code = await _end.Task;
        _leaving = true;
        EndLauncher();
        return code;
    }

    // ---- The launcher

    void StartLauncher()
    {
        // Downloads that an earlier launcher left behind would go on unseen.
        Processes.Signal(Processes.Under(paths.Tools), force: false);
        var ready = _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Nightglass.Launcher.Linux")) { UseShellExecute = false };
        if (software) info.ArgumentList.Add("--software");
        if (_game is not null) { info.ArgumentList.Add("--behind"); log.Info("The launcher starts out of sight, because a game is running"); }
        Process p;
        try { p = _process = Process.Start(info)!; }
        catch (System.ComponentModel.Win32Exception e) { log.Error("The launcher cannot start", e); Run(() => LeaveAsync(OperatingMode.Desktop)); return; }
        Run(async () =>
        {
            await p.WaitForExitAsync();
            if (_leaving) return;
            log.Error($"The launcher ended with {p.ExitCode}");
            if (_crashes.OnCrash() is { } delay) { await Task.Delay(delay); StartLauncher(); }
            else await LeaveAsync(OperatingMode.Desktop);
        });
        // A launcher that runs but never shows its interface is as bad as one that crashed.
        Run(async () =>
        {
            if (await Task.WhenAny(ready.Task, Task.Delay(LauncherStartLimit)) == ready.Task || p.HasExited) return;
            log.Error("The launcher did not become ready in time");
            p.Kill();
        });
    }
    void EndLauncher() { try { _process?.Kill(); } catch (InvalidOperationException) { } }

    /// <summary>The desktop is a session of its own, as on SteamOS. A small part of the system with more rights changes over.</summary>
    async Task LeaveAsync(OperatingMode mode)
    {
        if (mode == OperatingMode.Gaming) return;
        if (_game is { } g) throw new InvalidOperationException($"{g.Title} is still running. Close it first.");
        log.Info("Going to the desktop");
        var a = await Tool.RunAsync("systemctl", ["--no-ask-password", "start", "--no-block", "launchr-session@desktop.service"]);
        if (a.Ok) return;
        log.Error("The desktop did not open: " + a.Errors.Trim());
        if (_ready.Task.IsCompleted) throw new InvalidOperationException("Desktop Mode could not start, so you are still in Gaming Mode.");
        _end.TrySetResult(1);
    }

    // ---- Buttons

    BindingSet LoadBindings() => BindingSet.Load(paths.Bindings);

    void ReadButtons()
    {
        var input = new Evdev(keys: true, log.Info, SystemControls.Device.LegionGoS ? KnownPads.LegionL : KnownPads.Guide);
        var power = 0L;
        void Down(string b)
        {
            if (_learn is { } learn) { if (b is not (KnownPads.Guide or KnownPads.LegionL) || b == KnownPads.LegionL && !SystemControls.Device.LegionGoS) learn(b); return; } // the guide button may be the first half of the second one
            switch (b)
            {
                case "key:5F": power = Environment.TickCount64; return;
                case "key:AF": Volume("5%+"); return;
                case "key:AE": Volume("5%-"); return;
                case "key:AD": Run(() => Tool.RunAsync("wpctl", ["set-mute", "@DEFAULT_AUDIO_SINK@", "toggle"])); return;
            }
            _router.Press(b, DateTimeOffset.UtcNow);
        }
        void Up(string b)
        {
            if (b is KnownPads.Guide or KnownPads.LegionL && _learn is { } learn) { learn(b); return; }
            if (b != "key:5F") { _router.Release(b, DateTimeOffset.UtcNow); return; }
            if (power == 0) return;
            var held = Environment.TickCount64 - power; power = 0;
            // A short press sleeps, a longer one asks.
            Run(() => held < 900 ? PowerAsync(PowerAction.Sleep) : OnActionAsync(SystemAction.PowerMenu));
        }
        var combo = new QuickCombo(Down, Up, () => _router.ReleaseAll("pad:"));
        while (!_leaving)
        {
            try { input.Poll(combo.Down, combo.Up, combo.Lost); _router.Tick(DateTimeOffset.UtcNow); }
            catch (Exception e) { log.Error("Buttons", e); Thread.Sleep(1000); }
            Thread.Sleep(16);
        }
    }
    void Volume(string step) => Run(() => Tool.RunAsync("wpctl", ["set-volume", "-l", "1.0", "@DEFAULT_AUDIO_SINK@", step]));

    async Task<string?> LearnAsync()
    {
        var found = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        await Task.Delay(400); // let go of the button that opened this screen
        _learn = b => found.TrySetResult(b);
        try { return await found.Task.WaitAsync(TimeSpan.FromSeconds(8)); } catch (TimeoutException) { return null; } finally { _learn = null; }
    }

    async Task OnActionAsync(SystemAction action)
    {
        log.Info($"Button action {action}");
        switch (action)
        {
            case SystemAction.GamingMode: break;
            case SystemAction.ToggleMode or SystemAction.DesktopMode:
                try { await LeaveAsync(OperatingMode.Desktop); } catch (InvalidOperationException e) { if (_launcher is { } asked) await asked.SendAsync(new RequestFailed(e.Message)); }
                break;
            default: if (_launcher is { } l) await l.SendAsync(new ActionTriggered(action)); break;
        }
    }

    async Task PowerAsync(PowerAction action)
    {
        log.Info($"Power: {action}");
        var verb = action switch { PowerAction.Sleep => "suspend", PowerAction.Restart => "reboot", PowerAction.ShutDown => "poweroff", _ => throw new NotSupportedException("Linux does not have this") };
        var a = await Tool.RunAsync("systemctl", ["--no-ask-password", verb], 30);
        if (!a.Ok) throw new InvalidOperationException(a.Errors.Trim());
    }

    // ---- Messages

    async Task AcceptAsync()
    {
        using var server = SessionSocket.Listen();
        while (!_leaving) { var s = await server.AcceptAsync(); Run(() => ServeAsync(new(new System.Net.Sockets.NetworkStream(s, true)))); }
    }

    async Task ServeAsync(MessageChannel client)
    {
        lock (_clients) _clients.Add(client);
        try { while (await client.ReceiveAsync() is { } message) await HandleAsync(client, message); }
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
                    if (r.ProcessId != _process?.Id) break;
                    _launcher = client;
                    _ready.TrySetResult();
                    _guard.ConfirmHealthy();
                    log.Info("Launcher is ready");
                    if (_game is { } g) await client.SendAsync(new GameStarted(g.Key, g.Title)); // first, or the launcher would come in front of it
                    await client.SendAsync(new ModeChanged(OperatingMode.Gaming));
                    break;
                case SwitchModeRequest s: await LeaveAsync(s.Mode); break;
                case LaunchGameRequest l: await LaunchAsync(l); break;
                case OpenStoreRequest o: log.Info($"Opening {o.Name}: {o.Launch.Target} {o.Launch.Arguments}"); Processes.Start(o.Launch); break;
                case StoreDoneRequest: break;
                case StopGameRequest s: if (_game is { } running) Stop(running, s.Force); break;
                case PowerRequest p: await PowerAsync(p.Action); break;
                case ReloadBindingsRequest: _router.Load(LoadBindings()); break;
                case LearnButtonRequest: Run(async () => { var b = await LearnAsync(); await client.SendAsync(new ButtonLearned(b, b is null ? null : Evdev.Describe(b))); }); break;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.Error($"{message.GetType().Name} failed", e);
            await client.SendAsync(new RequestFailed(e.Message));
        }
    }

    async Task LaunchAsync(LaunchGameRequest request)
    {
        if (_game is { } current) throw new InvalidOperationException($"{current.Title} is still running. Close it first.");
        log.Info($"Launching {request.Title}: {request.Launch.Kind} {request.Launch.Target}");
        var pid = Processes.Start(request.Launch);
        // Without a folder or a process there is nothing to watch, so the game is started but not tracked.
        if (request.Launch.ProcessRoot is null && pid is null) return;
        var game = _game = new(request.GameKey, request.Title, request.Launch.ProcessRoot, pid);
        await BroadcastAsync(new GameStarted(request.GameKey, request.Title));
        Run(() => TrackAsync(game));
    }

    void Stop(RunningGame game, bool force)
    {
        var all = Processes.WithChildren(game.Processes);
        log.Info($"Closing {game.Title}{(force ? " by force" : "")}: {all.Count} processes");
        if (force) { Processes.Signal(all, force: true); return; }
        var asked = 0;
        try { asked = (_windows ??= new(log.Info, watchOnly: true)).CloseWindows(all); } catch (IOException e) { log.Error("Windows", e); }
        if (asked == 0) Processes.Signal(all, force: false);
    }
    GameWindows? _windows;

    async Task TrackAsync(RunningGame game)
    {
        var tracker = new GameSessionTracker(DateTimeOffset.UtcNow, GameStartLimit);
        try
        {
            while (tracker.Current is GameSessionTracker.Status.Waiting or GameSessionTracker.Status.Running)
            {
                await Task.Delay(2000);
                tracker.Observe(game.Processes.Count > 0, DateTimeOffset.UtcNow);
            }
        }
        finally { _game = null; }
        log.Info($"{game.Title}: {tracker.Current}, played {tracker.Played.TotalMinutes:0.0} min");
        await BroadcastAsync(new GameEnded(game.Key, tracker.Played.TotalSeconds));
    }

    async Task BroadcastAsync(SessionMessage message)
    {
        MessageChannel[] all;
        lock (_clients) all = [.. _clients];
        foreach (var c in all) try { await c.SendAsync(message); } catch (Exception e) when (e is IOException or ObjectDisposedException) { }
    }

    void Run(Func<Task> work) => Task.Run(async () => { try { await work(); } catch (OperationCanceledException) { } catch (Exception e) { log.Error("Background work", e); } });
}
