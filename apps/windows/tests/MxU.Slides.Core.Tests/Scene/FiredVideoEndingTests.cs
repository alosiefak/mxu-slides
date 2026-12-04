using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;

namespace MxU.Slides.Core.Tests.Scene;

/// <summary>
/// A video fired from the Media bin that plays once fades away at its end, so its last frame (an
/// opener's is black) doesn't stay over the background. Windows-only, and only the live cue: found
/// in a live show on the church TV (2026-12-04).
/// </summary>
public class FiredVideoEndingTests
{
    private static MediaItem Item(MediaKind kind, MediaClassification classification, bool loops) => new()
    {
        Id = "m", Name = "Media", MediaKind = kind, Classification = classification, Loops = loops,
        FileHash = "h", FileName = kind == MediaKind.Video ? "a.mp4" : "a.png", FileStatus = MediaFileStatus.Ready, StatusDetail = "",
    };

    private static CueMedia Fired(MediaItem item) => FiredVideoEnding.Applied(MediaCueRouting.Dropped(item), item);

    [Fact]
    public void AVideoThatPlaysOnceFadesToClearAtItsEnd()
    {
        var cue = Fired(Item(MediaKind.Video, MediaClassification.Foreground, loops: false));
        Assert.Equal(CueMediaLayer.Videos, cue.Layer);
        Assert.Equal(MediaEndFade.Clear, cue.EndFade);
    }

    [Fact]
    public void LoopsBackgroundsAndPicturesAreLeftAlone()
    {
        Assert.Null(Fired(Item(MediaKind.Video, MediaClassification.Foreground, loops: true)).EndFade); // it never ends
        Assert.Null(Fired(Item(MediaKind.Video, MediaClassification.Background, loops: false)).EndFade); // behind the slides
        Assert.Null(Fired(Item(MediaKind.Video, MediaClassification.Background, loops: true)).EndFade);
        Assert.Null(Fired(Item(MediaKind.Image, MediaClassification.Foreground, loops: false)).EndFade);
    }

    [Fact]
    public void AnEndingAlreadyChosenIsKept()
    {
        var item = Item(MediaKind.Video, MediaClassification.Foreground, loops: false);
        var cue = MediaCueRouting.Dropped(item);
        cue.EndFade = MediaEndFade.Black;
        Assert.Equal(MediaEndFade.Black, FiredVideoEnding.Applied(cue, item).EndFade);
    }

    [Fact]
    public void NothingIsWrittenToTheMediaItem()
    {
        // The Mac shares the library: the rule lives in the live cue only.
        var item = Item(MediaKind.Video, MediaClassification.Foreground, loops: false);
        var before = MxU.Slides.Core.Json.MxuJson.SerializeToUtf8(item, indented: false);
        Fired(item);
        Assert.Equal(before, MxU.Slides.Core.Json.MxuJson.SerializeToUtf8(item, indented: false));
    }
}
