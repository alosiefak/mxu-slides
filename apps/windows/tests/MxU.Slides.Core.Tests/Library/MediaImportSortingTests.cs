using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;

namespace MxU.Slides.Core.Tests.Library;

/// <summary>
/// Imported videos sort themselves: countdowns, mini-movies and videos with sound play once in
/// front; backgrounds loop behind the words. (Windows only; the file names are made up.)
/// </summary>
public sealed class MediaImportSortingTests : ScratchFolderTest
{
    [Theory]
    [InlineData(@"C:\Media\Christmas Glow Countdown.mp4", "a countdown")]
    [InlineData(@"C:\Media\MW_ChristmasGlow_CountDown_HD.mp4", "a countdown")]
    [InlineData(@"C:\Media\Advent-countdown-5min.wmv", "a countdown")]
    [InlineData(@"C:\Media\The Gift MiniMovie.mp4", "a mini-movie")]
    [InlineData(@"C:\Media\the gift (mini-movie).mov", "a mini-movie")]
    [InlineData(@"C:\Media\minimovie_the_gift.mp4", "a mini-movie")]
    [InlineData(@"C:\Media\Sermon Bumper - Rooted.mp4", "an intro")]
    [InlineData(@"C:\Media\Sister Ada testimony.mp4", "a testimony")]
    public void ANameThatSaysCountdownOrMiniMovieMakesItPlayOnceInFront(string path, string reason)
    {
        var sorting = MediaImportSorting.ForVideo(path, hasAudio: false);
        Assert.Equal((MediaClassification.Foreground, false, reason), (sorting.Classification, sorting.Loops, sorting.Reason));
    }

    [Theory]
    [InlineData(@"C:\Media\Christmas Glow Loop.mp4")]
    [InlineData(@"C:\Media\Geometric Drift background.mp4")]
    [InlineData(@"C:\Media\Snowfall_BG_HD.mp4")]
    [InlineData(@"C:\Media\Advent Longplay.mp4")]
    public void ANameThatSaysLoopOrBackgroundKeepsItBehindTheWordsEvenWithSound(string path)
    {
        Assert.Equal(MediaImportSorting.Background, MediaImportSorting.ForVideo(path, hasAudio: true));
    }

    [Fact]
    public void WithANameThatSaysNothingSoundDecides()
    {
        Assert.Equal("it has sound", MediaImportSorting.ForVideo(@"C:\Media\Clip 0042.mp4", hasAudio: true).Reason);
        Assert.Equal(MediaImportSorting.Background, MediaImportSorting.ForVideo(@"C:\Media\Clip 0042.mp4", hasAudio: false));
        Assert.Equal(MediaImportSorting.Background, MediaImportSorting.ForVideo(@"C:\Media\Clip 0042.mp4", hasAudio: null));
    }

    [Fact]
    public void TheFolderSpeaksWhenTheFileNameDoesntAndTheNearestNameWins()
    {
        Assert.Equal("a mini-movie", MediaImportSorting.ForVideo(@"C:\Motion Worship\Mini Movies\The Gift.mp4", false).Reason);
        Assert.Equal("a countdown", MediaImportSorting.ForVideo(@"C:\Downloads\Countdowns\Christmas Glow\Christmas Glow HD.mp4", false).Reason);
        // The file says loop, so its folder of countdowns doesn't matter.
        Assert.Equal(MediaImportSorting.Background, MediaImportSorting.ForVideo(@"C:\Countdowns\Christmas Glow Loop.mp4", true));
        // Only two folders up: a far-off "Movies" folder doesn't turn a background into a film.
        Assert.Equal(MediaImportSorting.Background, MediaImportSorting.ForVideo(@"C:\Movies\Church\Christmas\Snow.mp4", false));
    }

    [Fact]
    public void WhenANameSaysBothOnlyACountdownStillPlaysOnceAndWordsMustBeWhole()
    {
        Assert.Equal("a countdown", MediaImportSorting.ForVideo(@"C:\Media\Countdown Loop.mp4", false).Reason);
        // Any other film word gives way to a name that says loop or background.
        foreach (var path in new[] { @"C:\Media\Announcement Loop.mp4", @"C:\Media\Film Grain Background.mp4", @"C:\Media\Old Film Loop.mp4", @"C:\Announcement Backgrounds\Blue Waves.mp4" })
            Assert.Equal(MediaImportSorting.Background, MediaImportSorting.ForVideo(path, true));
        // A countdown with a light word in its name is a full picture, not light on black.
        Assert.Equal(MediaLookBlend.Normal, MediaImportSorting.ForVideo(@"C:\Media\Gold Sparkle Countdown.mp4", true).Blend);
        // "Introspection" isn't "intro", and "Filmic" isn't "film".
        Assert.Equal(MediaImportSorting.Background, MediaImportSorting.ForVideo(@"C:\Media\Introspection Filmic.mp4", false));
    }

    [Theory]
    [InlineData(@"C:\Media\LightLeak_4.mp4", true, "a light overlay")]
    [InlineData(@"C:\Media\Moving stars overlay.mp4", true, "a light overlay")]
    [InlineData(@"C:\Media\Gold Sparkles.mp4", true, "a light overlay")]
    [InlineData(@"C:\Media\Flare 3.mp4", false, "a transition")]
    [InlineData(@"C:\Media\film-burn-2.mp4", false, "a transition")]
    [InlineData(@"C:\Pack\Film Burns\04.mp4", false, "a transition")]
    [InlineData(@"C:\Media\Overlay 4K film burn transition SOUND EFFECTS.mp4", false, "a transition")]
    public void LightFilmedOnBlackIsSetToScreenAndTransitionsPlayOnce(string path, bool loops, string reason)
    {
        var sorting = MediaImportSorting.ForVideo(path, hasAudio: true);
        Assert.Equal((MediaClassification.Foreground, loops, reason, MediaLookBlend.Screen),
            (sorting.Classification, sorting.Loops, sorting.Reason, sorting.Blend));
    }

    [Theory]
    [InlineData(@"C:\Pack\transitions\Baby Blue Grid.mp4")]
    [InlineData(@"C:\Pack\transitions\Gradient Background.mov")]
    [InlineData(@"C:\Pack\Animated paper Textures BACKGROUND\Notebook Paper.mp4")]
    [InlineData(@"C:\Pack\Gold_Particle_Swirls(720p).mp4")]
    [InlineData(@"C:\Pack\Overlay Loop Background.mp4")]
    public void GridsGradientsAndPaperAreBackgroundsWhateverTheFolderSays(string path)
    {
        Assert.Equal(MediaImportSorting.Background, MediaImportSorting.ForVideo(path, hasAudio: false));
    }

    [Fact]
    public void AnImportedOverlayLoopsInFrontAndAnImportedTransitionPlaysOnce()
    {
        var library = NewLibrary();
        var overlay = MediaImporting.AddMedia(library, WriteFile("Light Leak 2.mp4", "sparks"))!;
        var flare = MediaImporting.AddMedia(library, WriteFile("Flare 1.mp4", "flash"))!;
        Assert.Equal((MediaClassification.Foreground, true), (overlay.Classification, overlay.Loops));
        Assert.Equal((MediaClassification.Foreground, false), (flare.Classification, flare.Loops));
        // The Screen look is saved by the import itself, so every way in gets it.
        var looks = new MediaLookExtras(library.Extras);
        Assert.Equal(MediaLookBlend.Screen, looks.For(overlay).Blend);
        Assert.Equal(MediaLookBlend.Screen, looks.For(flare).Blend);
    }

    [Fact]
    public void AnImportedCountdownPlaysOnceAndABackgroundStillLoops()
    {
        var library = NewLibrary();
        var countdown = MediaImporting.AddMedia(library, WriteFile("Christmas Countdown.mp4", "frames"))!;
        var background = MediaImporting.AddMedia(library, WriteFile("Snowfall.mp4", "other frames"))!;
        var film = MediaImporting.AddMedia(library, WriteFile("Clip 7.mp4", "film frames"),
            probe: new MediaProbe(MediaKind.Video, MediaFileStatus.Ready, "", 180, 1920, 1080) { HasVideo = true, HasAudio = true })!;
        Assert.Equal((MediaClassification.Foreground, false), (countdown.Classification, countdown.Loops));
        Assert.Equal((MediaClassification.Background, true), (background.Classification, background.Loops));
        Assert.Equal((MediaClassification.Foreground, false), (film.Classification, film.Loops));
    }

    [Fact]
    public void ASaidClassificationIsKeptAndPicturesAreUntouched()
    {
        var library = NewLibrary();
        var kept = MediaImporting.AddMedia(library, WriteFile("Countdown.mp4", "frames"), classification: MediaClassification.Background)!;
        Assert.Equal((MediaClassification.Background, true), (kept.Classification, kept.Loops));
        var picture = MediaImporting.AddMedia(library, WriteFile("Countdown.png", "pixels"))!;
        Assert.Equal((MediaClassification.Foreground, false), (picture.Classification, picture.Loops));
    }

    private LibraryStore NewLibrary()
    {
        var library = new LibraryStore(PathFor("library"));
        library.Load();
        return library;
    }
}
