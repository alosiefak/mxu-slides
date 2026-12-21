using MxU.Slides.Core.Json;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Openers;

namespace MxU.Slides.Core.Tests.Openers;

/// <summary>
/// Phase 19's motion toolkit and the openers built on it, none of which draws anything: the
/// easing curves, kinetic text, the particle field, the camera, date chips, the four new kinds,
/// the transitions, and old recipes still meaning what they meant.
/// </summary>
public sealed class AdvancedMotionTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "Motion-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    private static string Json(OpenerFrame frame) => System.Text.Encoding.UTF8.GetString(MxuJson.SerializeToUtf8(frame));

    // MARK: Easing

    [Fact]
    public void ASpringOvershootsThenRestsExactly()
    {
        Assert.Equal(0, Easing.Spring(0));
        Assert.Equal(1, Easing.Spring(1), 12);
        var samples = Enumerable.Range(0, 101).Select(i => Easing.Spring(i / 100.0, 0.5)).ToList();
        Assert.True(samples.Max() is > 1.1 and < 1.25, $"a bouncy spring peaks at {samples.Max():0.000}");
        Assert.True(Enumerable.Range(0, 101).Select(i => Easing.Spring(i / 100.0, 1)).Max() <= 1 + 1e-9, "a fully damped spring never overshoots");
        // Less damping, more bounce.
        Assert.True(Enumerable.Range(0, 101).Max(i => Easing.Spring(i / 100.0, 0.45)) > Enumerable.Range(0, 101).Max(i => Easing.Spring(i / 100.0, 0.7)));
        // Out of range is held at the ends.
        Assert.Equal((0.0, 1.0), (Easing.Spring(-3), Easing.Spring(7)));
    }

    [Fact]
    public void ABezierCurveMatchesTheCssOne()
    {
        // CSS "ease" (0.25, 0.1, 0.25, 1) is about 0.8024 halfway.
        Assert.Equal(0.8024, Easing.Bezier(0.5, 0.25, 0.1, 0.25, 1), 3);
        // A straight curve is the time itself.
        foreach (var x in new[] { 0.1, 0.37, 0.9 }) Assert.Equal(x, Easing.Bezier(x, 0.3, 0.3, 0.7, 0.7), 5);
        Assert.Equal((0.0, 1.0), (Easing.Bezier(0, 0.4, 0, 0.2, 1), Easing.Bezier(1, 0.4, 0, 0.2, 1)));
        // "Back out" goes past 1 and comes back.
        Assert.True(Enumerable.Range(1, 99).Max(i => Easing.BackOut(i / 100.0)) > 1.05);
        Assert.Equal(1, Easing.BackOut(1));
        // An ordinary curve only ever goes up.
        var last = 0.0;
        for (var i = 1; i <= 100; i++)
        {
            var y = Easing.Bezier(i / 100.0, 0.16, 1, 0.3, 1);
            Assert.True(y >= last - 1e-9);
            last = y;
        }
    }

    // MARK: Kinetic text

    [Theory]
    [InlineData(TextAnimator.Rise)]
    [InlineData(TextAnimator.Settle)]
    [InlineData(TextAnimator.Blur)]
    [InlineData(TextAnimator.Slide)]
    [InlineData(TextAnimator.Track)]
    [InlineData(TextAnimator.Pop)]
    [InlineData(TextAnimator.Wipe)]
    public void EveryPieceStartsHiddenAndEndsAtRest(TextAnimator animator)
    {
        foreach (var unit in new[] { TextUnit.Line, TextUnit.Word, TextUnit.Letter })
            for (var i = 0; i < 12; i++)
            {
                Assert.Equal(0, KineticText.State(new TextMotion(animator, unit, 0, 0), i, 12, i - 5.5).Opacity);
                Assert.Equal(UnitState.Rest, KineticText.State(new TextMotion(animator, unit, 1, 0), i, 12, i - 5.5));
                Assert.Equal(0, KineticText.State(new TextMotion(animator, unit, 1, 1), i, 12).Opacity);
            }
    }

    [Fact]
    public void PiecesArriveOneAfterAnother()
    {
        var motion = new TextMotion(TextAnimator.Rise, TextUnit.Letter, 0.3, 0);
        var states = Enumerable.Range(0, 10).Select(i => KineticText.State(motion, i, 10)).ToList();
        // The first letters are further in (more opaque, less far down) than the last.
        Assert.True(states[0].Opacity > states[9].Opacity);
        Assert.True(states[0].Y < states[9].Y);
        // A word ripples more slowly than a letter, and a long line never takes more than twice its move.
        Assert.True(KineticText.Stagger(TextUnit.Word, 5) > KineticText.Stagger(TextUnit.Letter, 5));
        Assert.True(KineticText.Stagger(TextUnit.Letter, 80) * 79 <= 1 + 1e-9);
        Assert.Equal(0, KineticText.Stagger(TextUnit.Line, 9));
    }

    [Fact]
    public void EachAnimatorMovesInItsOwnWay()
    {
        UnitState Mid(TextAnimator a, double fromCentre = 0) => KineticText.State(new TextMotion(a, TextUnit.Line, 0.1, 0), 0, 1, fromCentre);
        Assert.True(Mid(TextAnimator.Rise).Y > 0);                  // still below its place
        Assert.True(Mid(TextAnimator.Settle).Scale > 1.1);          // still too big
        Assert.True(Mid(TextAnimator.Blur).Blur > 0.05);            // still soft
        Assert.True(Mid(TextAnimator.Slide).X < 0);                 // still to the left
        Assert.True(Mid(TextAnimator.Slide).Reveal < 1);            // and partly wiped
        Assert.True(Mid(TextAnimator.Pop).Scale < 1.3);             // growing from small
        Assert.True(Mid(TextAnimator.Wipe) is { Reveal: < 1, X: 0, Y: 0 });
        // A tracking expand starts each letter closer to the middle than its place.
        Assert.True(Mid(TextAnimator.Track, fromCentre: 3).X < 0 && Mid(TextAnimator.Track, fromCentre: -3).X > 0);
    }

    // MARK: Particles and the camera

    [Theory]
    [InlineData(ParticleKind.Bokeh)]
    [InlineData(ParticleKind.Embers)]
    [InlineData(ParticleKind.Snow)]
    [InlineData(ParticleKind.Dust)]
    public void AParticleFieldIsTheSameEveryTimeAndComesRound(ParticleKind kind)
    {
        var a = ParticleField.At(kind, 0.37, seed: 3);
        Assert.Equal(ParticleField.CountOf(kind), a.Count);
        Assert.Equal(a, ParticleField.At(kind, 0.37, seed: 3));
        Assert.NotEqual(a, ParticleField.At(kind, 0.37, seed: 4));
        Assert.NotEqual(a, ParticleField.At(kind, 0.38, seed: 3));
        // Phase 1 is phase 0: the field loops with the background.
        var start = ParticleField.At(kind, 0, seed: 3);
        var round = ParticleField.At(kind, 1 - 1e-9, seed: 3);
        for (var i = 0; i < start.Count; i++)
        {
            Assert.Equal(start[i].X, round[i].X, 5);
            Assert.Equal(start[i].Y, round[i].Y, 5);
            Assert.Equal(start[i].Opacity, round[i].Opacity, 5);
        }
        Assert.All(a, p => Assert.True(p.X is > -0.1 and < 1.1 && p.Y is > -0.1 and < 1.1 && p.Opacity is >= 0 and <= 1 && p.Radius > 0));
        Assert.Empty(ParticleField.At(ParticleKind.None, 0.5));
    }

    [Fact]
    public void TheCameraPushesSteadilyAndDriftsRound()
    {
        Assert.Equal(OpenerCamera.Still, OpenerCamera.At(0, 10, 0, 0.05, 0));
        Assert.Equal(1.05, OpenerCamera.At(10, 10, 0, 0.05, 0).Zoom, 9);
        Assert.Equal(1.025, OpenerCamera.At(5, 10, 0, 0.05, 0).Zoom, 9);
        var a = OpenerCamera.At(3, 10, 0.2, 0, 0.01);
        var b = OpenerCamera.At(3, 10, 1.2, 0, 0.01);
        Assert.Equal(a.X, b.X, 9);
        Assert.Equal(a.Y, b.Y, 9);
        Assert.InRange(Math.Abs(a.X), 0.001, 0.01);
        // The background moves least, the words most.
        var camera = new OpenerCamera(1.1, 0.02, 0);
        Assert.True(camera.Layer(OpenerCamera.BackgroundDepth).Zoom < camera.Layer(OpenerCamera.PictureDepth).Zoom);
        Assert.Equal(camera, camera.Layer(OpenerCamera.WordsDepth));
    }

    // MARK: Date chips

    [Theory]
    [InlineData("Saturday 9 January", "SAT", "9", "JAN")]
    [InlineData("Join us on Jan 9th", "", "9", "JAN")]
    [InlineData("3rd of March, all day", "", "3", "MAR")]
    [InlineData("Youth Night: Friday at 7 pm in the hall", "FRI", "7", "PM")]
    [InlineData("Wednesday 7:30pm", "WED", "7:30", "PM")]
    public void ADateInTheWordsBecomesAChip(string text, string top, string big, string bottom) =>
        Assert.Equal(new DateChip(top, big, bottom), DateChip.Find(text));

    [Theory]
    [InlineData("Sign up at the welcome desk")]
    [InlineData("Doors open at 7 pm")]
    [InlineData("You may bring a friend")]
    [InlineData("")]
    public void NoDateNoChip(string text) => Assert.Null(DateChip.Find(text));

    [Fact]
    public void AKnownDayMakesItsChip() => Assert.Equal(new DateChip("THU", "24", "DEC"), DateChip.For(new DateOnly(2026, 12, 24)));

    [Theory]
    [InlineData("24 December 2026", "2026-12-24")]
    [InlineData("Thursday 24th Dec 2026", "2026-12-24")]
    [InlineData("2026-12-24", "2026-12-24")]
    [InlineData("24/12/2026", "2026-12-24")]
    [InlineData("December 24, 2026", "2026-12-24")]
    [InlineData("24 Dec", "2026-12-24")]
    [InlineData("21 December", "2026-12-21")]
    [InlineData("20 Dec", "2027-12-20")]
    [InlineData("29 Feb", "2028-02-29")]
    public void ADayTypedIsThatDay(string text, string expected) =>
        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            DateChip.ParseDay(text, new DateOnly(2026, 12, 21), System.Globalization.CultureInfo.GetCultureInfo("en-GB")));

    [Theory]
    [InlineData("")]
    [InlineData("soon")]
    [InlineData("32 December")]
    public void NotADayIsNoDay(string text) => Assert.Null(DateChip.ParseDay(text, new DateOnly(2026, 12, 21)));

    // MARK: The new kinds

    [Fact]
    public void AWelcomeComesInAsChurchWelcomeAndServiceWithAPush()
    {
        var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Welcome) with { Church = "Hope Chapel", Look = "clean" });
        Assert.Equal((10.0, 300), (plan.Seconds, plan.FrameCount));
        Assert.Equal((1.0, 1.0), (plan.FrameAt(0).Black, plan.FrameAt(10).Black));
        var middle = plan.FrameAt(5);
        Assert.Equal([(OpenerRole.Kicker, "Hope Chapel"), (OpenerRole.Hero, "Welcome"), (OpenerRole.Subtitle, "Sunday Service")],
            middle.Cards.Single().Lines.Select(l => (l.Role, l.Text)));
        Assert.All(middle.Cards.Single().Lines, l => Assert.Equal(1, l.Opacity));
        // The look moves its words piece by piece; the big word is set as the look's title.
        Assert.Equal(TextAnimator.Rise, middle.Cards.Single().Lines[1].Motion?.Animator);
        // The camera pushes in steadily over the whole video.
        Assert.True(plan.FrameAt(2).Camera!.Zoom < plan.FrameAt(8).Camera!.Zoom);
        // The light sweeps across once the words are in.
        Assert.Contains(Enumerable.Range(0, 300), f => plan.Frame(f).Cards.FirstOrDefault()?.Sweep is > 0 and < 1);
        Assert.Equal("Welcome · Sunday Service", plan.Recipe.SuggestedName());
    }

    [Fact]
    public void ASermonTitleShowsItsArtworkDarkenedBehindTheWords()
    {
        var recipe = OpenerRecipe.For(OpenerKind.SermonTitle) with { Picture = "series.jpg" };
        var plan = OpenerPlan.For(recipe);
        var frame = plan.FrameAt(5);
        Assert.Equal(["Rooted · Part 2", "Grace That Holds", "Guest speaker", "Ephesians 2:8"], frame.Cards.Single().Lines.Select(l => l.Text));
        Assert.Equal([OpenerRole.Kicker, OpenerRole.Title, OpenerRole.Subtitle, OpenerRole.Kicker], frame.Cards.Single().Lines.Select(l => l.Role));
        Assert.Equal("series.jpg", frame.Shots.Single().Path);
        Assert.False(frame.ShowBackground);
        Assert.InRange(frame.Scrim, 0.4, 0.7);
        Assert.True(plan.FrameAt(9).Shots[0].Zoom > plan.FrameAt(1).Shots[0].Zoom);
        // Without artwork, the motion background.
        Assert.True(OpenerPlan.For(recipe with { Picture = null }).FrameAt(5) is { ShowBackground: true, Shots.Count: 0, Scrim: 0 });
        // Cinematic: bars come in and stay; it starts with a push.
        var cinema = OpenerPlan.For(recipe with { Look = "cinematic", Picture = null });
        Assert.Equal((0.0, 1.0), (cinema.FrameAt(0.05).Letterbox, cinema.FrameAt(5).Letterbox));
        Assert.True(cinema.FrameAt(0.1).Camera!.Zoom > 1.1);
    }

    [Fact]
    public void AnEventHasADateChipAndAPhotoSplit()
    {
        var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Event) with { Picture = "hall.jpg" });
        var card = plan.FrameAt(5).Cards.Single();
        Assert.Equal(new DateChip("THU", "24", "DEC"), card.Chip);
        Assert.Equal(OpenerLayout.Split, card.Layout);
        Assert.Equal(["Carol Night", "6:30 pm  ·  Main hall", "Carols, mince pies and a warm welcome for all the family."], card.Lines.Select(l => l.Text));
        // No picture: words alone; no date: no chip.
        var plain = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Event) with { EventDate = null, EventTime = "", Place = "" }).FrameAt(5).Cards.Single();
        Assert.Equal((OpenerLayout.Stack, (DateChip?)null, 2), (plain.Layout, plain.Chip, plain.Lines.Count));
    }

    [Theory]
    [InlineData("serif")]
    [InlineData("cinematic")]
    [InlineData("vibrant")]
    public void AnOfferingLoopIsAlwaysReadableAndHasNoSeam(string look)
    {
        var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Offering) with { Look = look, Picture = "code.png", Seconds = 10 });
        Assert.True(plan.Recipe.Loops);
        Assert.Equal((10.0, 300), (plan.Seconds, plan.FrameCount));
        Assert.Equal(Json(plan.Frame(0)), Json(plan.Frame(plan.FrameCount)));
        Assert.Equal(10, plan.Background.Seconds);
        for (var f = 0; f < plan.FrameCount; f += 7)
        {
            var frame = plan.Frame(f);
            Assert.Equal(0, frame.Black);
            Assert.Equal(0, frame.Flash);
            var card = frame.Cards.Single();
            Assert.Equal(OpenerLayout.Giving, card.Layout);
            Assert.All(card.Lines, l => Assert.Equal(1, l.Opacity));
        }
        Assert.Equal((MediaClassification.Background, "Offering"), (plan.Recipe.Classification, plan.Recipe.SuggestedName()));
    }

    [Fact]
    public void AnnouncementCardsChooseTheirOwnLayouts()
    {
        var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Announcements) with
        {
            CardSeconds = 6,
            Cards = [new("Small Groups", "Sign up today", "groups.jpg"), new("Youth Night", "Friday at 7 pm"), new("Welcome", "Glad you're here")],
        });
        var cards = new[] { 2.0, 8, 14 }.Select(t => plan.FrameAt(t).Cards.Single()).ToList();
        Assert.Equal([OpenerLayout.Split, OpenerLayout.Stack, OpenerLayout.Stack], cards.Select(c => c.Layout));
        Assert.Equal([null, new DateChip("FRI", "7", "PM"), null], cards.Select(c => c.Chip));
    }

    // MARK: Transitions

    [Fact]
    public void AFlashOpensAndClosesInLight()
    {
        var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Bumper) with { Transition = OpenerTransition.Flash });
        Assert.Equal(1, plan.FrameAt(0).Black);
        Assert.InRange(plan.FrameAt(0.2).Flash, 0.95, 1);
        Assert.Equal(0, plan.FrameAt(0.3).Black);
        Assert.Equal(0, plan.FrameAt(4).Flash);
        Assert.True(plan.FrameAt(plan.Seconds - 0.25).Flash > 0.9);
        Assert.Equal(1, plan.FrameAt(plan.Seconds).Black);
        // The look's own when the recipe doesn't say: Vibrant flashes, Clean fades.
        Assert.Equal(OpenerTransition.Flash, (OpenerRecipe.For(OpenerKind.Bumper) with { Look = "vibrant" }).ResolvedTransition);
        Assert.Equal(OpenerTransition.Fade, OpenerRecipe.For(OpenerKind.Bumper).ResolvedTransition);
    }

    [Fact]
    public void APushGlidesInAndOut()
    {
        var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Bumper) with { Transition = OpenerTransition.Push, Look = "broadcast" });
        Assert.True(plan.FrameAt(0.05).Camera!.Zoom > 1.15);
        Assert.InRange(plan.FrameAt(4).Camera?.Zoom ?? 1, 0.99, 1.01);
        Assert.True(plan.FrameAt(plan.Seconds - 0.1).Camera!.Zoom > 1.1);
    }

    // MARK: Old recipes, new looks

    [Fact]
    public void APhase13RecipeStillMeansWhatItDid()
    {
        // As Phase 13 wrote it: none of the new fields.
        var written = System.Text.Json.Nodes.JsonNode.Parse(MxuJson.SerializeToUtf8(new OpenerRecipe { Kind = OpenerKind.Bumper, Look = "bold", Title = "Rooted", Subtitle = "Colossians" }))!.AsObject();
        foreach (var name in written.Select(p => p.Key).ToList())
            if (name.ToLowerInvariant() is "church" or "speaker" or "reference" or "details" or "eventdate" or "eventtime" or "place" or "transition") written.Remove(name);
        Assert.Contains(written, p => p.Key.Equals("title", StringComparison.OrdinalIgnoreCase));
        var recipe = MxuJson.Deserialize<OpenerRecipe>(System.Text.Encoding.UTF8.GetBytes(written.ToJsonString()))!.Normalized();
        Assert.Equal((OpenerKind.Bumper, "bold", "Rooted", (OpenerTransition?)null, OpenerTransition.Fade), (recipe.Kind, recipe.Look, recipe.Title, recipe.Transition, recipe.ResolvedTransition));
        var plan = OpenerPlan.For(recipe);
        Assert.Equal((240, 1.0, 1.0), (plan.FrameCount, plan.FrameAt(0).Black, plan.FrameAt(8).Black));
        Assert.Equal([("Rooted", 1.0), ("Colossians", 1.0)], plan.FrameAt(4).Cards.Single().Lines.Select(l => (l.Text, l.Opacity)));
    }

    [Fact]
    public void TheNewFieldsAreKeptInWindowsExtras()
    {
        var extras = new WindowsExtras(root);
        var recipe = (OpenerRecipe.For(OpenerKind.Event) with { Transition = OpenerTransition.Push, Picture = @"C:\Photos\hall.jpg" }).Normalized();
        extras.Save(OpenerRecipe.ExtraKind, "media-9", recipe, basis: "hash");
        var back = extras.Get<OpenerRecipe>(OpenerRecipe.ExtraKind, "media-9", basis: "hash");
        Assert.Equal(MxuJson.SerializeToUtf8(recipe), MxuJson.SerializeToUtf8(back!));
        Assert.Equal((new DateOnly(2026, 12, 24), "6:30 pm", "Main hall", OpenerTransition.Push), (back!.EventDate, back.EventTime, back.Place, back.Transition));
        var file = File.ReadAllText(Directory.EnumerateFiles(root, "media-9.json", SearchOption.AllDirectories).Single());
        Assert.Contains("\"Event\"", file);
        Assert.Contains("\"Push\"", file);
    }

    [Fact]
    public void NewKindsAreKeptInRange()
    {
        Assert.Equal(6, (OpenerRecipe.For(OpenerKind.Welcome) with { Seconds = 1 }).Normalized().Seconds);
        Assert.Equal(20, (OpenerRecipe.For(OpenerKind.SermonTitle) with { Seconds = 99 }).Normalized().Seconds);
        Assert.Equal(10, (OpenerRecipe.For(OpenerKind.Event) with { Seconds = 0 }).Normalized().Seconds);
        Assert.Equal(13, (OpenerRecipe.For(OpenerKind.Offering) with { Seconds = 12.6 }).Normalized().Seconds);
        Assert.Equal(30, (OpenerRecipe.For(OpenerKind.Offering) with { Seconds = 300 }).Normalized().Seconds);
        Assert.Null((OpenerRecipe.For(OpenerKind.Welcome) with { Transition = (OpenerTransition)42 }).Normalized().Transition);
        Assert.Equal(("", ""), ((new OpenerRecipe { Kind = OpenerKind.Welcome, Church = null!, Place = null! }).Normalized() is var r ? (r.Church, r.Place) : default));
    }

    [Fact]
    public void EveryLookHasItsOwnMotionAndTheTwoNewOnesAreThere()
    {
        Assert.Equal(["clean", "bold", "serif", "broadcast", "minimal", "cinematic", "vibrant"], OpenerLooks.All.Select(l => l.Id));
        Assert.Equal(OpenerLooks.All.Count, OpenerLooks.All.Select(l => l.Style).Distinct().Count());
        Assert.All(OpenerLooks.All, l => Assert.NotEqual(TextAnimator.None, l.Style.Title));
        Assert.True(OpenerLooks.Find("cinematic")!.Style is { Letterbox: true, Grain: true, Sweep: true } && OpenerLooks.Find("cinematic")!.Style.Push > 0);
        Assert.Equal(AccentShape.Blobs, OpenerLooks.Find("vibrant")!.Style.Shape);
        Assert.All(OpenerLooks.All, l => Assert.NotNull(MxU.Slides.Core.Motion.MotionPalette.Find(l.Palette)));
        Assert.All(OpenerLooks.All, l => Assert.NotNull(MxU.Slides.Core.Motion.MotionStyles.Find(l.Background)));
    }
}
