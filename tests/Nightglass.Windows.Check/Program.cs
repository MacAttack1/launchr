using System.Runtime.InteropServices;
using Nightglass.Core.Infrastructure;
using Nightglass.Platform.Windows;

// Runs on a real Windows with the service installed: draws like a game, and asks the service how fast it draws.
if (args is ["draw"]) return Game.Run(TimeSpan.FromSeconds(60)) > 0 ? 0 : 1;
if (args is ["sounds"])
{
    // The decoders of this Windows, with a tone of 440 Hz in every kind of file.
    var bad = 0;
    foreach (var file in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "sounds")).Order())
        try
        {
            var (samples, rate, channels) = SoundFile.ReadAll(file, 10);
            var turns = 0; for (var i = rate / 4 * channels; i < Math.Min(samples.Length, rate / 4 * 5 * channels); i += channels) if (samples[i - channels] < 0 && samples[i] >= 0) turns++;
            var seconds = (double)samples.Length / channels / rate; var pitch = turns; // in one second from the middle
            using var again = new SoundFile(file); var some = new short[1000]; var first = again.Read(some); while (again.Read(some) > 0) { } again.Rewind();
            var good = seconds is > 1.4 and < 1.7 && pitch is > 430 and < 450 && again.Read(some) == first; if (!good) bad++;
            Console.WriteLine($"{Path.GetFileName(file)}: {seconds:0.00} s, {rate} Hz, {channels} channels, tone {pitch:0} Hz, {(good ? "good" : "WRONG")}");
        }
        catch (IOException e) { bad++; Console.WriteLine($"{Path.GetFileName(file)}: {e.Message}"); }
    using var player = new MusicPlayer(m => Console.WriteLine("player: " + m));
    player.Play(new(Nightglass.Core.Themes.Tune.Depths, null, .7)); Thread.Sleep(5000); player.Play(null); Thread.Sleep(1500);
    return bad == 0 ? 0 : 1;
}
if (args is ["report", var folder])
{
    var paths = new Nightglass.Core.Infrastructure.AppPaths(folder); var file = Report.Save(folder, paths, new SystemControls(paths, Console.WriteLine).Describe());
    using var zip = System.IO.Compression.ZipFile.OpenRead(file); var all = new List<string>();
    foreach (var e in zip.Entries) { using var s = new StreamReader(e.Open()); var text = s.ReadToEnd(); all.Add(text); Console.WriteLine($"== {e.FullName}, {text.Length}"); if (!e.FullName.Contains('/')) Console.WriteLine(text[..Math.Min(text.Length, 900)]); }
    return zip.Entries.Count >= 3 && !all.Any(t => t.Contains(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) ? 0 : 1;
}
if (args is ["taskbar"])
{
    // Explorer leaves, comes back by itself as it may in Gaming Mode, and its taskbar goes again. Then a window of another program is found and closed.
    var explorer = new ExplorerShell(Console.WriteLine); var ok = true;
    void Say(string what, bool good) { Console.WriteLine($"{(good ? "ok   " : "WRONG")} {what}: runs {explorer.IsRunning}, taskbar {explorer.TaskbarShows}"); ok &= good; }
    Say("desktop", await explorer.StartAsync(default) && explorer.TaskbarShows);
    explorer.HideTaskbar(); await Task.Delay(500); Say("hidden", explorer is { IsRunning: true, TaskbarShows: false });
    Say("shown again", await explorer.StartAsync(default) && explorer.TaskbarShows);
    Say("closed", await explorer.StopAsync(default) && !explorer.TaskbarShows); await Task.Delay(3000); Console.WriteLine($"after 3 s: runs {explorer.IsRunning}");
    Say("for a game", await explorer.StartHiddenAsync(default) && explorer.Hidden); await Task.Delay(4000); Console.WriteLine($"after 4 s: taskbar {explorer.TaskbarShows}");
    explorer.HideTaskbar(); await Task.Delay(500); Say("still hidden", !explorer.TaskbarShows);
    Say("desktop again", await explorer.StartAsync(default) && explorer is { TaskbarShows: true, Hidden: false });
    using var other = System.Diagnostics.Process.Start("charmap.exe")!; for (var i = 0; i < 40 && other.MainWindowHandle == 0; i++) { await Task.Delay(500); other.Refresh(); } // a busy machine takes its time
    Console.WriteLine($"window {other.MainWindowHandle}"); await Task.Delay(1000);
    Say($"program \"{StoreWindows.GameIn(other.MainWindowHandle)}\"", StoreWindows.GameIn(other.MainWindowHandle) is not null);
    StoreWindows.Close(other.MainWindowHandle, false); Say("program closed", other.WaitForExit(5000));
    return ok ? 0 : 1;
}
if (args is ["files", var place])
{
    // A file and a folder go into the Recycle Bin, what is not there is refused, and the question what plays is answered without an error.
    var device = new SystemControls(new Nightglass.Core.Infrastructure.AppPaths(place), Console.WriteLine); Directory.CreateDirectory(Path.Combine(place, "folder"));
    var bin = Path.Combine(Path.GetPathRoot(Path.GetFullPath(place))!, "$Recycle.Bin", System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value);
    int Kept() => Directory.Exists(bin) ? Directory.GetFileSystemEntries(bin, "$I*").Length : 0;
    var file = Path.Combine(place, "recycle me.txt"); File.WriteAllText(file, "x"); File.WriteAllText(Path.Combine(place, "folder", "inside.txt"), "x"); var before = Kept();
    var (a, b, c) = (device.Recycle(file), device.Recycle(Path.Combine(place, "folder")), device.Recycle(Path.Combine(place, "nothing")));
    var gone = !File.Exists(file) && !Directory.Exists(Path.Combine(place, "folder")); var errors = new List<string>();
    var plays = await new SystemControls(new Nightglass.Core.Infrastructure.AppPaths(place), errors.Add).PlayingAsync();
    Console.WriteLine($"file {a}, folder {b}, nothing {c}, gone {gone}, kept {Kept() - before}; plays {plays?.ToString() ?? "nothing"}; {string.Join("; ", errors)}");
    return a && b && !c && gone && Kept() - before == 2 ? 0 : 1;
}
if (args is ["buttons"])
{
    // This machine has no power modes of Lenovo, so the service has to say exactly that, and to nothing else has it an answer.
    string? Ask(string line)
    {
        using var pipe = new System.IO.Pipes.NamedPipeClientStream(".", Nightglass.Core.Device.DevicePower.Pipe, System.IO.Pipes.PipeDirection.InOut, System.IO.Pipes.PipeOptions.Asynchronous);
        pipe.Connect(3000); pipe.Write(System.Text.Encoding.ASCII.GetBytes(line + "\n")); using var r = new StreamReader(pipe);
        try { return r.ReadLine(); } catch (IOException) { return null; }
    }
    var (one, two, three) = (Ask("?"), Ask("3"), Ask("9")); Console.WriteLine($"power: {one} {two} [{three}]");
    // A button that stands for a key, and the volume keys, through Windows and back.
    var router = new Nightglass.Core.Input.InputRouter(new([new(Nightglass.Contracts.SystemAction.Home, ["key:7C"])]));
    var (home, steps) = (0, new List<int>()); router.Triggered += _ => home++;
    using var input = new InputSources(router, m => Console.WriteLine("input: " + m)); input.Volume += s => { lock (steps) steps.Add(s); };
    input.Watch(new([new(Nightglass.Contracts.SystemAction.Home, ["key:7C"])])); input.Start(); Thread.Sleep(500);
    void Tap(string key, int ms) { InputSources.MoveKey(key, true); Thread.Sleep(ms); InputSources.MoveKey(key, false); Thread.Sleep(150); }
    Tap("7C", 100); Tap("AD", 100); Tap("AF", 100); Tap("AE", 1000);
    Console.WriteLine($"home {home}, volume {string.Join(' ', steps)}; device {ThisDevice.Model}");
    return one == "-" && two == "-" && three is null && home == 1 && steps is [0, 1, -1, -1, ..] ? 0 : 1;
}
var frames = 0; var answers = 0; double sum = 0;
var feed = new FrameFeed(m => Console.WriteLine("feed: " + m));
feed.Arrived += (_, t) => { answers++; frames += t.Length; sum += t.Sum(); };
Nightglass.Core.Performance.SensorReading? sensors = null; var read = 0;
feed.Sensed += r => { sensors = r; read++; };
feed.Watch(Environment.ProcessId);
var shown = Game.Run(TimeSpan.FromSeconds(12));
Console.WriteLine($"state {feed.State}, {read} sensor readings, last {sensors}");
feed.Stop();
Console.WriteLine($"{shown} frames drawn, {answers} answers with {frames} frames, {(sum > 0 ? frames * 1000 / sum : 0):0.0} frames per second");
var system = new SystemControls(new AppPaths(Path.Combine(Path.GetTempPath(), "nightglass-check")), Console.WriteLine);
await Task.Delay(1100);
Console.WriteLine(system.Sample());
return frames > shown / 2 && read > 0 && (args is not ["driver"] || sensors is { Driver: true }) ? 0 : 1;

/// <summary>A window with a DXGI swap chain on Windows' software renderer, so it works without a graphics card.</summary>
static unsafe class Game
{
    [StructLayout(LayoutKind.Sequential)] struct DESC { public uint width, height, refresh, refreshDown; public int format, order, scaling; public uint samples, quality, usage, buffers; public nint window; public int windowed, effect; public uint flags; }
    [DllImport("d3d11")] static extern int D3D11CreateDeviceAndSwapChain(nint adapter, int driver, nint module, uint flags, nint levels, uint count, uint sdk, ref DESC desc, out nint chain, out nint device, out int level, out nint context);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint CreateWindowEx(int ex, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint data);
    [DllImport("user32")] static extern bool PeekMessage(out MSG m, nint w, uint a, uint b, uint remove);
    [DllImport("user32")] static extern nint DispatchMessage(ref MSG m);
    [StructLayout(LayoutKind.Sequential)] struct MSG { public nint w; public uint m; public nint a, b; public uint t; public int x, y; }

    public static int Run(TimeSpan time)
    {
        var window = CreateWindowEx(0, "STATIC", "Check", 0x90000000, 0, 0, 640, 480, 0, 0, 0, 0);
        var d = new DESC { width = 640, height = 480, format = 28, samples = 1, usage = 0x20, buffers = 2, window = window, windowed = 1, effect = 4 };
        var hr = D3D11CreateDeviceAndSwapChain(0, 5, 0, 0, 0, 0, 7, ref d, out var chain, out _, out _, out _);
        if (hr != 0) throw new COMException("No swap chain", hr);
        var present = (delegate* unmanaged[Stdcall]<nint, uint, uint, int>)(*(nint**)chain)[8];
        var clock = System.Diagnostics.Stopwatch.StartNew(); var n = 0;
        while (clock.Elapsed < time) { while (PeekMessage(out var m, 0, 0, 0, 1)) DispatchMessage(ref m); present(chain, 0, 0); n++; Thread.Sleep(15); }
        return n;
    }
}
