using MxU.Slides.Core.Updates;

namespace MxU.Slides.Core.Tests.Updates;

public class AppVersionTests
{
    [Theory]
    [InlineData("2026.12.22.1", "2026.12.22.1")]
    [InlineData("0.1.0", "0.1.0")]
    [InlineData("win-v2026.12.22.1", "2026.12.22.1")]
    [InlineData("v1.2", "1.2")]
    [InlineData("0.1.0+3f2a9c1d", "0.1.0")]
    public void ReadsVersions(string text, string expected) => Assert.Equal(expected, AppVersion.Parse(text)?.ToString());

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1..2")]
    [InlineData("1.2.3.4.5")]
    [InlineData("2026.12.x")]
    [InlineData("-1.0")]
    [InlineData("mac-v2026.1.1")]
    public void RefusesNonsense(string text) => Assert.Null(AppVersion.Parse(text));

    [Fact]
    public void ComparesNumberByNumber()
    {
        var v = (string s) => AppVersion.Parse(s)!;
        Assert.True(v("2026.12.22.1") > v("0.1.0"));
        Assert.True(v("2026.12.22.2") > v("2026.12.22.1"));
        Assert.True(v("2026.12.22.1000") > v("2026.12.22.959")); // not as text: 1000 beats 959
        Assert.True(v("2027.1.1.1") > v("2026.12.31.2359"));
        Assert.True(v("0.1") == v("0.1.0"));
        Assert.Equal(v("0.1").GetHashCode(), v("0.1.0").GetHashCode());
        Assert.False(v("2026.12.22.1") > v("2026.12.22.1"));
    }
}

public class ReleaseFeedTests
{
    private static string Release(string tag, bool draft = false, bool pre = false, bool manifest = true) =>
        $$"""
        {"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":{{(pre ? "true" : "false")}},"html_url":"https://github.com/alosiefak/mxu-slides/releases/tag/{{tag}}",
         "assets":[{"name":"MxU-Slides-Windows-win-x64.zip","size":10,"browser_download_url":"https://github.com/alosiefak/mxu-slides/releases/download/{{tag}}/MxU-Slides-Windows-win-x64.zip"}
                   {{(manifest ? $",{{\"name\":\"update.json\",\"size\":5,\"browser_download_url\":\"https://github.com/alosiefak/mxu-slides/releases/download/{tag}/update.json\"}}" : "")}}]}
        """;

    [Fact]
    public void PicksTheNewestWindowsReleaseSkippingDraftsPrereleasesAndOtherTags()
    {
        var json = "[" + string.Join(",",
            Release("win-v2026.12.30.1", draft: true),
            Release("win-v2026.12.29.1", pre: true),
            Release("mac-v2027.1.1"),
            Release("v2027.1.1"),
            Release("win-v2026.12.28.1", manifest: false), // no update.json: can't be checked
            Release("win-v2026.12.21.1"),
            Release("win-v2026.12.22.1")) + "]";
        var newest = ReleaseFeed.Newest(json);
        Assert.NotNull(newest);
        Assert.Equal("win-v2026.12.22.1", newest.Tag);
        Assert.Equal("2026.12.22.1", newest.Version.ToString());
        Assert.NotNull(newest.Asset("update.json"));
        Assert.NotNull(newest.Asset("mxu-slides-windows-win-x64.zip"));
    }

    [Fact]
    public void NoWindowsReleaseIsNull() => Assert.Null(ReleaseFeed.Newest("[" + Release("mac-v1.0") + "]"));

    [Fact]
    public void ReadsAndChecksTheManifest()
    {
        var sha = new string('a', 64);
        var m = ReleaseFeed.ParseManifest($$"""{"version":"2026.12.22.1","zip":"MxU-Slides-Windows-win-x64.zip","size":123,"sha256":"{{sha.ToUpperInvariant()}}","notes":" New: updates. ","minWindows":"10.0.19041"}""");
        Assert.Equal("2026.12.22.1", m.Version.ToString());
        Assert.Equal(123, m.Size);
        Assert.Equal(sha, m.Sha256);
        Assert.Equal("New: updates.", m.Notes);
        Assert.Throws<UpdateException>(() => ReleaseFeed.ParseManifest("""{"version":"1.0","zip":"..\\evil.zip","size":1,"sha256":"aa"}"""));
        Assert.Throws<UpdateException>(() => ReleaseFeed.ParseManifest($$"""{"version":"1.0","zip":"a.zip","size":0,"sha256":"{{sha}}"}"""));
        Assert.Throws<UpdateException>(() => ReleaseFeed.ParseManifest("""{"version":"1.0","zip":"a.zip","size":5,"sha256":"not-hex"}"""));
        Assert.Throws<UpdateException>(() => ReleaseFeed.ParseManifest("not json"));
    }

    [Fact]
    public void DownloadsOnlyFromGitHubOverHttps()
    {
        var github = UpdateSource.From(null, null);
        Assert.True(github.IsDefault);
        Assert.True(github.Allows(new Uri("https://api.github.com/repos/alosiefak/mxu-slides/releases")));
        Assert.True(github.Allows(new Uri("https://github.com/alosiefak/mxu-slides/releases/download/win-v1/x.zip")));
        Assert.True(github.Allows(new Uri("https://objects.githubusercontent.com/github-production-release-asset/x")));
        Assert.False(github.Allows(new Uri("http://github.com/x")));
        Assert.False(github.Allows(new Uri("https://evilgithub.com/x")));
        Assert.False(github.Allows(new Uri("https://githubusercontent.com.evil.net/x")));
        Assert.False(github.Allows(new Uri("http://127.0.0.1:5000/x")));

        var test = UpdateSource.From("https://example.org/feed", "http://127.0.0.1:5000/releases");
        Assert.Equal("http://127.0.0.1:5000/releases", test.Feed.ToString());
        Assert.True(test.Allows(new Uri("http://127.0.0.1:5000/assets/x.zip")));
        Assert.False(test.Allows(new Uri("http://127.0.0.1:5001/assets/x.zip")));
        // Plain http is only ever allowed to this PC.
        Assert.True(UpdateSource.From("http://example.org/feed", null).IsDefault);
    }
}

public class UpdateRulesTests
{
    [Theory]
    [InlineData("2026-12-27 05:59", false)]
    [InlineData("2026-12-27 06:00", true)]
    [InlineData("2026-12-27 13:59", true)]
    [InlineData("2026-12-27 14:00", false)]
    [InlineData("2026-12-26 10:00", false)] // Saturday: the day to update
    public void SundayMorning(string when, bool expected) =>
        Assert.Equal(expected, UpdateRules.IsSundayMorning(DateTime.Parse(when, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void NeverMidService()
    {
        Assert.Null(UpdateRules.WhyNotNow(somethingLive: false, recordingOrStreaming: false));
        Assert.Contains("showing on the screens", UpdateRules.WhyNotNow(true, false), StringComparison.Ordinal);
        Assert.Contains("recording or stream", UpdateRules.WhyNotNow(false, true), StringComparison.Ordinal);
        Assert.Contains("recording or stream", UpdateRules.WhyNotNow(true, true), StringComparison.Ordinal);
        Assert.Contains("already", UpdateRules.WhyNotNow(false, false, busy: true), StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyTheInstalledCopyUpdatesItself()
    {
        var install = Path.Combine(Path.GetTempPath(), "Programs", "MxU Slides");
        Assert.True(UpdateRules.IsInstalledCopy(install + "\\", install.ToUpperInvariant()));
        Assert.False(UpdateRules.IsInstalledCopy(Path.Combine(Path.GetTempPath(), "Desktop", "MxU Slides"), install));
    }

    [Fact]
    public void LaterHidesUntilANewerVersion()
    {
        var v = (string s) => AppVersion.Parse(s);
        Assert.False(UpdateRules.ShowsBar(null, null));
        Assert.True(UpdateRules.ShowsBar(v("2026.12.22.1"), null));
        Assert.False(UpdateRules.ShowsBar(v("2026.12.22.1"), v("2026.12.22.1")));
        Assert.True(UpdateRules.ShowsBar(v("2026.12.23.1"), v("2026.12.22.1")));
    }

    [Fact]
    public void WindowsVersionCheck()
    {
        Assert.Null(UpdateRules.WindowsTooOld("10.0.19041", new Version(10, 0, 22631)));
        Assert.NotNull(UpdateRules.WindowsTooOld("10.0.19041", new Version(10, 0, 17763)));
        Assert.Null(UpdateRules.WindowsTooOld(null, new Version(6, 1)));
    }

    [Theory]
    [InlineData(true, false, 1, UpdateApplier.Waiting.StartedOk)]
    [InlineData(true, true, 100, UpdateApplier.Waiting.StartedOk)]
    [InlineData(false, false, 10, UpdateApplier.Waiting.KeepWaiting)]
    [InlineData(false, true, 10, UpdateApplier.Waiting.RollBack)]  // crashed before its window came up
    [InlineData(false, false, 90, UpdateApplier.Waiting.RollBack)] // never said it started
    public void RollbackDecision(bool marker, bool exited, int seconds, UpdateApplier.Waiting expected) =>
        Assert.Equal(expected, UpdateApplier.Decide(marker, exited, TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(90)));

    [Fact]
    public void ApplierArgumentsRoundTrip()
    {
        var request = new ApplyRequest(@"C:\x\MxU Slides.new", @"C:\x\MxU Slides", 1234, true, @"C:\u", "0.1.0", "2026.12.22.1", GoBack: true);
        Assert.Equal(request, ApplyRequest.Parse([.. request.Arguments()]));
        Assert.Null(ApplyRequest.Parse(["--self-test", "x"]));
        Assert.Null(ApplyRequest.Parse(["--apply-update", "--staging", "x"]));
    }
}

public class UpdateArgumentsTests
{
    [Fact]
    public void AnUpdatesVersionArgumentIsNotAFileToImport() =>
        Assert.Empty(MxU.Slides.Core.Library.OpenRequests.Files(["--updated-from", "0.1.0", "--update-failed", "2026.12.22.1"], Path.GetTempPath()));
}
