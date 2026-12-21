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
            // Nothing at all before it comes in or after it has gone: not a line, not a dot left on the TV.
            Assert.True(first == 0 && gone == 0, $"{id}: {first} at the start and {gone} at the end");
            // Part-way in, it's on its way: neither nothing nor the held picture.
            renderer.Render(segments.InEnd + 10, target);
            var settled = target.Pixels.ToArray();
            renderer.Render(segments.InEnd * 0.5, target);
            Assert.NotEqual(settled, target.Pixels);
        }
    }

    private static readonly string[] NewStarters = ["starter.speaker-strap", "starter.sermon-point", "starter.announcement-card", "starter.offering", "starter.welcome"];

    [Fact]
    public void TheNewStartersSetTheirWordsInAFontWithYorubaLetters()
    {
        // Every typed word is in Montserrat (Sermon Point's figure alone is in Bebas: it's always a number),
        // and the shipped Montserrat has ẹ ọ ṣ and the tone marks.
        foreach (var id in NewStarters)
        {
            var json = StarterMotionTemplates.All.Single(s => s.Id == id).Make().Root.ToJsonString();
            var fonts = System.Text.RegularExpressions.Regex.Matches(json, "\"f\":\"([^\"]+)\"").Select(m => m.Groups[1].Value).Distinct().ToList();
            Assert.All(fonts.Where(f => f != "BebasNeue-Regular"), f => Assert.StartsWith("Montserrat-", f));
            foreach (var font in fonts.Where(f => f.StartsWith("Montserrat-", StringComparison.Ordinal)))
            {
                using var face = SKTypeface.FromFile(Path.Combine(AppContext.BaseDirectory, "Fonts", font + ".ttf"));
                Assert.NotNull(face);
                using var probe = new SKFont(face);
                Assert.True(probe.ContainsGlyphs("ẸẹỌọṢṣ\u0300\u0301ÀÁÈÉÌÍÒÓÙÚàáèéìíòóùú"), $"{id}: {font} lacks a Yoruba letter");
            }
        }
    }

    [Fact]
    public void LongAndYorubaWordsStayOnTheirPlates()
    {
        // Each template's words, filled with long Yoruba, at its hold: drawn, and nothing outside the shapes' own area.
        const string yoruba = "Ẹ kú àbọ̀ sí Ìsìn Ọpẹ́ Ọdún Tuntun: Ọlọ́run jẹ́ olóòótọ́ ní gbogbo ìgbà";
        foreach (var id in NewStarters)
        {
            var original = StarterMotionTemplates.All.Single(s => s.Id == id).Make();
            var values = MotionFields.Discover(original).Where(f => f.Kind == MotionFieldKind.Text && f.Label != "Number").ToDictionary(f => f.Id, _ => yoruba);
            var document = MotionFields.Apply(original, values);
            var segments = MotionTimeline.SegmentsOf(document);
            using var renderer = new LottieRenderer(document, Fonts);
            using var target = new LottieFrame(1920, 1080);
            renderer.Render(segments.InEnd + 10, target);
            var pixels = target.Pixels.ToArray();
            // Nothing in the 5 % title-safe margin that a TV's overscan cuts off.
            var outside = 0;
            for (var y = 0; y < 1080; y++)
                for (var x = 0; x < 1920; x++)
                    if ((x < 96 || x >= 1824 || y < 54 || y >= 1026) && pixels[(y * 1920 + x) * 4 + 3] > 8) outside++;
            Assert.True(outside == 0, $"{id}: {outside} pixels in the overscan margin");
        }
    }

    [Fact]
    public void TheWelcomeTemplateHasAPlateAndNoGlow()
    {
        // Over a camera or a keyer, everything is on an opaque dark plate: outside the plate, nothing at all.
        var document = StarterMotionTemplates.Welcome();
        Assert.DoesNotContain("Glow", MotionFields.Discover(document).Select(f => f.Label));
        using var renderer = new LottieRenderer(document, Fonts);
        using var target = new LottieFrame(1920, 1080);
        renderer.Render(MotionTimeline.SegmentsOf(document).InEnd + 10, target);
        var p = target.Pixels;
        var outside = 0;
        for (var y = 0; y < 1080; y++)
            for (var x = 0; x < 1920; x++)
                if ((x < 160 - 2 || x >= 1760 + 2 || y < 260 - 2 || y >= 760 + 2) && p[(y * 1920 + x) * 4 + 3] > 0) outside++;
        Assert.Equal(0, outside);
        // The plate is mostly opaque behind the words.
        Assert.True(p[(300 * 1920 + 300) * 4 + 3] > 180);
    }

    private static (int Left, int Right, int Top, int Bottom) Ink(byte[] p, int width, int height)
    {
        var (l, r, t, b) = (width, -1, height, -1);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var i = (y * width + x) * 4;
                if (p[i] < 200 || p[i + 1] < 200 || p[i + 2] < 200) continue;
                (l, r, t, b) = (Math.Min(l, x), Math.Max(r, x), Math.Min(t, y), Math.Max(b, y));
            }
        return (l, r, t, b);
    }

    [Theory]
    [InlineData(OpenerKind.Event)]
    [InlineData(OpenerKind.SermonTitle)]
    [InlineData(OpenerKind.Welcome)]
    public void ATallCardFitsBetweenTheCinemaBars(OpenerKind kind)
    {
        // The longest words the window allows, in Cinematic: everything stays between the bars.
        var plan = OpenerPlan.For(OpenerRecipe.For(kind) with
        {
            Look = "cinematic", EventDate = new DateOnly(2026, 12, 24),
            Title = "The Lord Is My Shepherd I Shall Not Want For Anything", Subtitle = "A long series name that goes on and on",
            EventTime = "6:30 pm until late in the evening with refreshments", Place = "The main hall and the upstairs rooms",
            Details = "Carols and mince pies\nA warm welcome for all\nGames for the children\nA short talk\nRefreshments after\nParking at the back\nBring a friend",
        });
        var bar = (int)Math.Ceiling(H * (1 - W / 2.39 / H) / 2);
        var picture = Draw(plan, 5);
        var ink = Ink(picture, W, H);
        Assert.True(ink.Bottom > 0, "words drawn");
        // (The bars are drawn over everything, so words under them are cut off at the bar's edge: none may reach it.)
        Assert.True(ink.Top > bar + 1 && ink.Bottom < H - bar - 2, $"words from row {ink.Top} to {ink.Bottom}, bars below {bar} and from {H - bar}");
    }

    [Fact]
    public void ATallAnnouncementFitsBetweenTheCinemaBars()
    {
        // A card with a date (so a chip), a two-line title and a seven-line body, beside a photo.
        var photo = Picture("hall2.jpg", 800, 600, new SKColor(40, 40, 160));
        var body = "Teachers meet Saturday 9 January at 10 am\nin the hall\nBring your Bible\nand a notebook\nLunch is provided\nTell the office by Thursday\nAll welcome";
        var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Announcements) with { Look = "cinematic", Cards = [new("Sunday School Teachers Meeting and Training Morning", body, photo)] });
        Assert.NotNull(plan.FrameAt(3).Cards.Single().Chip);
        var bar = (int)Math.Ceiling(H * (1 - W / 2.39 / H) / 2);
        var drawn = Draw(plan, 3);
        if (Environment.GetEnvironmentVariable("MXU_OPENER_PICTURES") is { Length: > 0 } folder)
        {
            using var bitmap = new SKBitmap(new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul));
            System.Runtime.InteropServices.Marshal.Copy(drawn, 0, bitmap.GetPixels(), drawn.Length);
            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(folder, "tall-announcement.png"), data.ToArray());
        }
        var ink = Ink(drawn, W, H);
        Assert.True(ink.Top > bar + 1 && ink.Bottom < H - bar - 2, $"words from row {ink.Top} to {ink.Bottom}, bars below {bar} and from {H - bar}");
    }

    [Fact]
    public void ASplitPhotoReachesTheEdgesAllTheWayRound()
    {
        // The words' camera drifts in a loop; the photo panel is taller than the screen, so no strip of background shows at its top or bottom.
        var photo = Picture("red.jpg", 800, 600, new SKColor(220, 40, 40));
        var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Announcements) with { Look = "serif", CardSeconds = 10, Cards = [new("Small Groups", "Sign up today", photo)] });
        foreach (var t in new[] { 1.25, 3.75, 6.25, 8.75 })
        {
            var picture = Draw(plan, t);
            foreach (var y in new[] { 0, H - 1 })
                Assert.True(At(picture, W - 20, y) is { R: > 160, G: < 90 }, $"at {t} s row {y}: {At(picture, W - 20, y)}");
        }
    }

    [Fact]
    public void AnAccentTypedOnItsOwnStaysOnItsLetter()
    {
        // Minimal spreads its title's letters out (tracking). "Ọ" with a combining grave takes the same room as "Ọ" alone:
        // the accent sits on its letter instead of in the gap after it, at rest and while the letters arrive.
        string[] words = ["\u1ECC\u0300\u1ECC\u0300\u1ECC\u0300", "\u1ECC\u1ECC\u1ECC"];
        var widths = words.Select(title =>
        {
            var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Bumper) with { Look = "minimal", Title = title, Subtitle = "" });
            var ink = Ink(Draw(plan, 4), W, H);
            return ink.Right - ink.Left;
        }).ToList();
        // (An accent's own ink may reach a few pixels past its letter; three misplaced accents would add three tracking gaps, about 20 px here.)
        Assert.True(Math.Abs(widths[0] - widths[1]) <= 6, $"with accents {widths[0]} px, without {widths[1]} px");
    }
}
