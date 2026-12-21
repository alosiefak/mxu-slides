using MxU.Slides.Core.Updates;
using MxU.Slides.Core.Updates.Testing;

namespace MxU.Slides.Core.Tests.Updates;

/// <summary>
/// The whole update on this PC: a fake release feed on 127.0.0.1, a temp "install" folder with a
/// stand-in exe, and a stand-in for starting processes. Check → download → verify → stage →
/// apply → carry-over of Models → rollback when the new version never says it started.
/// </summary>
public sealed class UpdateFlowTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"MxU update test {Guid.NewGuid():N}");
    private readonly string install;
    private readonly string updates;

    public UpdateFlowTests()
    {
        install = Path.Combine(root, "Programs", "MxU Slides");
        updates = Path.Combine(root, "Local", "Updates");
        Directory.CreateDirectory(Path.Combine(install, "Models"));
        Directory.CreateDirectory(Path.Combine(install, "Fonts"));
        File.WriteAllText(Path.Combine(install, UpdateApplier.ExeName), "stand-in app 0.1.0");
        File.WriteAllText(Path.Combine(install, "Models", "ggml-small.en.bin"), "whisper model");
        File.WriteAllText(Path.Combine(install, "Fonts", "OFL.txt"), "old font licence");
        File.WriteAllText(Path.Combine(install, "Fonts", "Church Font.ttf"), "a font the church added");
        File.WriteAllText(Path.Combine(install, "notes-from-the-church.txt"), "ours");
    }

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); }
        catch (IOException) { }
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string Exe(string folder) => File.ReadAllText(Path.Combine(folder, UpdateApplier.ExeName));

    [Fact]
    public async Task ChecksDownloadsAndVerifies()
    {
        using var feed = new FakeUpdateFeed();
        feed.AddRelease("2026.12.21.1", FakeUpdateFeed.MakeZip("2026.12.21.1"));
        feed.AddRelease("2026.12.22.1", FakeUpdateFeed.MakeZip("2026.12.22.1"), notes: "Updates from inside the app.");
        feed.AddRelease("2026.12.23.1", FakeUpdateFeed.MakeZip("2026.12.23.1"), prerelease: true);
        using var client = new UpdateClient(UpdateSource.From(null, feed.Feed.ToString()));

        var offer = await client.CheckAsync(AppVersion.Parse("0.1.0")!, Cancel);
        Assert.NotNull(offer);
        Assert.Equal("2026.12.22.1", offer.Version.ToString());
        Assert.Equal("Updates from inside the app.", offer.Manifest.Notes);
        Assert.Null(await client.CheckAsync(AppVersion.Parse("2026.12.22.1")!, Cancel)); // up to date

        var seen = new List<DownloadProgress>();
        var zip = await client.DownloadAsync(offer, Path.Combine(updates, "2026.12.22.1"), new SyncProgress(seen.Add), Cancel);
        Assert.Null(UpdateClient.VerifyProblem(zip, offer.Manifest.Size, offer.Manifest.Sha256));
        Assert.Equal(offer.Manifest.Size, seen[^1].Done);
        // Nothing personal goes with the requests: just the app's plain name.
        Assert.All(feed.Requests, r => Assert.Equal(UpdateClient.UserAgent, r.UserAgent));
        Assert.Contains(feed.Requests, r => r.Path.StartsWith("download/", StringComparison.Ordinal)); // followed the redirect
    }

    [Fact]
    public async Task AWrongFingerprintIsDeletedAndSaysSo()
    {
        using var feed = new FakeUpdateFeed();
        feed.AddRelease("2026.12.22.1", FakeUpdateFeed.MakeZip("2026.12.22.1"), lieAboutHash: true);
        using var client = new UpdateClient(UpdateSource.From(null, feed.Feed.ToString()));
        var offer = (await client.CheckAsync(AppVersion.Parse("0.1.0")!, Cancel))!;
        var folder = Path.Combine(updates, "bad");
        var error = await Assert.ThrowsAsync<UpdateException>(() => client.DownloadAsync(offer, folder, null, Cancel));
        Assert.Contains("fingerprint", error.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public async Task ABrokenDownloadCarriesOnNextTime()
    {
        using var feed = new FakeUpdateFeed();
        var bytes = FakeUpdateFeed.MakeZip("2026.12.22.1").Concat(new byte[200_000]).ToArray(); // padding: big enough to cut
        feed.AddRelease("2026.12.22.1", bytes);
        using var client = new UpdateClient(UpdateSource.From(null, feed.Feed.ToString()));
        var offer = (await client.CheckAsync(AppVersion.Parse("0.1.0")!, Cancel))!;
        var folder = Path.Combine(updates, "resume");
        feed.CutNextDownloadAt = 70_000;
        await Assert.ThrowsAnyAsync<Exception>(() => client.DownloadAsync(offer, folder, null, Cancel));
        var part = Path.Combine(folder, offer.Manifest.Zip + ".part");
        var kept = File.Exists(part) ? new FileInfo(part).Length : 0;

        var zip = await client.DownloadAsync(offer, folder, null, Cancel);
        Assert.Null(UpdateClient.VerifyProblem(zip, offer.Manifest.Size, offer.Manifest.Sha256));
        if (kept > 0) Assert.Contains(feed.Requests, r => r.Range == $"bytes={kept}-");
    }

    [Fact]
    public void StagesAppliesCarriesOverAndStarts()
    {
        var zip = Path.Combine(root, "new.zip");
        File.WriteAllBytes(zip, FakeUpdateFeed.MakeZip("2026.12.22.1"));
        var staging = UpdateApplier.Stage(zip, install);
        Assert.Equal(install + ".new", staging);

        var host = new StandInHost(updates, writesMarker: true);
        var outcome = UpdateRun.Run(new ApplyRequest(staging, install, 42, true, updates, "0.1.0", "2026.12.22.1"), host);

        Assert.Equal(ApplyOutcome.Updated, outcome);
        Assert.Equal("stand-in app 2026.12.22.1", Exe(install));
        Assert.Equal("whisper model", File.ReadAllText(Path.Combine(install, "Models", "ggml-small.en.bin")));
        Assert.True(File.Exists(Path.Combine(install, "Fonts", "Church Font.ttf")));
        Assert.Equal("font licence", File.ReadAllText(Path.Combine(install, "Fonts", "OFL.txt"))); // the new one's own file wins
        Assert.True(File.Exists(Path.Combine(install, "notes-from-the-church.txt")));
        Assert.Equal("stand-in app 0.1.0", Exe(UpdateApplier.PreviousFor(install)));
        Assert.False(Directory.Exists(staging));
        Assert.Equal(["--updated-from", "0.1.0"], host.Launches.Single().Args);
    }

    [Theory]
    [InlineData(false)] // hung: never wrote the marker
    [InlineData(true)]  // crashed before its window came up
    public void PutsTheOldVersionBackWhenTheNewOneDoesNotStart(bool exits)
    {
        var zip = Path.Combine(root, "new.zip");
        File.WriteAllBytes(zip, FakeUpdateFeed.MakeZip("2026.12.22.1"));
        var staging = UpdateApplier.Stage(zip, install);
        var host = new StandInHost(updates, writesMarker: false, exits: exits);

        var outcome = UpdateRun.Run(new ApplyRequest(staging, install, 42, true, updates, "0.1.0", "2026.12.22.1"), host, startLimit: TimeSpan.FromSeconds(1));

        Assert.Equal(ApplyOutcome.RolledBack, outcome);
        Assert.Equal("stand-in app 0.1.0", Exe(install));
        Assert.Equal("whisper model", File.ReadAllText(Path.Combine(install, "Models", "ggml-small.en.bin")));
        Assert.Equal("old font licence", File.ReadAllText(Path.Combine(install, "Fonts", "OFL.txt")));
        Assert.False(Directory.Exists(UpdateApplier.PreviousFor(install)));
        Assert.Equal(1, host.Stopped); // stopped either way (a no-op once it has gone)
        Assert.Equal(["--update-failed", "2026.12.22.1"], host.Launches[^1].Args);
        Assert.Contains("RolledBack", File.ReadAllText(Path.Combine(updates, "update-history.txt")), StringComparison.Ordinal);
    }

    [Fact]
    public void GivesUpWithoutTouchingAnythingWhenTheAppDoesNotClose()
    {
        var zip = Path.Combine(root, "new.zip");
        File.WriteAllBytes(zip, FakeUpdateFeed.MakeZip("2026.12.22.1"));
        var staging = UpdateApplier.Stage(zip, install);
        var host = new StandInHost(updates, writesMarker: true) { Closes = false };
        Assert.Equal(ApplyOutcome.GaveUp, UpdateRun.Run(new ApplyRequest(staging, install, 42, true, updates, "0.1.0", "2"), host));
        Assert.Equal("stand-in app 0.1.0", Exe(install));
        Assert.Empty(host.Launches);
    }

    [Fact]
    public void GoesBackToThePreviousVersion()
    {
        var zip = Path.Combine(root, "new.zip");
        File.WriteAllBytes(zip, FakeUpdateFeed.MakeZip("2026.12.22.1"));
        UpdateRun.Run(new ApplyRequest(UpdateApplier.Stage(zip, install), install, 42, true, updates, "0.1.0", "2026.12.22.1"), new StandInHost(updates, true));

        var staging = UpdateApplier.StageThePrevious(install);
        var outcome = UpdateRun.Run(new ApplyRequest(staging, install, 42, true, updates, "2026.12.22.1", "0.1.0"), new StandInHost(updates, true));

        Assert.Equal(ApplyOutcome.Updated, outcome);
        Assert.Equal("stand-in app 0.1.0", Exe(install));
        Assert.Equal("whisper model", File.ReadAllText(Path.Combine(install, "Models", "ggml-small.en.bin")));
        Assert.Equal("stand-in app 2026.12.22.1", Exe(UpdateApplier.PreviousFor(install))); // and forward again is possible
    }

    [Fact]
    public void RefusesAZipWithoutTheApp()
    {
        var zip = Path.Combine(root, "empty.zip");
        File.WriteAllBytes(zip, FakeUpdateFeed.MakeZip("x", withExe: false));
        Assert.Throws<UpdateException>(() => UpdateApplier.Stage(zip, install));
        Assert.False(Directory.Exists(UpdateApplier.StagingFor(install)));
        Assert.Equal("stand-in app 0.1.0", Exe(install));
    }

    [Fact]
    public void CarryOverListsWhatOnlyTheOldOneHas()
    {
        var fresh = Path.Combine(root, "fresh");
        Directory.CreateDirectory(Path.Combine(fresh, "Fonts"));
        File.WriteAllText(Path.Combine(fresh, UpdateApplier.ExeName), "new");
        File.WriteAllText(Path.Combine(fresh, "Fonts", "ofl.TXT"), "new"); // case doesn't matter on Windows
        var carried = UpdateApplier.CarryOver(install, fresh).Order().ToList();
        Assert.Equal([Path.Combine("Fonts", "Church Font.ttf"), "Models", "notes-from-the-church.txt"], carried);
    }

    private sealed class SyncProgress(Action<DownloadProgress> report) : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value) => report(value);
    }

    /// <summary>Stands in for Windows' processes: "starting" the new app just writes the marker (or doesn't).</summary>
    private sealed class StandInHost(string updates, bool writesMarker, bool exits = false) : IUpdateHost
    {
        public bool Closes { get; init; } = true;
        public List<(string Exe, IReadOnlyList<string> Args)> Launches { get; } = [];
        public int Stopped { get; private set; }

        public bool WaitForExit(int pid, TimeSpan limit) => Closes;

        public IStartedApp? Launch(string exe, IReadOnlyList<string> args)
        {
            Launches.Add((exe, args));
            if (writesMarker)
            {
                Directory.CreateDirectory(updates);
                File.WriteAllText(Path.Combine(updates, UpdateApplier.StartedMarker), "ok");
            }
            return new App(this, exits);
        }

        public void Say(string text) { }

        private sealed class App(StandInHost host, bool exits) : IStartedApp
        {
            public bool HasExited => exits;

            public void Stop() => host.Stopped++;
        }
    }
}
