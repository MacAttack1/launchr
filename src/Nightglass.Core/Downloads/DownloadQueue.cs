using System.Text.Json.Serialization;
using Nightglass.Contracts;
using Nightglass.Core.Infrastructure;
namespace Nightglass.Core.Downloads;

public enum DownloadState { Waiting, Running, Paused, Failed, Done }
/// <summary>What happens to the running download at the moment.</summary>
public enum DownloadPhase { Preparing, Downloading, Installing }
public enum DownloadProblem { SignIn, Space, NotStarted, Other }

/// <summary>One game in the queue. Kept on disk, so it goes on after a restart.</summary>
public sealed class DownloadItem
{
    public string StoreId { get; set; } = "";
    public string GameId { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>The key of the library entry, to find its picture.</summary>
    public string GameKey { get; set; } = "";
    /// <summary>The drive or folder the user chose. The store decides about the rest of the path.</summary>
    public string Drive { get; set; } = "";
    /// <summary>The game's own folder, as soon as it is known.</summary>
    public string? Folder { get; set; }
    /// <summary>True for a game that was there before. Taking it out of the queue then keeps the game.</summary>
    public bool Update { get; set; }
    public DownloadState State { get; set; }
    public DownloadProblem? Problem { get; set; }
    public string? Detail { get; set; }
    public double? Fraction { get; set; }
    public long? Total { get; set; }
    public DateTimeOffset? Finished { get; set; }
    /// <summary>What only the store's own part of the program needs to know.</summary>
    public string? Note { get; set; }
    [JsonIgnore] public DownloadPhase Phase { get; set; }
    /// <summary>How far the installation after the download is, where the store tells.</summary>
    [JsonIgnore] public double? Installed { get; set; }
    [JsonIgnore] public double? Speed { get; set; }
    [JsonIgnore] public TimeSpan? Left { get; set; }
    [JsonIgnore] public int Tries { get; set; }
    [JsonIgnore] public DateTimeOffset NotBefore { get; set; }
    [JsonIgnore] public string Id => StoreId + ":" + GameId;
}

/// <param name="Fraction">0 to 1, or null while the size is not known.</param>
/// <param name="Speed">Bytes in a second.</param>
/// <param name="Phase">Null when the store does not say; it then follows from the numbers.</param>
/// <param name="Installed">0 to 1 for the installation after the download, or null while that is not known.</param>
public readonly record struct DownloadProgress(double? Fraction, long? Total = null, double? Speed = null, TimeSpan? Left = null, DownloadPhase? Phase = null, double? Installed = null);

public sealed class DownloadException(DownloadProblem problem, string detail) : Exception(detail) { public DownloadProblem Problem => problem; }
/// <summary>The download was taken away in the store itself.</summary>
public sealed class DownloadGoneException : Exception;

/// <summary>Gets the games of one store. Every download uses the account that the user signed in with, so the store checks ownership as always.</summary>
public interface IGameDownloader
{
    string StoreId { get; }
    /// <summary>Downloads, or goes on where it stopped. Returns when the game can be played. Cancelling means: stop now and keep what is there.</summary>
    Task RunAsync(DownloadItem item, Action<DownloadProgress> report, CancellationToken stop);
    /// <summary>Removes what an unfinished download left behind. Never called for an update.</summary>
    Task DiscardAsync(DownloadItem item);
    /// <summary>True when the store itself decides about downloading while a game runs.</summary>
    bool CaresForGames => false;
    /// <summary>Null when this part of the program did not install the game, so that its store must remove it.</summary>
    Func<Task>? Remover(StoreGame game);
}

/// <summary>Downloads one game after the other, in the order the user chose.</summary>
public sealed class DownloadQueue
{
    readonly string _path;
    readonly IReadOnlyDictionary<string, IGameDownloader> _stores;
    readonly Action<string> _log;
    readonly TimeProvider _time;
    readonly Lock _gate = new();
    readonly List<DownloadItem> _items;
    (DownloadItem Item, CancellationTokenSource Stop, Task Work)? _active;
    bool _held, _started;

    /// <summary>How long to wait before another try after a failure, for example while Wi-Fi comes back.</summary>
    public TimeSpan Pause { get; init; } = TimeSpan.FromSeconds(30);
    /// <summary>Whether the internet can be reached. Right after the device starts or wakes up, Wi-Fi is often not there yet.</summary>
    public Func<bool>? Online { get; init; }
    /// <summary>How long between two looks at the network.</summary>
    public TimeSpan Look { get; init; } = TimeSpan.FromSeconds(3);
    // Windows is not right about every network, so after this many looks a download is tried anyway.
    const int MostLooks = 60;
    int _looks; bool _looking;
    /// <summary>True while downloads wait for the network.</summary>
    public bool Offline { get { lock (_gate) return _looking; } }

    public DownloadQueue(string path, IEnumerable<IGameDownloader> stores, Action<string> log, TimeProvider? time = null)
    {
        (_path, _log, _time) = (path, log, time ?? TimeProvider.System);
        _stores = stores.ToDictionary(s => s.StoreId);
        _items = JsonStore.Load(path, () => new List<DownloadItem>());
        _items.RemoveAll(i => i.State == DownloadState.Done);
        foreach (var i in _items.Where(i => i.State == DownloadState.Running)) i.State = DownloadState.Waiting;
    }

    /// <summary>Raised on any thread. The argument is true when the list itself or a state changed, false for progress alone.</summary>
    public event Action<bool>? Changed;
    public event Action<DownloadItem>? Finished;
    public event Action<DownloadItem>? Failed;

    public IReadOnlyList<DownloadItem> Items { get { lock (_gate) return [.. _items]; } }
    public DownloadItem? Active { get { lock (_gate) return _active?.Item; } }
    /// <summary>True while a game runs and downloads wait for it.</summary>
    public bool Held { get { lock (_gate) return _held; } }
    public bool CanDownload(string storeId) => _stores.ContainsKey(storeId);
    public DownloadItem? Find(IEnumerable<StoreGame> sources) { var ids = sources.Select(s => s.StoreId + ":" + s.GameId).ToHashSet(); lock (_gate) return _items.FirstOrDefault(i => i.State != DownloadState.Done && ids.Contains(i.Id)); }
    public Func<Task>? Remover(StoreGame game) => _stores.GetValueOrDefault(game.StoreId)?.Remover(game);

    /// <summary>Called once the library is known. Until then nothing is downloaded.</summary>
    public void Start()
    {
        lock (_gate)
        {
            // What broke off before the device was switched off gets another chance. What the user paused stays paused.
            foreach (var i in _items.Where(i => i is { State: DownloadState.Failed, Problem: DownloadProblem.Other or DownloadProblem.NotStarted or null })) Renew(i);
            _started = true;
        }
        Changed?.Invoke(true);
        Next();
    }

    public DownloadItem Add(StoreGame game, string gameKey, string drive)
    {
        DownloadItem item;
        lock (_gate)
        {
            item = new() { StoreId = game.StoreId, GameId = game.GameId, Title = game.Title, GameKey = gameKey, Drive = drive, Update = game.Playable, Folder = game.Playable ? game.InstallDirectory : null };
            if (_items.FirstOrDefault(i => i.Id == item.Id) is { } known)
            {
                if (known.State is DownloadState.Waiting or DownloadState.Running) return known;
                if (known.State != DownloadState.Done) { item = known; Renew(item); }
                else { _items.Remove(known); _items.Add(item); }
            }
            else _items.Add(item);
            Save();
        }
        _log($"Queued {item.Title} from {item.StoreId}");
        Changed?.Invoke(true);
        Next();
        return item;
    }
    void Renew(DownloadItem i) { i.State = DownloadState.Waiting; i.Problem = null; i.Detail = null; i.Tries = 0; i.NotBefore = default; }

    public void Suspend(DownloadItem item) => Stop(item, DownloadState.Paused);
    public void Resume(DownloadItem item) { lock (_gate) { if (item.State is not (DownloadState.Paused or DownloadState.Failed)) return; Renew(item); Save(); } Changed?.Invoke(true); Next(); }

    /// <summary>Puts one download in front of all others. The one that was running continues after it.</summary>
    public void Now(DownloadItem item)
    {
        DownloadItem? other;
        lock (_gate)
        {
            if (!_items.Remove(item)) return;
            _items.Insert(0, item);
            if (item.State != DownloadState.Running) Renew(item);
            other = _active?.Item is { } a && a != item ? a : null;
            Save();
        }
        Changed?.Invoke(true);
        if (other is not null) Stop(other, DownloadState.Waiting); else Next();
    }
    public bool CanMove(DownloadItem item, int by) { lock (_gate) return Target(item, by) is not null; }
    // Only downloads that wait have an order; finished ones stay where they are.
    int? Target(DownloadItem item, int by)
    {
        if (item.State is DownloadState.Running or DownloadState.Done) return null;
        var line = _items.Where(i => i.State is not (DownloadState.Running or DownloadState.Done)).ToList();
        var at = line.IndexOf(item) + by;
        return at < 0 || at >= line.Count ? null : _items.IndexOf(line[at]);
    }
    public void Move(DownloadItem item, int by)
    {
        lock (_gate) { if (Target(item, by) is not { } to) return; _items.Remove(item); _items.Insert(to, item); Save(); }
        Changed?.Invoke(true);
    }

    /// <summary>Takes a download out. What was downloaded so far is deleted, unless the game was already installed.</summary>
    public async Task RemoveAsync(DownloadItem item)
    {
        await StopAsync(item, DownloadState.Paused);
        lock (_gate) { if (!_items.Remove(item)) return; Save(); }
        Changed?.Invoke(true);
        if (item is { Update: false, State: not DownloadState.Done } && _stores.GetValueOrDefault(item.StoreId) is { } store)
            try { await store.DiscardAsync(item); } catch (Exception e) { _log($"Leftovers of {item.Title}: {e.Message}"); }
        _log($"Removed {item.Title} from the queue");
        Next();
    }
    public void ClearFinished() { lock (_gate) { _items.RemoveAll(i => i.State == DownloadState.Done); Save(); } Changed?.Invoke(true); }

    /// <summary>A game started or ended.</summary>
    public void Hold(bool on)
    {
        DownloadItem? running;
        lock (_gate) { if (_held == on) return; _held = on; running = _active?.Item; }
        Changed?.Invoke(true);
        if (!on) Next();
        else if (running is not null && _stores.GetValueOrDefault(running.StoreId)?.CaresForGames != true) Stop(running, DownloadState.Waiting);
    }

    async void Stop(DownloadItem item, DownloadState then) { try { await StopAsync(item, then); } catch (Exception e) { _log($"Stopping {item.Title}: {e}"); } }
    async Task StopAsync(DownloadItem item, DownloadState then)
    {
        Task? work = null;
        lock (_gate)
        {
            if (item.State is DownloadState.Done or DownloadState.Failed && then == DownloadState.Paused && _active?.Item != item) return;
            item.State = then; item.Speed = null; item.Left = null;
            if (_active is { } a && a.Item == item) { work = a.Work; a.Stop.Cancel(); }
            Save();
        }
        Changed?.Invoke(true);
        if (work is not null) await work;
        Next();
    }

    void Next()
    {
        DownloadItem? item;
        TimeSpan? wait = null;
        var offline = false;
        lock (_gate)
        {
            if (_active is not null || !_started) return;
            var now = _time.GetUtcNow();
            var ready = _items.Where(i => i.State == DownloadState.Waiting && _stores.ContainsKey(i.StoreId) && (!_held || _stores[i.StoreId].CaresForGames)).ToList();
            item = ready.FirstOrDefault(i => i.NotBefore <= now);
            if (item is not null && Online?.Invoke() == false && _looks < MostLooks)
            {
                (item, offline) = (null, true);
                if (_looking) return; // one that looks is enough
                _looking = true;
            }
            else if (item is not null) { _looks = 0; _looking = false; }
            if (offline) { }
            else if (item is null) { if (ready.Count > 0) wait = ready.Min(i => i.NotBefore) - now; }
            else
            {
                (item.State, item.Phase, item.Installed) = (DownloadState.Running, DownloadPhase.Preparing, null);
                var stop = new CancellationTokenSource();
                var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var chosen = item;
                _active = (item, stop, Task.Run(async () => { await gate.Task; await WorkAsync(chosen, stop); }));
                Save();
                gate.SetResult();
            }
        }
        if (item is not null) Changed?.Invoke(true);
        else if (offline) { _log("Downloads wait for the network"); Changed?.Invoke(true); _ = LookAsync(); }
        else if (wait is { } w) _ = Later(w);
        async Task Later(TimeSpan t) { await Task.Delay(t + TimeSpan.FromMilliseconds(50), _time); Next(); }
    }

    async Task LookAsync()
    {
        while (true)
        {
            await Task.Delay(Look, _time);
            var there = Online?.Invoke() != false;
            lock (_gate)
            {
                if (!there && ++_looks < MostLooks) continue;
                _looking = false;
            }
            Changed?.Invoke(true);
            Next();
            return;
        }
    }

    async Task WorkAsync(DownloadItem item, CancellationTokenSource stop)
    {
        _log($"Downloading {item.Title} from {item.StoreId}");
        Action? tell = null;
        try
        {
            await _stores[item.StoreId].RunAsync(item, p =>
            {
                if (stop.IsCancellationRequested) return;
                (item.Fraction, item.Speed, item.Left) = (p.Fraction is { } f ? Math.Clamp(f, 0, 1) : item.Fraction, p.Speed, p.Left);
                item.Phase = p.Phase ?? (p.Fraction >= .999 ? DownloadPhase.Installing : p.Fraction is null && p.Speed is null ? DownloadPhase.Preparing : DownloadPhase.Downloading);
                item.Installed = p.Installed is { } done ? Math.Clamp(done, 0, 1) : null;
                if (p.Total is { } t) item.Total = t;
                Changed?.Invoke(false);
            }, stop.Token);
            lock (_gate) { item.State = DownloadState.Done; item.Fraction = 1; item.Finished = _time.GetLocalNow(); }
            _log($"{item.Title} is ready");
            tell = () => Finished?.Invoke(item);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { _log($"{item.Title}: stopped, {item.State}"); }
        catch (DownloadGoneException) { lock (_gate) _items.Remove(item); _log($"{item.Title} was taken away in its store"); }
        catch (Exception e)
        {
            var problem = (e as DownloadException)?.Problem ?? DownloadProblem.Other;
            _log($"{item.Title} failed: {(e is DownloadException ? e.Message : e)}");
            lock (_gate)
            {
                if (stop.IsCancellationRequested) { } // the user stopped it, which is why it failed
                else if (problem == DownloadProblem.Other && Online?.Invoke() == false) { item.State = DownloadState.Waiting; item.NotBefore = default; } // no fault of the download
                else if (problem == DownloadProblem.Other && ++item.Tries < 3) { item.State = DownloadState.Waiting; item.NotBefore = _time.GetUtcNow() + Pause * item.Tries; }
                else { (item.State, item.Problem, item.Detail) = (DownloadState.Failed, problem, e.Message); tell = () => Failed?.Invoke(item); }
            }
        }
        lock (_gate) { item.Speed = null; item.Left = null; _active = null; Save(); }
        stop.Dispose();
        Changed?.Invoke(true);
        tell?.Invoke();
        Next();
    }

    void Save() { try { JsonStore.Save(_path, _items); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log("The download list could not be saved: " + e.Message); } }
}
