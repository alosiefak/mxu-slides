using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Export;
using MxU.Slides.Core.Json;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Sermon;

namespace MxU.Slides.Core.Tests.Sermon;

// Phase 22: the Quote card for sermon points (made-up lines only).
public class QuoteCardTests
{
    private static Func<string> Ids()
    {
        var n = 0;
        return () => $"id-{++n}";
    }

    private static SlideObject Named(Slide slide, string name) => slide.Objects.Single(o => o.Name == name);

    [Fact]
    public void AContrastBreaksAtItsClausesAndALongLineIntoEvenPhrases()
    {
        Assert.Equal(["Grace qualifies you;", "obedience positions you."], QuoteCards.Phrases("Grace qualifies you; obedience positions you."));
        Assert.Equal(["Encounter changes everything."], QuoteCards.Phrases("Encounter changes everything."));
        var long3 = QuoteCards.Phrases("When you understand the purpose of a thing you will stop abusing it and start to honour it.");
        Assert.Equal(3, long3.Count);
        Assert.True(long3.Max(l => l.Length) - long3.Min(l => l.Length) < 14, string.Join(" | ", long3));
        Assert.True(QuoteCards.Phrases("When you understand the purpose of a thing you will stop abusing it and start to honour it.", most: 2).Count <= 2);
    }

    [Fact]
    public void TheCardHasTheEmphasisWordInGoldTheKickerTheRuleAndTheFooter()
    {
        var slide = QuoteCards.Build(new QuoteCard(new QuoteLine("Grace qualifies you; obedience positions you.", "obedience", "Point one", "Romans 5:2"), Preacher: "Pastor Ade Bello"), Ids());
        Assert.True(slide.Unthemed);
        Assert.Null(slide.BackgroundFill); // the motion background (or black) shows through
        var statement = Named(slide, QuoteCards.StatementName);
        Assert.Equal("Grace qualifies you;\nobedience positions you.", statement.Text);
        Assert.Equal(QuoteCards.SerifFont, statement.TextStyle!.FontName);
        var run = Assert.Single(statement.StyleRuns!);
        Assert.Equal((1, 0, "obedience".Length, QuoteCards.Gold), (run.Line, run.Column, run.Length, run.ColorHex));
        Assert.Equal("Point one", Named(slide, QuoteCards.KickerName).Text);
        Assert.Equal(TextTransform.Uppercase, Named(slide, QuoteCards.KickerName).TextStyle!.TextTransform);
        Assert.Equal("Pastor Ade Bello · Romans 5:2", Named(slide, QuoteCards.FooterName).Text);
        Assert.NotNull(Named(slide, QuoteCards.RuleName));
        Assert.True(statement.TextStyle.FontSize >= 72, "back-of-the-hall size");
        Assert.True(statement.TextStyle.LineHeightMultiple >= 1.04);
    }

    [Fact]
    public void EachPhraseRisesInTurnThenTheEmphasisWordLastAndAllWithoutAClick()
    {
        var slide = QuoteCards.Build(new QuoteCard(new QuoteLine("Grace qualifies you; obedience positions you.", "obedience")), Ids());
        var steps = Named(slide, QuoteCards.StatementName).AnimationSteps!;
        Assert.Equal(3, steps.Count); // two phrases, then the word
        Assert.Equal([0, 1], steps.Take(2).Select(s => s.Ranges![0].Line));
        Assert.Equal(StepAnimation.Blur, steps[2].Animation);
        Assert.Equal((1, 0, 9), (steps[2].Ranges![0].Line, steps[2].Ranges![0].Column, steps[2].Ranges![0].Length));
        // One press of Next per slide (section 76): nothing waits for a click, and nothing leaves by itself.
        var all = slide.Objects.SelectMany(o => o.AnimationSteps ?? []).ToList();
        Assert.DoesNotContain(all, s => s.Trigger == AnimationTrigger.OnClick || s.Kind == AnimationKind.Out);
        Assert.Equal(all.Select(s => s.Id).Order(), slide.AnimationOrder!.Order());
        // About 1.2–1.6 seconds to arrive, by the last step's end on the slide's clock.
        var times = AnimationSequence.Schedule(slide.Objects, slide.AnimationOrder);
        var arrived = all.Where(s => s.Kind == AnimationKind.In).Max(s => times[s.Id].Start + times[s.Id].Duration);
        Assert.InRange(arrived, 1.1, 1.8);
    }

    [Fact]
    public void StillHasNoMotionAndTheLowerThirdSitsOnABandAtTheBottom()
    {
        var line = new QuoteLine("Your altar determines your capacity.", "capacity", "Point two");
        var still = QuoteCards.Build(new QuoteCard(line, Still: true), Ids());
        Assert.All(still.Objects, o => Assert.Null(o.AnimationSteps));
        Assert.Null(still.AnimationOrder);

        var lower = QuoteCards.Build(new QuoteCard(line, QuoteLayout.LowerThird), Ids());
        Assert.DoesNotContain(lower.Objects, o => o.Name == QuoteCards.LightName); // nothing over the camera's picture above the band
        var plate = Named(lower, QuoteCards.PlateName);
        Assert.True(plate.Y >= 600 && plate.Y + plate.Height <= 1080);
        Assert.All(lower.Objects.Where(o => o.ObjectKind == SlideObjectKind.Text), o => Assert.True(o.Y >= 700, o.Name));
        Assert.True(Named(lower, QuoteCards.StatementName).Text.Split('\n').Length <= 2);
    }

    [Fact]
    public void AYorubaLineIsSetInAFontThatHasEveryLetter()
    {
        const string yoruba = "Ọlọ́run kì í pẹ́, ìfẹ́ Rẹ̀ kò ní ṣàì dé.";
        Assert.True(QuoteCards.SerifLacks(yoruba));
        Assert.False(QuoteCards.SerifLacks("Grace qualifies you; obedience positions you — é à ñ."));
        var slide = QuoteCards.Build(new QuoteCard(new QuoteLine(yoruba, "ìfẹ́")), Ids());
        var statement = Named(slide, QuoteCards.StatementName);
        Assert.Equal(QuoteCards.YorubaSafeFont, statement.TextStyle!.FontName);
        Assert.Equal(yoruba, statement.Text.Replace('\n', ' '));
        Assert.Single(statement.StyleRuns!);

        // The rule matches the real fonts: the serif lacks exactly these letters, and Montserrat has them all.
        var serif = TrueTypeFont.TryLoad(Path.Combine(BundledFonts.ShippedFolder, "DMSerifDisplay-Regular.ttf"))!;
        var safe = TrueTypeFont.TryLoad(Path.Combine(BundledFonts.ShippedFolder, "Montserrat-SemiBold.ttf"))!;
        foreach (var c in yoruba.Where(c => !char.IsWhiteSpace(c)))
        {
            Assert.True(safe.Has(c), $"Montserrat has U+{(int)c:X4}");
            Assert.Equal(!serif.Has(c), QuoteCards.SerifLacks(c.ToString()));
        }
    }

    [Fact]
    public void TheCardIsAnOrdinarySharedSlideAMacCanRead()
    {
        var slide = QuoteCards.Build(new QuoteCard(new QuoteLine("What you honour, you attract.", "honour", "Point four"), Preacher: "Pastor Ade Bello"), Ids());
        var json = MxuJson.Serialize(slide);
        var back = MxuJson.Deserialize<Slide>(json)!;
        Assert.Equal(json, MxuJson.Serialize(back));
        Assert.Equal(QuoteCards.Build(new QuoteCard(new QuoteLine("What you honour, you attract.", "honour", "Point four"), Preacher: "Pastor Ade Bello"), Ids()).Objects.Count, back.Objects.Count);
    }
}
