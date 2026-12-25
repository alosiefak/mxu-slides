using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Flowing;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;

namespace MxU.Slides.Core.Tests.Flowing;

// Flowing lyrics (Core/Flowing and ShowState.LyricsFlow.cs). Windows only.
public class LyricsFlowTests
{
    private static Slide Words(string id, string section, string text) => new()
    {
        Id = id, Name = "", SectionId = section,
        Objects = [new SlideObject { Id = id + "-t", Name = "Lyrics", ObjectKind = SlideObjectKind.Text, Text = text, X = 0, Y = 0, Width = 1920, Height = 1080 }],
    };

    // Verse, verse, chorus, a blank, then the chorus again: sung V1 V2 C blank C C.
    private static Presentation Song(string? notes = null) => new()
    {
        Id = "song", Name = "Song", PresentationKind = PresentationKind.Song, ThemeId = "",
        Slides =
        [
            Words("title", "T", "Our song"), Words("v1", "V", "First line\nsecond line"), Words("v2", "V", "Third line"),
            Words("c", "C", "The chorus"), Words("b", "B", ""), .. notes is null ? Array.Empty<Slide>() : [new Slide { Id = "n", Name = "", Objects = [], Notes = notes }],
        ],
        Sections = [new() { Id = "T", Name = "Title" }, new() { Id = "V", Name = "Verse 1" }, new() { Id = "C", Name = "Chorus" }, new() { Id = "B", Name = "Interlude" }],
        Arrangements = [new Arrangement { Id = "a", Name = "Sunday", SectionIds = ["T", "V", "C", "B", "C", "C"] }],
    };

    private static ShowState Showing(LyricsStyle style) => new() { LyricsFlow = new LyricsFlowSettings(style) };

    private static void Go(ShowState show, Presentation song, int place, double at) =>
        show.Fire(SlideSceneBuilder.ArrangedSlides(song, "a")[place], song, null, "a", atHostTime: at, occurrence: place);

    private static List<ResolvedItem> At(ShowState show, double now) =>
        [.. AnimationEvaluator.Resolve(show.AnimatedScene(), now)[LayerKind.Slide].Items];

    private static string Text(ResolvedItem item) => ((ItemContent.Text)item.Item.Render.Content).Styled.String;

    private static string? Lit(ShowState show, double now) => At(show, now).Where(i => i.Item.Render.Opacity > 0.95).Select(Text).SingleOrDefault();

    [Fact]
    public void ASongIsItsLinesInTheOrderSungWithoutTitlesAndBlanks()
    {
        var lines = LyricLines.For(Song(), "a")!;
        Assert.Equal(["First line\nsecond line", "Third line", "The chorus", "The chorus", "The chorus"], lines.All.Select(l => l.Words));
        Assert.Equal((0, true), lines.At(0));   // the title: nothing sung yet
        Assert.Equal((0, false), lines.At(1));
        Assert.Equal((2, true), lines.At(4));   // the blank keeps the chorus's place
        Assert.Equal((3, false), lines.At(5));
    }

    [Theory]
    [InlineData(LyricsStyle.Column)]
    [InlineData(LyricsStyle.Space)]
    [InlineData(LyricsStyle.Tunnel)]
    public void TheLiveLineIsInTheMiddleAtFullSizeAndNothingCoversIt(LyricsStyle style)
    {
        var (show, song) = (Showing(style), Song());
        for (var place = 1; place < 7; place++)
        {
            Go(show, song, place, place * 10);
            var seen = At(show, place * 10 + 5);
            if (place == 4)
            {
                Assert.DoesNotContain(seen, i => i.Item.Render.Opacity > 0.6);
                continue;
            }
            var live = Assert.Single(seen, i => i.Item.Render.Opacity > 0.95);
            Assert.Equal((0, 0, 1.0), (live.Motion.Translate.Dx, live.Motion.Translate.Dy, live.Motion.Scale));
            var half = live.Item.Render.Frame.Height / 2;
            Assert.All(seen.Where(i => i != live && i.Item.Render.Opacity > 0.3),
                i => Assert.True(Math.Abs(i.Motion.Translate.Dy) - i.Item.Render.Frame.Height * i.Motion.Scale / 2 >= half, $"{style} {place}: {Text(i)} touches the live line"));
        }
    }

    [Theory]
    [InlineData(LyricsStyle.Column)]
    [InlineData(LyricsStyle.Space)]
    [InlineData(LyricsStyle.Tunnel)]
    public void EveryOtherLineIsHalfTheSizeOrLessSoTheChurchSingsTheRightOne(LyricsStyle style)
    {
        var (show, song) = (Showing(style), Song());
        foreach (var place in new[] { 1, 2, 3, 5, 6 })
        {
            Go(show, song, place, place * 10);
            var others = At(show, place * 10 + 5).Where(i => i.Item.Render.Opacity <= 0.95).ToList();
            Assert.All(others, i => Assert.InRange(i.Motion.Scale, 0.05, LyricsFlowSettings.WaitingSize));
            Assert.All(others, i => Assert.InRange(i.Item.Render.Opacity, 0, 0.5));
        }
    }

    [Fact]
    public void InTheColumnTheLeftEdgeStaysStillWhileALineGrows()
    {
        var (show, song) = (Showing(LyricsStyle.Column), Song());
        Go(show, song, 1, 10);
        Go(show, song, 2, 20);
        foreach (var now in new[] { 20, 20.05, 20.15, 20.3, 21 })
            Assert.All(At(show, now), i => Assert.Equal(1920 * (1 - LyricsFlowSettings.Width) / 2,
                960 + i.Motion.Translate.Dx - i.Item.Render.Frame.Width * i.Motion.Scale / 2, 6));
    }

    [Fact]
    public void MovingOnGlidesWithoutADissolve()
    {
        var (show, song) = (Showing(LyricsStyle.Column), Song());
        Go(show, song, 1, 10);
        var before = show.AnimatedScene();
        Go(show, song, 2, 20);
        var after = show.AnimatedScene();
        Assert.DoesNotContain(LayerKind.Slide.Raw(), SceneTransitionEngine.ChangedLayers(before, after));
        Assert.True(AnimationTimeline.IsAnimating(after, 20.1));
        Assert.False(AnimationTimeline.IsAnimating(after, 21.5));

        double Y(double now) => At(show, now).First(i => Text(i) == "Third line").Motion.Translate.Dy;
        Assert.True(Y(20) > Y(20.1) && Y(20.1) > Y(20.3) && Y(20.3) > 0);
        Assert.Equal(0, Y(21), 6);
        Assert.Equal("Third line", Lit(show, 21));
    }

    [Fact]
    public void APressInTheMiddleOfAMoveCarriesOnFromThereWithNoJump()
    {
        var (show, song) = (Showing(LyricsStyle.Tunnel), Song());
        Go(show, song, 1, 10);
        Go(show, song, 2, 20);
        var was = At(show, 20.2).ToDictionary(i => i.Item.Id, i => (i.Motion.Translate.Dy, i.Motion.Scale));
        Go(show, song, 3, 20.2);
        foreach (var item in At(show, 20.2)) Assert.Equal(was[item.Item.Id], (item.Motion.Translate.Dy, item.Motion.Scale));
        Assert.Equal("The chorus", Lit(show, 23));
    }

    [Fact]
    public void ARepeatedChorusIsFoundWhereTheSongIsWhenOnlyTheSlideIsKnown()
    {
        var order = SlideSceneBuilder.ArrangedSlides(Song(), "a");
        Assert.Equal(3, LyricLines.Nearest(order, "c", 2));
        Assert.Equal(5, LyricLines.Nearest(order, "c", 4)); // one behind, one ahead: ahead
        Assert.Equal(6, LyricLines.Nearest(order, "c", 7));
    }

    [Fact]
    public void ASongsOwnNotesCanChooseAndOffIsAsDesigned()
    {
        Assert.Equal(LyricsStyle.Tunnel, LyricLines.Asked(Song("Slowly here\nLook: tunnel\nthen on")));
        Assert.Null(LyricLines.Asked(Song("look out for the bridge")));
        var show = Showing(LyricsStyle.Slides);
        Go(show, Song("look: space"), 1, 10);
        Assert.Equal(LyricsStyle.Space, show.LiveLyricsStyle);
        show = Showing(LyricsStyle.Column);
        show.LyricsStyleFor = _ => LyricsStyle.Slides;
        Go(show, Song("look: space"), 1, 10);
        Assert.Equal(LyricsStyle.Slides, show.LiveLyricsStyle);
        Assert.Equal("v1-t", Assert.Single(show.AnimatedScene()[LayerKind.Slide].Items).Id);
    }

    [Fact]
    public void OtherPresentationsAndScreensWithAnotherLookAreLeftAlone()
    {
        var show = Showing(LyricsStyle.Column);
        var notes = new Presentation { Id = "p", Name = "Notes", PresentationKind = PresentationKind.Deck, ThemeId = "", Slides = [Words("s", "", "Point one")] };
        show.Fire(notes.Slides[0], notes);
        Assert.Equal("s-t", Assert.Single(show.AnimatedScene()[LayerKind.Slide].Items).Id);
        Go(show, Song(), 1, 10);
        var strap = new Theme { Id = "strap", Name = "Strap", Slides = [] };
        Assert.DoesNotContain(show.AnimatedScene(slideThemeOverride: strap)[LayerKind.Slide].Items, i => i.Glide is not null);
    }

    [Fact]
    public void AStillPictureHasTheLinesWhereTheyLand()
    {
        var (show, song) = (Showing(LyricsStyle.Column), Song());
        Go(show, song, 2, 10);
        var items = show.Scene()[LayerKind.Slide].Items;
        Assert.InRange(items.Count, 3, 5);
        Assert.Equal(items.Count, items.Select(i => i.Frame.Y).Distinct().Count());
        Assert.Equal(540, items.Single(i => i.Opacity > 0.95) is var live ? live.Frame.Y + live.Frame.Height / 2 : 0, 6);
    }
}
