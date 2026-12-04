using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;

namespace MxU.Slides.Core.Tests.Scene;

/// <summary>
/// Which live overlays a new one takes down: the ones it would draw over, judged from what
/// each really draws. Windows-only (found in a live show: two lower thirds showed through each other).
/// </summary>
public class OverlayCollisionsTests
{
    private static SlideObject Box(string id, double x, double y, double w, double h) => new()
    {
        Id = id, ObjectKind = SlideObjectKind.Shape, Name = id, Text = "", X = x, Y = y, Width = w, Height = h,
        ShapeKind = ShapeKind.Rectangle, Fill = new ObjectFill { FillKind = FillKind.Solid, ColorHex = "#000000FF" },
    };

    private static SlideObject Words(string id, string text, double x, double y, double w, double h) => new()
    {
        Id = id, ObjectKind = SlideObjectKind.Text, Name = id, Text = text, X = x, Y = y, Width = w, Height = h,
    };

    private static Overlay Of(string id, params SlideObject[] objects) => new() { Id = id, Name = id, Objects = [.. objects] };

    private static Overlay Gallery(string id) => LowerThirdGallery.All.First(t => t.Id == $"gallery.{id}").Make();

    [Fact]
    public void TwoLowerThirdsInTheSamePlaceCollide()
    {
        var speaker = Of("speaker", Box("p", 150, 850, 700, 120), Words("t", "Name", 180, 870, 600, 60));
        var celebration = Of("celebration", Box("p", 150, 800, 740, 170));
        Assert.True(OverlayCollisions.Collide(speaker, celebration));
        Assert.Equal(["speaker"], OverlayCollisions.CollidingWith(celebration, [speaker]));
    }

    [Fact]
    public void ACornerBugAndALowerThirdStayUpTogether()
    {
        var bug = Of("bug", Box("p", 120, 72, 150, 48));
        var speaker = Of("speaker", Box("p", 150, 850, 700, 120));
        Assert.False(OverlayCollisions.Collide(bug, speaker));
        Assert.Empty(OverlayCollisions.CollidingWith(speaker, [bug]));
    }

    [Fact]
    public void OnlyTheOnesInTheWayAreTakenDown()
    {
        var bug = Of("bug", Box("p", 120, 72, 150, 48));
        var speaker = Of("speaker", Box("p", 150, 850, 700, 120));
        var side = Of("side", Box("p", 1280, 0, 640, 1080));
        var point = Of("point", Box("p", 0, 760, 1920, 240));
        Assert.Equal(["speaker", "side"], OverlayCollisions.CollidingWith(point, [bug, speaker, side]));
    }

    [Fact]
    public void AnOverlayNeverCollidesWithItself()
    {
        var speaker = Of("speaker", Box("p", 150, 850, 700, 120));
        Assert.Empty(OverlayCollisions.CollidingWith(speaker, [speaker]));
    }

    [Fact]
    public void TouchingEdgesAndASliverOfOverlapAreNotACollision()
    {
        var lower = Of("lower", Box("p", 100, 800, 800, 180));
        var touching = Of("ticker", Box("p", 0, 980, 1920, 80));
        var sliver = Of("ticker", Box("p", 0, 970, 1920, 80));   // 10 px into the plate
        var real = Of("ticker", Box("p", 0, 940, 1920, 80));     // 40 px into the plate
        Assert.False(OverlayCollisions.Collide(lower, touching));
        Assert.False(OverlayCollisions.Collide(lower, sliver));
        Assert.True(OverlayCollisions.Collide(lower, real));
    }

    [Fact]
    public void TheWholeCanvasIsNotTheRectangle()
    {
        // Letterbox bars are one overlay drawing at the top and the bottom; a caption in the middle is clear of both.
        var bars = Of("bars", Box("top", 0, 0, 1920, 140), Box("bottom", 0, 940, 1920, 140));
        var middle = Of("search", Box("p", 460, 470, 1000, 120));
        Assert.False(OverlayCollisions.Collide(bars, middle));
    }

    [Fact]
    public void WhatIsNotDrawnDoesNotCount()
    {
        var plate = Of("plate", Box("p", 0, 0, 1920, 1080));
        var hidden = Box("h", 0, 0, 1920, 1080);
        hidden.Hidden = true;
        var clear = Box("c", 0, 0, 1920, 1080);
        clear.Opacity = 0;
        var unfilled = Box("u", 0, 0, 1920, 1080);
        unfilled.Fill = null;
        var empty = Words("e", "  ", 0, 0, 1920, 1080);
        Assert.Empty(OverlayCollisions.VisibleRects(Of("nothing", hidden, clear, unfilled, empty)));
        Assert.False(OverlayCollisions.Collide(plate, Of("nothing", hidden, clear, unfilled, empty)));
        Assert.Empty(OverlayCollisions.CollidingWith(Of("nothing", hidden), [plate]));
    }

    [Fact]
    public void AMatteIsNotDrawnAndClipsWhatItMasks()
    {
        // The words' box is tall (they rise from below), but only the part inside the matte ever shows.
        var matte = Box("matte", 150, 850, 700, 100);
        var words = Words("words", "Name", 150, 850, 700, 400);
        words.MaskObjectId = "matte";
        var rects = OverlayCollisions.VisibleRects(Of("lt", matte, words));
        Assert.Equal([new SceneRect(150, 850, 700, 100)], rects);

        // Cut *out* by a matte, an object keeps its own box.
        words.MaskMode = MaskMode.Out;
        Assert.Equal([new SceneRect(150, 850, 700, 230)], OverlayCollisions.VisibleRects(Of("lt", matte, words)));
    }

    [Fact]
    public void ATurnedObjectCountsItsUprightBounds()
    {
        var bar = Box("bar", 900, 100, 400, 20);
        bar.RotationDegrees = 90;
        var rect = Assert.Single(OverlayCollisions.VisibleRects(Of("o", bar)));
        Assert.Equal(1090, rect.X, 6);
        Assert.Equal(0, rect.Y, 6);          // -90 before the canvas clips it
        Assert.Equal(20, rect.Width, 6);
        Assert.Equal(310, rect.Height, 6);
    }

    [Fact]
    public void TheGallerysDesignsFollowTheRule()
    {
        // The pair from the live show: "Speaker" was up and "Celebration" went on top of it.
        Assert.True(OverlayCollisions.Collide(Gallery("speaker.clean"), Gallery("celebration.glass")));
        Assert.True(OverlayCollisions.Collide(Gallery("speaker.covenant"), Gallery("celebration.covenant")));
        Assert.True(OverlayCollisions.Collide(Gallery("speaker.anthem"), Gallery("celebration.anthem")));

        // Every lower third in the gallery leaves a LIVE bug (top corner) up; the corner countdown clears a short name plate.
        var bug = Gallery("live.bug");
        foreach (var template in LowerThirdGallery.All.Where(t => t.Category is "Speaker" or "Scripture" or "Sermon Point" or "Song Credits" or "Giving" or "Celebration"))
            Assert.False(OverlayCollisions.Collide(bug, template.Make()), template.Id);
        Assert.False(OverlayCollisions.Collide(Gallery("countdown.corner"), Gallery("speaker.clean")));

        // A full-screen design takes everything down.
        Assert.True(OverlayCollisions.Collide(Gallery("soon.full"), bug));
        Assert.True(OverlayCollisions.Collide(Gallery("soon.full"), Gallery("speaker.clean")));
    }

    // MARK: Pictures count only where they draw (a motion template is one picture the size of the screen)

    private static SlideObject Picture(string id, double x, double y, double w, double h, MediaScaleMode mode = MediaScaleMode.Fit) => new()
    {
        Id = id, ObjectKind = SlideObjectKind.Media, Name = id, Text = "", X = x, Y = y, Width = w, Height = h, MediaId = id, MediaScaleMode = mode,
    };

    // A 16:9 picture, clear except a strap along the bottom left (as a name strap template draws).
    private static OverlayCollisions.DrawnPart? Strap(SlideObject o) =>
        o.MediaId == "strap" ? new OverlayCollisions.DrawnPart(new SceneSourceRect(0.08, 0.78, 0.4, 0.12), 16.0 / 9) : null;

    [Fact]
    public void AFullScreenPictureWithOneStrapOnlyTakesDownWhatTheStrapCovers()
    {
        // Seen on the church TV (2026-12-04): the animated name strap took the LIVE tag down with it.
        var template = Of("template", Picture("strap", 0, 0, 1920, 1080));
        var bug = Gallery("live.clock");
        var speaker = Of("speaker", Box("p", 150, 850, 700, 120));
        var corner = Of("corner", Box("p", 1500, 60, 300, 120));

        // Judged by its box, the picture covers everything.
        Assert.Equal(["bug", "speaker", "corner"], OverlayCollisions.CollidingWith(template, [Named(bug, "bug"), speaker, corner]));
        // Judged by what it draws, only the lower third under the strap goes.
        Assert.Equal(["speaker"], OverlayCollisions.CollidingWith(template, [Named(bug, "bug"), speaker, corner], drawnPart: Strap));
        // And the other way round: a new lower third takes the strap down, a LIVE tag doesn't.
        Assert.Equal(["template"], OverlayCollisions.CollidingWith(speaker, [template], drawnPart: Strap));
        Assert.Empty(OverlayCollisions.CollidingWith(bug, [template], drawnPart: Strap));

        var drawn = Assert.Single(OverlayCollisions.VisibleRects(template, drawnPart: Strap));
        Assert.Equal((153.6, 842.4, 768, 129.6), (Math.Round(drawn.X, 1), Math.Round(drawn.Y, 1), Math.Round(drawn.Width, 1), Math.Round(drawn.Height, 1)));
    }

    private static Overlay Named(Overlay overlay, string id)
    {
        overlay.Id = id;
        return overlay;
    }

    [Fact]
    public void ThePictureIsPlacedInItsBoxTheWayItIsDrawn()
    {
        var frame = new SceneRect(100, 100, 800, 800);
        var all = new OverlayCollisions.DrawnPart(new SceneSourceRect(0, 0, 1, 1), 2); // twice as wide as tall
        // Fitted whole: 800 × 400, in the middle of the square box.
        Assert.Equal(new SceneRect(100, 300, 800, 400), OverlayCollisions.Drawn(frame, all, MediaScaleMode.Fit));
        // Filling the box (the default): 1600 × 800, cropped to the box.
        Assert.Equal(frame, OverlayCollisions.Drawn(frame, all, MediaScaleMode.Fill));
        Assert.Equal(frame, OverlayCollisions.Drawn(frame, all, null));
        // Its right half, filling: the picture's 800–1600 px, of which the box shows 400–1200, so the box's right half.
        var rightHalf = all with { Box = new SceneSourceRect(0.5, 0, 0.5, 1) };
        Assert.Equal(new SceneRect(500, 100, 400, 800), OverlayCollisions.Drawn(frame, rightHalf, MediaScaleMode.Fill));
        // Stretched: shares of the box itself.
        Assert.Equal(new SceneRect(500, 100, 400, 800), OverlayCollisions.Drawn(frame, rightHalf, MediaScaleMode.Stretch));
        // Scale and Blur fills the box with a blurred copy.
        Assert.Equal(frame, OverlayCollisions.Drawn(frame, rightHalf, MediaScaleMode.ScaleAndBlur));
    }

    [Fact]
    public void APictureWithNothingInItCollidesWithNothing()
    {
        var empty = Of("empty", Picture("clear", 0, 0, 1920, 1080));
        var speaker = Of("speaker", Box("p", 150, 850, 700, 120));
        OverlayCollisions.DrawnPart? Nothing(SlideObject o) => new OverlayCollisions.DrawnPart(new SceneSourceRect(0, 0, 0, 0), 16.0 / 9);
        Assert.Empty(OverlayCollisions.VisibleRects(empty, drawnPart: Nothing));
        Assert.Empty(OverlayCollisions.CollidingWith(empty, [speaker], drawnPart: Nothing));
    }

    [Fact]
    public void TheDrawnPartIsTheBoxAroundThePixelsThatArentSeeThrough()
    {
        // 10 × 5 pixels, clear, with a solid block at x 2–5, y 3–4 and one faint pixel (a shadow's far edge) at 9, 0.
        const int w = 10, h = 5;
        var pixels = new byte[w * h * 4];
        for (var y = 3; y <= 4; y++)
            for (var x = 2; x <= 5; x++)
                pixels[(y * w + x) * 4 + 3] = 255;
        pixels[(0 * w + 9) * 4 + 3] = (byte)(OverlayCollisions.DrawnAlpha - 1);
        var part = OverlayCollisions.DrawnPartOf(pixels, w, h);
        Assert.Equal(new SceneSourceRect(0.2, 0.6, 0.4, 0.4), part.Box);
        Assert.Equal(2, part.Aspect);

        // Nothing drawn at all: an empty box. Pixels missing: the whole picture, to be safe.
        Assert.Equal(new SceneSourceRect(0, 0, 0, 0), OverlayCollisions.DrawnPartOf(new byte[w * h * 4], w, h).Box);
        Assert.Equal(new SceneSourceRect(0, 0, 1, 1), OverlayCollisions.DrawnPartOf(new byte[8], w, h).Box);
    }
}
