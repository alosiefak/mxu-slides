using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Branding;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Outputs;
using MxU.Slides.Core.Scene;

namespace MxU.Slides.Core.Tests.Branding;

// The corner logo (Branding/CornerLogo.cs, ShowState.CornerLogo.cs): a small logo in a corner of
// the screen that rolls through a list of pictures. Windows only.
public class CornerLogoTests
{
    private static readonly SceneSize Canvas = SceneSize.Hd;

    private static MediaItem Logo(string id = "logo-1", int width = 800, int height = 400) => new()
    {
        Id = id, Name = "Church logo", MediaKind = MediaKind.Image, PixelWidth = width, PixelHeight = height,
    };

    private static int Shown(ShowState show, double at) =>
        AnimationEvaluator.Resolve(show.AnimatedScene(Canvas), at)[LayerKind.Overlays].Items.Count(item => item.Item.Render.Opacity > 0.001);

    [Fact]
    public void ItSitsInItsCornerAtTheSizeAsked()
    {
        var settings = new CornerLogoSettings(Size: 0.1, Margin: 0.05);
        var frame = CornerLogos.Frame(settings, 2, Canvas);
        Assert.Equal(108, frame.Height);
        Assert.Equal(216, frame.Width);
        Assert.Equal(54, frame.Y);
        Assert.Equal(1920 - 54, frame.Right);

        var bottomLeft = CornerLogos.Frame(settings with { Corner = LogoCorner.BottomLeft }, 2, Canvas);
        Assert.Equal(54, bottomLeft.X);
        Assert.Equal(1080 - 54, bottomLeft.Bottom);
    }

    [Fact]
    public void ACardKeepsTheGapFromTheEdge()
    {
        var settings = new CornerLogoSettings(Size: 0.1, Margin: 0.05, Plate: LogoPlate.White, Corner: LogoCorner.BottomLeft);
        var overlay = CornerLogos.Overlay(settings, Logo(), Canvas, "corner-logo-1");
        var card = overlay.Objects[0];
        Assert.Equal(54, card.X!.Value, 1);
        Assert.Equal(1080 - 54, card.Y!.Value + card.Height!.Value, 1);
        // The picture sits inside the card, the same distance from every side of it.
        var picture = overlay.Objects[1];
        Assert.Equal(picture.X!.Value - card.X.Value, picture.Y!.Value - card.Y.Value, 1);
    }

    [Fact]
    public void AVeryWideLogoIsKeptToAThirdOfTheScreen()
    {
        var frame = CornerLogos.Frame(new CornerLogoSettings(Size: 0.3), 10, Canvas);
        Assert.Equal(640, frame.Width);
        Assert.Equal(64, frame.Height);
    }

    [Fact]
    public void SettingsOutOfRangeAreBroughtBack()
    {
        var tidy = new CornerLogoSettings(Logos: ["a", "a", "", "b"], Size: 5, Seconds: 0, Opacity: double.NaN).Tidied();
        Assert.Equal(["a", "b"], tidy.Ids);
        Assert.Equal(CornerLogoSettings.MaximumSize, tidy.Size);
        Assert.Equal(CornerLogoSettings.MinimumSeconds, tidy.Seconds);
        Assert.Equal(1, tidy.Opacity);
    }

    [Fact]
    public void TheListGoesRound()
    {
        Assert.Equal(1, CornerLogos.Next(0, 3));
        Assert.Equal(0, CornerLogos.Next(2, 3));
        Assert.Equal(0, CornerLogos.Next(0, 1));
        Assert.Equal(0, CornerLogos.Next(5, 0));
    }

    [Theory]
    [InlineData(LogoMotion.Spin)]
    [InlineData(LogoMotion.Zoom)]
    [InlineData(LogoMotion.Slide)]
    [InlineData(LogoMotion.Fade)]
    public void EveryMotionArrivesBreathesAndLeaves(LogoMotion motion)
    {
        var overlay = CornerLogos.Overlay(new CornerLogoSettings(Motion: motion, Plate: LogoPlate.White, Seconds: 12), Logo(), Canvas, "corner-logo-1");
        Assert.Equal(["plate", "logo"], overlay.Objects.Select(o => o.Id));
        Assert.Equal("logo-1", overlay.Objects[1].MediaId);
        // Nothing waits for a click (an overlay never gets one), and there is a way off.
        Assert.Equal(0, AnimationSequence.ClickCount(overlay.Objects, overlay.AnimationOrder));
        Assert.Equal(CornerLogos.ExitSeconds, AnimationSequence.ExitDuration(overlay.Objects, overlay.AnimationOrder), 3);
        Assert.Empty(AnimationSequence.Warnings(overlay.Objects, overlay.AnimationOrder));
        // The card and the picture move together: the same steps at the same moments.
        var steps = AnimationSequence.SceneSteps(overlay.Objects, overlay.AnimationOrder);
        Assert.Equal(steps["plate"].Select(s => (s.Kind, s.StartOffset, s.Duration)), steps["logo"].Select(s => (s.Kind, s.StartOffset, s.Duration)));
        Assert.Equal(CornerLogos.Breaths(12), steps["logo"].Count(s => s.Kind == SceneAnimationKind.Emphasis));
        Assert.True(CornerLogos.Breaths(12) >= 2);
    }

    [Fact]
    public void WithNoCardThereIsOnlyThePicture()
    {
        var overlay = CornerLogos.Overlay(new CornerLogoSettings(), Logo(), Canvas, "corner-logo-1");
        Assert.Equal(["logo"], overlay.Objects.Select(o => o.Id));
    }

    [Fact]
    public void ClearingTheShowLeavesTheLogoUp()
    {
        var show = new ShowState();
        var settings = new CornerLogoSettings(On: true);
        show.ShowCornerLogo(canvas => CornerLogos.Overlay(settings, Logo(), canvas, "corner-logo-1"), 100);
        Assert.Equal(1, Shown(show, 103));
        Assert.Empty(show.LiveOverlays);

        show.Clear(ShowFunction.Overlays);
        show.ClearAll();
        Assert.True(show.HasCornerLogo);
        Assert.Equal(1, Shown(show, 104));
        // The show counts as empty: a logo alone doesn't hold up a backup or mark the show as live.
        Assert.True(show.IsEmpty);
    }

    [Fact]
    public void TakingItOffPlaysItsWayOffThenItIsGone()
    {
        var show = new ShowState();
        show.ShowCornerLogo(canvas => CornerLogos.Overlay(new CornerLogoSettings(), Logo(), canvas, "corner-logo-1"), 100);
        show.HideCornerLogo(110);
        // A logo leaving is not a cue leaving: the show's own sweep neither waits for it nor takes it.
        Assert.False(show.HasPendingExits);
        Assert.True(show.CornerLogoIsLeaving);
        Assert.False(show.SweepFinishedExits(200));
        Assert.False(show.SweepCornerLogos(110.2));
        Assert.True(show.HasCornerLogo);
        Assert.True(show.SweepCornerLogos(110 + CornerLogos.ExitSeconds + 0.01));
        Assert.False(show.HasCornerLogo);
        Assert.False(show.CornerLogoIsLeaving);
    }

    [Fact]
    public void TheNextLogoArrivesOnlyWhenTheLastHasGone()
    {
        var show = new ShowState();
        var settings = new CornerLogoSettings(Motion: LogoMotion.Fade);
        show.ShowCornerLogo(canvas => CornerLogos.Overlay(settings, Logo("a"), canvas, "corner-logo-1"), 100);
        var arrives = show.ShowCornerLogo(canvas => CornerLogos.Overlay(settings, Logo("b"), canvas, "corner-logo-2"), 112);
        Assert.Equal(112 + CornerLogos.ExitSeconds, arrives, 3);

        // Which logo's pieces can be seen at a moment ("1" is the first to go up, "2" the second).
        string[] Media(double at) => AnimationEvaluator.Resolve(show.AnimatedScene(Canvas), at)[LayerKind.Overlays].Items
            .Where(item => item.Item.Render.Opacity > 0.001)
            .Select(item => item.Item.Id.Contains("corner-logo-1") ? "a" : "b").ToArray();

        Assert.Equal(["a"], Media(111));
        Assert.Equal(["a"], Media(112.2));               // the first is on its way off; the second has not started
        show.SweepCornerLogos(arrives + 0.05);
        Assert.Equal(["b"], Media(arrives + 0.5));
        Assert.Equal(["b"], Media(arrives + 5));
    }

    [Fact]
    public void ANarrowerCanvasGetsItsOwnLayout()
    {
        var show = new ShowState();
        show.ShowCornerLogo(canvas => CornerLogos.Overlay(new CornerLogoSettings(), Logo(), canvas, "corner-logo-1"), 100);
        var narrow = new SceneSize(1440, 1080);
        var item = show.AnimatedScene(narrow)[LayerKind.Overlays].Items.Single();
        Assert.True(item.Render.Frame.Right <= 1440);
        Assert.True(show.AnimatedScene(Canvas)[LayerKind.Overlays].Items.Single().Render.Frame.Right > 1440);
    }

    [Fact]
    public void AKeyFeedKeepsTheLogo()
    {
        var show = new ShowState();
        show.ShowCornerLogo(canvas => CornerLogos.Overlay(new CornerLogoSettings(Plate: LogoPlate.Glass), Logo(), canvas, "corner-logo-1"), 100);
        var keyed = KeyFeeds.Apply(show.Scene(Canvas), KeyFeedMode.Green);
        Assert.Equal(2, keyed[LayerKind.Overlays].Items.Count);
    }
}
