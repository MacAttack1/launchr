using Nightglass.Core.Library;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Nightglass.Core.Infrastructure;
using Nightglass.Core.Stores;
using Nightglass.Core.Updates;
namespace Nightglass.Tests;

sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddYears(56); public override DateTimeOffset GetUtcNow() => Now; }
sealed class FakeFeed : IUpdatePlatform
{
    public string? Answer; public byte[] Package = []; public Exception? Error; public int Checks;
    public List<(string From, string To)> Moves = [];
    public Task<string?> GetLatestReleaseAsync(CancellationToken ct) { Checks++; return Error is null ? Task.FromResult(Answer) : Task.FromException<string?>(Error); }
    public Task DownloadAsync(Uri from, string to, long size, Action<double> progress, CancellationToken ct) { progress(.5); File.WriteAllBytes(to, Package); return Task.CompletedTask; }
    public void ReplaceAtRestart(string from, string to) => Moves.Add((from, to));
}

public sealed class UpdateTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("ng-update").FullName;
    readonly Clock _clock = new();
    readonly FakeFeed _feed = new();
    static readonly string[] Programs = ["Nightglass.Session.exe", "Nightglass.Launcher.exe", "Nightglass.Service.exe", "Nightglass.Setup.exe"];
    public void Dispose() => Directory.Delete(_dir, true);
    string Install => Path.Combine(_dir, "install");
    UpdateFiles Files => new(Path.Combine(_dir, "shared"), Path.Combine(_dir, "protected"));
    Updater Make(string current = "0.2.0")
    {
        Directory.CreateDirectory(Install);
        foreach (var p in Programs) File.WriteAllText(Path.Combine(Install, p), p.Contains("Setup") ? "same" : "old");
        return new(Files, Install, Version.Parse(current), _feed, _clock, _ => { });
    }

    static string Json(string tag = "v0.3.0", string? name = null, string? url = null, string? digest = null, long size = 10, bool pre = false) => JsonSerializer.Serialize(new
    {
        tag_name = tag, draft = false, prerelease = pre, body = "- New", assets = new[] { new { name = name ?? $"{Product.Name}-{tag.TrimStart('v')}.zip", size, digest = digest ?? "sha256:" + new string('a', 64), browser_download_url = url ?? $"https://github.com/{Product.Repositories[0]}/releases/download/{tag}/x.zip" } }
    });
    void Publish(bool complete = true, bool damaged = false)
    {
        using var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, true))
            foreach (var p in complete ? Programs : Programs[..2]) { using var w = new StreamWriter(z.CreateEntry($"{Product.Name}-0.3.0/app/{p}").Open()); w.Write(p.Contains("Setup") ? "same" : "new"); }
        _feed.Package = m.ToArray();
        _feed.Answer = Json(size: _feed.Package.Length, digest: "sha256:" + Convert.ToHexString(SHA256.HashData(_feed.Package)).ToLowerInvariant());
        if (damaged) _feed.Package[20] ^= 1;
    }

    [Fact] public void Only_a_newer_release_from_this_project_with_a_checksum_counts()
    {
        var now = new Version(0, 2, 0);
        Assert.Equal(new Version(0, 3, 0), Release.Read(Json(), now)!.Version);
        Assert.Null(Release.Read(Json("v0.2.0"), now));
        Assert.Null(Release.Read(Json("v0.1.9"), now));
        Assert.Null(Release.Read(Json(pre: true), now));
        Assert.Null(Release.Read(Json(name: "other.zip"), now));
        Assert.Null(Release.Read(Json(digest: "md5:1"), now));
        foreach (var home in new[] { "MacAttack1/nightglass", "MacAttack1/LAUNCHR", "macattack1/launchr" }) Assert.NotNull(Release.Read(Json(url: $"https://github.com/{home}/releases/download/v0.3.0/LAUNCHR-0.3.0.zip"), now)); // before and after the repository is renamed
        Assert.Null(Release.Read(Json(name: "Nightglass-0.3.0.zip"), now)); // the one for devices from before the new name
        Assert.Null(Release.Read(Json(url: "https://github.com/someone/else/releases/download/v0.3.0/x.zip"), now));
        Assert.Null(Release.Read("{}", now));
    }

    [Fact] public async Task Waits_then_prepares_and_changes_nothing_before_the_restart()
    {
        Publish();
        var u = Make();
        await u.TickAsync(default); Assert.Equal(0, _feed.Checks);
        _clock.Now += Updater.FirstCheck;
        await u.TickAsync(default);
        Assert.Equal((UpdateState.Ready, "0.3.0", "- New"), (Files.Status.State, Files.Status.Version, Files.Status.Notes));
        Assert.Equal(3, _feed.Moves.Count); // the setup program did not change
        Assert.Equal("old", File.ReadAllText(Path.Combine(Install, "Nightglass.Session.exe")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(Files.Previous, "Nightglass.Session.exe")));
        _clock.Now += Updater.Interval; await u.TickAsync(default); Assert.Equal(1, _feed.Checks); // waits for the restart

        Make("0.3.0").Settle(_clock.Now);
        Assert.Equal((UpdateState.UpToDate, "- New"), (Files.Status.State, Files.Status.Notes));
        Assert.Empty(Directory.GetDirectories(Files.Folder, "new-*"));
    }

    [Fact] public async Task A_restart_that_did_not_install_is_noticed_and_a_service_restart_is_not_mistaken_for_one()
    {
        Publish(); Files.RequestCheck(); await Make().TickAsync(default);
        Make().Settle(_clock.Now.AddHours(-1)); Assert.Equal(UpdateState.Ready, Files.Status.State);
        Make().Settle(_clock.Now.AddHours(1)); Assert.Equal(UpdateState.Failed, Files.Status.State);
    }

    [Fact] public async Task Damaged_and_incomplete_downloads_are_refused()
    {
        Publish(damaged: true); Files.RequestCheck(); await Make().TickAsync(default);
        Assert.Equal((UpdateState.Failed, "damaged"), (Files.Status.State, Files.Status.Message));
        Publish(complete: false); Files.RequestCheck(); await Make().TickAsync(default);
        Assert.Equal(UpdateState.Failed, Files.Status.State);
        Assert.Empty(_feed.Moves);
    }

    [Fact] public async Task Private_offline_and_switched_off()
    {
        Files.RequestCheck(); await Make().TickAsync(default); Assert.Equal(UpdateState.Unavailable, Files.Status.State);
        _feed.Error = new HttpRequestException("x"); Files.RequestCheck(); await Make().TickAsync(default); Assert.Equal("offline", Files.Status.Message);
        Files.Automatic = false; var u = Make(); _clock.Now += Updater.Interval; await u.TickAsync(default); Assert.Equal(2, _feed.Checks);
        Files.RequestCheck(); await u.TickAsync(default); Assert.Equal(3, _feed.Checks); // asking still works
    }

    [Fact] public void Store_packages_belong_to_known_stores() =>
        Assert.All(StorePackages.Winget, p => { Assert.Contains(p.Key, new[] { "steam", "epic", "gog", "ubisoft", "ea", "battlenet", "amazon", "itch", "rockstar" }); Assert.Contains('.', p.Value); });
}

public class GameInfoTests
{
    [Fact] public void News_becomes_plain_text()
    {
        Assert.Equal("Storms\nThe sea is rougher.\n\n• New harbour\n• Ice [soon]", SteamPages.Plain("[h1]Storms[/h1][p]The sea is [b]rougher[/b].[/p]\n[img]{STEAM_CLAN_IMAGE}/1/a.png[/img][list][*]New harbour[*]Ice \\[soon][/list]"));
        Assert.Equal("Lamps & oil", SteamPages.Plain("<script>alert(1)</script><p>Lamps &amp; <a href=\"x\">oil</a></p>"));
    }
    [Fact] public void Missing_details_are_no_error()
    {
        Assert.Null(SteamPages.ReadDetails("""{"5":{"success":false}}""", "5"));
        Assert.Null(SteamPages.ReadDetails("null", "5"));
        Assert.Empty(SteamPages.ReadDetails("""{"5":{"success":true,"data":{"name":"x"}}}""", "5")!.Pictures);
        Assert.Empty(SteamPages.ReadNews("{}", "5"));
        Assert.Null(SteamPages.ReadPlayers("""{"response":{"result":42}}"""));
    }
}
