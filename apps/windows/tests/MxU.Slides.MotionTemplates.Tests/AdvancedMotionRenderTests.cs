using MxU.Slides.Core.Motion;
using MxU.Slides.Core.MotionTemplates;
using MxU.Slides.Core.Openers;
using MxU.Slides.MotionTemplates.Lottie;
using MxU.Slides.MotionTemplates.Openers;
using SkiaSharp;

namespace MxU.Slides.MotionTemplates.Tests;

// Phase 19's drawing: each new kind and look draws its words; frames are the same every time
// (particles and grain included); the offering loop's pixels come round; a split shows its photo
// edge to edge and a giving card its code on white; the cinema bars, the flash and words that
// move piece by piece show where the plan says; the five new starter templates come in and go out.
public sealed class AdvancedMotionRenderTests : IDisposable
{
    private const int W = 480, H = 270;
    private readonly string scratch = Path.Combine(Path.GetTempPath(), "Motion-" + Guid.NewGuid().ToString("N"));

    public AdvancedMotionRenderTests() => Directory.CreateDirectory(scratch);

    public void Dispose()
    {
        try { Directory.Delete(scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static FolderFonts Fonts => LottieRendererTests.ShippedFonts;

    private string Picture(string name, int width, int height, SKColor colour)
    {
        var path = Path.Combine(scratch, name);
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        surface.Canvas.Clear(colour);
        using var image = surface.Snapshot();
        using var data = image.Encode(name.EndsWith(".png", StringComparison.Ordinal) ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, 95);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    private static byte[] Draw(OpenerPlan plan, OpenerFrame frame, long index, int width = W, int height = H)
    {
        using var crew = new RenderCrew("Motion test", 1);
        using var renderer = new OpenerRenderer(plan, width, height, crew, Fonts);
        using var target = new LottieFrame(width, height);
        renderer.Render(frame, index, target);
        return [.. target.Pixels];
    }

    private static byte[] Draw(OpenerPlan plan, double seconds) => Draw(plan, plan.FrameAt(seconds), (long)(seconds * 30));

    private static (int B, int G, int R) At(byte[] p, int x, int y) => (p[(y * W + x) * 4], p[(y * W + x) * 4 + 1], p[(y * W + x) * 4 + 2]);

    private static int Bright(byte[] bgra) => Enumerable.Range(0, bgra.Length / 4).Count(i => bgra[i * 4] > 200 && bgra[i * 4 + 1] > 200 && bgra[i * 4 + 2] > 200);

    private static double Mean(byte[] bgra) => bgra.Where((_, i) => i % 4 != 3).Average(b => (double)b);

    [Theory]
    [InlineData(OpenerKind.Welcome, "cinematic")]
    [InlineData(OpenerKind.Welcome, "vibrant")]
    [InlineData(OpenerKind.SermonTitle, "cinematic")]
    [InlineData(OpenerKind.SermonTitle, "clean")]
    [InlineData(OpenerKind.Event, "vibrant")]
    [InlineData(OpenerKind.Event, "bold")]
    [InlineData(OpenerKind.Offering, "serif")]
    [InlineData(OpenerKind.Bumper, "minimal")]
    [InlineData(OpenerKind.Countdown, "broadcast")]
    public void EachKindAndLookDrawsItsWordsTheSameEveryTime(OpenerKind kind, string look)
    {
        var plan = OpenerPlan.For(OpenerRecipe.For(kind) with { Look = look, Seconds = kind == OpenerKind.Countdown ? 30 : 0 });
        var seconds = plan.HeroSeconds;
        var picture = Draw(plan, seconds);
        Assert.True(Bright(picture) > 150, $"{Bright(picture)} white pixels of words");
        Assert.Equal(picture, Draw(plan, seconds));
    }

    [Fact]
    public void TheOfferingLoopsPixelsComeRoundAndItsCodeSitsOnWhite()
    {
        var code = Picture("code.png", 25, 25, SKColors.Black);
        var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Offering) with { Look = "cinematic", Picture = code, Seconds = 8 });
        var first = Draw(plan, plan.Frame(0), 0);
        Assert.Equal(first, Draw(plan, plan.Frame(plan.FrameCount), plan.FrameCount));
        // The tile is white round a black code, on the right, inside the cinema bars.
        var middle = (int)(0.88 * W - 0.25 * H);
        Assert.True(At(first, (int)(0.88 * W - 0.5 * H) + 4, H / 2) is { R: > 230, G: > 230, B: > 230 }, $"tile {At(first, (int)(0.88 * W - 0.5 * H) + 4, H / 2)}");
        Assert.True(At(first, middle, H / 2) is { R: < 30, G: < 30, B: < 30 }, $"code {At(first, middle, H / 2)}");
        // Cinema bars top and bottom.
        Assert.True(At(first, W / 2, 3) is { R: < 12, G: < 12, B: < 12 } && At(first, W / 2, H - 4) is { R: < 12, G: < 12, B: < 12 });
    }

    [Fact]
    public void ASplitShowsItsPhotoEdgeToEdge()
    {
        var photo = Picture("hall.jpg", 800, 600, new SKColor(220, 40, 40));
        var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Event) with { Look = "clean", Picture = photo });
        var picture = Draw(plan, 5);
        foreach (var y in new[] { 2, H / 2, H - 3 })
            Assert.True(At(picture, W - 3, y) is { R: > 180, G: < 80 }, $"right edge row {y}: {At(picture, W - 3, y)}");
        Assert.True(At(picture, 10, H / 2).R < 120, "the words' side isn't the photo");
    }

    [Fact]
    public void AFlashLightsTheScreenThenClears()
    {
        var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Welcome) with { Look = "vibrant" });
        Assert.True(Mean(Draw(plan, 0.2)) > Mean(Draw(plan, 1.5)) + 60);
        Assert.Equal(0, Draw(plan, 0).Where((_, i) => i % 4 != 3).Max());
    }

    [Fact]
    public void WordsArrivePieceByPiece()
    {
        // Mid-way in, a title of several words is partly drawn: more than nothing, less than all.
        var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Bumper) with { Look = "vibrant", Title = "One Two Three Four", Subtitle = "", Transition = OpenerTransition.Fade });
        var rest = Bright(Draw(plan, 4));
        var arriving = Bright(Draw(plan, 0.9));
        Assert.True(arriving > 20 && arriving < rest * 0.85, $"{arriving} of {rest} white pixels");
        // At rest, the pieces are the line: the same picture as the line drawn whole (no motion).
        var frame = plan.FrameAt(4);
        var whole = frame with { Cards = [frame.Cards[0] with { Lines = [.. frame.Cards[0].Lines.Select(l => l with { Motion = null })] }] };
        var (a, b) = (Draw(plan, whole, 120), Draw(plan, frame, 120));
        var difference = a.Zip(b, (x, y) => Math.Abs(x - y)).Average();
        Assert.True(difference < 0.5 && Math.Abs(Bright(a) - Bright(b)) < Bright(a) * 0.03, $"the pieces at rest are the line (give or take a part of a pixel): {difference:0.00}");
    }

    [Fact]
    public void TheNewStarterTemplatesComeInHoldAndGoOut()
    {
        foreach (var id in new[] { "starter.speaker-strap", "starter.sermon-point", "starter.announcement-card", "starter.offering", "starter.welcome" })
        {
            var document = StarterMotionTemplates.All.Single(s => s.Id == id).Make();
            var segments = MotionTimeline.SegmentsOf(document);
            using var renderer = new LottieRenderer(document, Fonts);
            using var target = new LottieFrame(W, H);
            int Shown(double frame)
            {
                renderer.Render(frame, target);
                return Enumerable.Range(0, W * H).Count(i => target.Pixels[i * 4 + 3] > 0);
            }
            var first = Shown(0);
            var held = Shown(segments.InEnd + 10);
            var gone = Shown(segments.End - 0.01);
            Assert.True(held > 2000, $"{id}: {held} pixels while holding");
            Assert.True(first < held / 4 && gone < held / 4, $"{id}: {first} at the start and {gone} at the end, {held} holding");
            // Part-way in, it's on its way: neither nothing nor the held picture.
            renderer.Render(segments.InEnd + 10, target);
            var settled = target.Pixels.ToArray();
            renderer.Render(segments.InEnd * 0.5, target);
            Assert.NotEqual(settled, target.Pixels);
        }
    }
}
