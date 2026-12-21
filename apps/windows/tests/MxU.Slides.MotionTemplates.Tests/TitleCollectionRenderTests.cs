using System.Diagnostics;
using MxU.Slides.Core.Motion;
using MxU.Slides.Core.Openers;
using MxU.Slides.MotionTemplates.Lottie;
using MxU.Slides.MotionTemplates.Openers;
using SkiaSharp;

namespace MxU.Slides.MotionTemplates.Tests;

// Phase 25's title looks, drawn: every look draws every ready-made card without failing and keeps
// its words inside the title-safe area; Yoruba never loses a letter; the same frame is the same
// picture every time (also when drawn in bands on several threads); a loop comes round exactly; and
// each set piece costs a 1080p frame no more than its budget. The budget test times things, so it
// runs one at a time with the other heavy tests.
[Collection(EncodingCollection.Name)]
public sealed class TitleCollectionRenderTests
{
    private static FolderFonts Fonts => LottieRendererTests.ShippedFonts;

    private static IEnumerable<OpenerLook> NewLooks => OpenerLooks.All.Skip(7);

    [Fact]
    public void EveryLookDrawsEveryReadyMadeCardInsideTheTitleSafeArea()
    {
        const int w = 256, h = 144;
        using var crew = new RenderCrew("Title cards", 1);
        using var target = new LottieFrame(w, h);
        var safe = new SKRect(0.05f * w, 0.05f * h, 0.95f * w, 0.95f * h);
        foreach (var look in OpenerLooks.All)
            foreach (var card in TitleCards.All)
            {
                var plan = OpenerPlan.For(card.Recipe with { Look = look.Id });
                using var renderer = new OpenerRenderer(plan, w, h, crew, Fonts);
                foreach (var at in new[] { 0.6, plan.TitleLands + 0.6, plan.Seconds - 0.5 })
                    renderer.Render(plan.FrameAt(at) with { ShowBackground = false }, (long)(at * 30), target);
                // Once the title has landed, every word is inside the title-safe area (with the camera's push).
                renderer.Render(plan.FrameAt(plan.TitleLands + 0.6) with { ShowBackground = false }, 0, target);
                var words = renderer.WordsAt;
                Assert.False(words.IsEmpty, $"{look.Id} × {card.Id}: no words");
                Assert.True(safe.Contains(words), $"{look.Id} × {card.Id}: words at {words}, outside {safe}");
            }
    }

    [Fact]
    public void YorubaNeverLosesALetter()
    {
        const string yoruba = "Ẹ káàbọ̀ sí Ìjọ Ọlọ́run · Ìsìn Ọjọ́ Àìkú · ṣé";
        using var crew = new RenderCrew("Yoruba", 1);
        foreach (var look in OpenerLooks.All)
        {
            using var renderer = new OpenerRenderer(OpenerPlan.For(OpenerRecipe.For(OpenerKind.Welcome) with { Look = look.Id }), 320, 180, crew, Fonts);
            foreach (var role in new[] { OpenerRole.Title, OpenerRole.Kicker, OpenerRole.Subtitle })
            {
                var face = renderer.FaceFor(role, yoruba);
                using var font = new SKFont(face, 40);
                foreach (var text in new[] { yoruba, yoruba.ToUpperInvariant() })
                {
                    var composed = text.Normalize(System.Text.NormalizationForm.FormC).Replace(" ", "");
                    Assert.True(font.ContainsGlyphs(composed), $"{look.Id} {role}: {face.FamilyName} lacks a letter of {text}");
                }
            }
        }
        // And the Yoruba card's words really appear: its frame has many more lit pixels than an empty one.
        var card = TitleCards.Find("welcome-yoruba")!.Recipe;
        var plan = OpenerPlan.For(card);
        var withWords = Draw(plan, plan.TitleLands + 1, 320, 180);
        var without = Draw(OpenerPlan.For(card with { Title = "", Subtitle = "", Church = "" }), plan.TitleLands + 1, 320, 180);
        Assert.True(Difference(withWords, without) > 600, "the Yoruba words weren't drawn");
    }

    [Fact]
    public void TheSameFrameIsTheSamePictureEveryTime()
    {
        // 1280×720 is drawn in bands on several threads: the bands must not change the picture.
        using var crew = new RenderCrew("Title frames", 3);
        foreach (var look in NewLooks)
        {
            var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Welcome) with { Look = look.Id, Church = "Ìjọ Ọlọ́run", Title = "Ẹ káàbọ̀" });
            foreach (var at in new[] { 1.4, plan.TitleLands + 1.5 })
            {
                var once = Draw(plan, at, 1280, 720, crew);
                var again = Draw(plan, at, 1280, 720, crew);
                Assert.True(once.AsSpan().SequenceEqual(again), $"{look.Id} at {at}s differs between two drawings");
            }
        }
    }

    [Fact]
    public void AGivingLoopInANewLookComesRoundExactly()
    {
        foreach (var look in NewLooks)
        {
            var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Offering) with { Look = look.Id, Seconds = 8 });
            using var crew = new RenderCrew("Title loop", 1);
            var first = DrawFrame(plan, 0, crew);
            var round = DrawFrame(plan, plan.FrameCount, crew);
            Assert.True(first.AsSpan().SequenceEqual(round), $"{look.Id}: the loop's last frame doesn't lead into its first");
        }
    }

    /// <summary>
    /// Each new look's own drawing (its words and set piece, without the motion background, which
    /// is timed by Phase 13's own tests) stays within budget at 1080p: 120 ms a frame on average, a
    /// generous ceiling for a test machine (this PC measures 3–35 ms in a release build; see
    /// docs/phase25/title-collection.md). It catches a set piece that has become far slower.
    /// </summary>
    [Fact]
    public void EachSetPieceStaysWithinItsFrameBudget()
    {
        using var crew = new RenderCrew("Title budget");
        using var target = new LottieFrame(1920, 1080);
        var report = new List<string>();
        foreach (var look in NewLooks)
        {
            var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Welcome) with { Look = look.Id, Church = "Ìjọ Ọlọ́run", Title = "Ẹ káàbọ̀", Subtitle = "Ìsìn Ọjọ́ Àìkú" });
            using var renderer = new OpenerRenderer(plan, 1920, 1080, crew, Fonts);
            // Once through first, so pictures made once and kept (a pattern, the paper) aren't counted.
            for (var s = 0.0; s < plan.Seconds; s += 0.25) renderer.Render(plan.FrameAt(s) with { ShowBackground = false }, 0, target);
            var clock = Stopwatch.StartNew();
            var frames = 0;
            for (var s = 0.1; s < plan.Seconds; s += 0.4, frames++) renderer.Render(plan.FrameAt(s) with { ShowBackground = false }, 0, target);
            var average = clock.Elapsed.TotalMilliseconds / frames;
            report.Add($"{look.Id} {average:0} ms");
            Assert.True(average < 120, $"{look.Id} takes {average:0} ms a 1080p frame ({string.Join(", ", report)})");
        }
        TestContext.Current.TestOutputHelper?.WriteLine(string.Join(", ", report));
    }

    private static byte[] Draw(OpenerPlan plan, double seconds, int w, int h, RenderCrew? crew = null)
    {
        using var own = crew is null ? new RenderCrew("Title draw", 1) : null;
        using var renderer = new OpenerRenderer(plan, w, h, crew ?? own!, Fonts);
        using var target = new LottieFrame(w, h);
        renderer.Render(plan.FrameAt(seconds), (long)Math.Round(seconds * plan.Recipe.FrameRate), target);
        return [.. target.Pixels];
    }

    private static byte[] DrawFrame(OpenerPlan plan, long index, RenderCrew crew)
    {
        using var renderer = new OpenerRenderer(plan, 320, 180, crew, Fonts);
        using var target = new LottieFrame(320, 180);
        renderer.Render(index, target);
        return [.. target.Pixels];
    }

    /// <summary>How many pixels differ noticeably between two pictures.</summary>
    private static int Difference(byte[] a, byte[] b)
    {
        var count = 0;
        for (var i = 0; i < a.Length; i += 4)
            if (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) > 90) count++;
        return count;
    }
}
