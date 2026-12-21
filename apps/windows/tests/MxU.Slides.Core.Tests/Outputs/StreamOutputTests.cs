using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Outputs;
using MxU.Slides.Core.Scene;

namespace MxU.Slides.Core.Tests.Outputs;

// Phase 23, the stream output: what a live slide is, the rules and their defaults, the plan for the
// stream and the church screens, and the pictures each screen gets (StreamOutput.cs,
// OutputConfiguration.Stream.cs).
public class StreamOutputTests
{
    private static readonly SceneSize Canvas = SceneSize.Hd;

    private static SlideObject Box(string name, string text, TextLink? link = null) =>
        new() { Id = $"o-{name}-{text.Length}", ObjectKind = SlideObjectKind.Text, Name = name, Text = text, TextLink = link };

    private static Slide SlideWith(string name, params SlideObject[] objects) => new() { Id = $"s-{name}", Name = name, Objects = [.. objects] };

    private static Presentation Deck(PresentationKind kind = PresentationKind.Deck) => new() { Id = "p", Name = "P", PresentationKind = kind };

    // MARK: What a live slide is

    [Fact]
    public void EachKindOfSlideIsRecognised()
    {
        Assert.Equal(StreamKind.Song, StreamRules.Classify(SlideWith("Verse 1", Box("Lyrics", "Amazing grace")), Deck(PresentationKind.Song)));
        Assert.Equal(StreamKind.Scripture, StreamRules.Classify(SlideWith("John 3:16", Box("Verse", "For God so loved"), Box("Reference", "John 3:16")), Deck()));
        Assert.Equal(StreamKind.Countdown, StreamRules.Classify(SlideWith("Starting soon", Box("Time", "", new TextLink { Source = TextSourceKind.Timer, TimerId = "t" })), Deck()));
        Assert.Equal(StreamKind.Words, StreamRules.Classify(SlideWith("Name + Title", Box("Name", "Pastor Ade"), Box("Title", "Lead pastor")), Deck()));
        Assert.Equal(StreamKind.Words, StreamRules.Classify(SlideWith("Point 2 · Quote", Box("Statement", "Grace is enough")), Deck()));
        Assert.Equal(StreamKind.Quiet, StreamRules.Classify(SlideWith("Prayer", Box("Text", "Let us pray")), Deck()));
        Assert.Equal(StreamKind.Quiet, StreamRules.Classify(SlideWith("Blank"), Deck()));
        Assert.Equal(StreamKind.Announcement, StreamRules.Classify(SlideWith("Harvest", Box("Text", "Harvest supper on Saturday")), Deck()));
        // A song's slide named "Verse" is still a song (its box is "Lyrics", not "Verse").
        Assert.Equal(StreamKind.Song, StreamRules.Classify(SlideWith("Verse", Box("Lyrics", "Words")), Deck(PresentationKind.Song)));
    }

    // MARK: The rules

    [Fact]
    public void TheDefaultsAreWhatAOneCameraChurchWants()
    {
        var setup = new StreamSetup();
        Assert.Equal(StreamShape.LowerThird, setup.Shape(StreamKind.Song));
        Assert.Equal(StreamShape.SideThird, setup.Shape(StreamKind.Scripture));
        Assert.Equal(StreamShape.LowerThird, setup.Shape(StreamKind.Words));
        Assert.Equal(StreamShape.FullScreen, setup.Shape(StreamKind.Announcement));
        Assert.Equal(StreamShape.FullScreen, setup.Shape(StreamKind.Video));
        Assert.Equal(StreamShape.FullScreen, setup.Shape(StreamKind.Photo));
        Assert.Equal(StreamShape.Corner, setup.Shape(StreamKind.Countdown));
        Assert.Equal(StreamShape.CameraOnly, setup.Shape(StreamKind.Quiet));
        Assert.All(StreamRules.Contents, c => Assert.Equal(ChurchShape.AsDesigned, setup.Church(c)));
    }

    [Fact]
    public void AVideoIsFullScreenOrNothingAndGoingBackToTheDefaultLeavesNoEntry()
    {
        var setup = new StreamSetup();
        setup.SetShape(StreamKind.Video, StreamShape.LowerThird);   // a keyed video would be full of holes
        Assert.Equal(StreamShape.FullScreen, setup.Shape(StreamKind.Video));
        Assert.Empty(setup.Rules);
        setup.SetShape(StreamKind.Video, StreamShape.CameraOnly);
        Assert.Equal(StreamShape.CameraOnly, setup.Shape(StreamKind.Video));
        setup.SetShape(StreamKind.Video, StreamShape.FullScreen);
        Assert.Empty(setup.Rules);
    }

    [Fact]
    public void ACardChangesTheSongsRuleUntilAnotherIsTapped()
    {
        var setup = new StreamSetup();
        Assert.Equal("lyrics-bottom", StreamCard.Current(setup).Stream.Id);
        Assert.Equal("church-full", StreamCard.Current(setup).Church.Id);
        StreamCard.ForStream.Single(c => c.Id == "lyrics-side").Apply(setup);
        StreamCard.ForChurch.Single(c => c.Id == "church-plain").Apply(setup);
        Assert.Equal(StreamShape.SideThird, setup.Shape(StreamKind.Song));
        Assert.Equal(ChurchShape.Plain, setup.Church(StreamKind.Song));
        Assert.Equal(StreamShape.SideThird, setup.Shape(StreamKind.Scripture)); // other kinds unchanged
        Assert.Equal(("lyrics-side", "church-plain"), (StreamCard.Current(setup).Stream.Id, StreamCard.Current(setup).Church.Id));
        Assert.All(StreamCard.ForStream.Concat(StreamCard.ForChurch), c => Assert.False(string.IsNullOrWhiteSpace(c.Atem)));
    }

    [Fact]
    public void TheChurchStreamBothChipGoesRoundAndSavesAsAWord()
    {
        Assert.Equal(StreamAudience.Church, StreamAudience.Both.Next());
        Assert.Equal(StreamAudience.Stream, StreamAudience.Church.Next());
        Assert.Equal(StreamAudience.Both, StreamAudience.Stream.Next());
        Assert.Null(StreamAudience.Both.Raw());
        foreach (var a in Enum.GetValues<StreamAudience>()) Assert.Equal(a, StreamRules.ParseAudience(a.Raw()));
    }

    [Fact]
    public void TheStyleGivesEachKindItsLowerOrSideThirdDesign()
    {
        var covenant = StarterPack.Covenant.MakeTheme();
        string? Id(StreamKind content, StreamShape shape, Slide? live = null) => StreamRules.Design(covenant, content, shape, live)?.Id;
        Assert.EndsWith(".lyricsLower", Id(StreamKind.Song, StreamShape.LowerThird));
        Assert.EndsWith(".lyricsSide", Id(StreamKind.Song, StreamShape.SideThird));
        Assert.EndsWith(".verseSide", Id(StreamKind.Scripture, StreamShape.SideThird));
        Assert.EndsWith(".pointLower", Id(StreamKind.Words, StreamShape.LowerThird));
        Assert.EndsWith(".name", Id(StreamKind.Words, StreamShape.LowerThird, SlideWith("Name", Box("Name", "Pastor Ade"))));
        Assert.Null(Id(StreamKind.Song, StreamShape.FullScreen));
        Assert.True(StreamRules.CanStyle(covenant));
    }

    // MARK: The plan

    private static StreamPlan Plan(StreamNow now, StreamSetup? setup = null) =>
        StreamPlanner.Plan(now, setup ?? new StreamSetup(), StarterPack.Covenant.MakeTheme());

    [Fact]
    public void ASongIsALowerThirdOnTheStreamAndAsDesignedInChurch()
    {
        var plan = Plan(new StreamNow { Slide = StreamKind.Song });
        Assert.Equal(StreamShape.LowerThird, plan.Shape);
        Assert.EndsWith(".lyricsLower", plan.Stream.Look?.SlideId);
        Assert.False(plan.Stream.FullScreen);
        Assert.True(plan.ShowsSomething);
        Assert.False(plan.Church.HideSlide || plan.Church.Plain);
        Assert.Equal([StreamPlanner.LogoPrefix], plan.Church.HiddenPrefixes); // the logo is the stream's alone
    }

    [Fact]
    public void AVideoFiredByItselfBeatsTheSlideAndIsFullScreen()
    {
        var plan = Plan(new StreamNow { Slide = StreamKind.Song, Media = StreamKind.Video, MediaLayer = LayerKind.Videos });
        Assert.Equal(StreamKind.Video, plan.Content);
        Assert.True(plan.Stream.FullScreen);
        Assert.Null(plan.Stream.Look);
    }

    [Fact]
    public void PrayerAndNothingLiveLeaveTheCameraCleanAndTheKeyOff()
    {
        var prayer = Plan(new StreamNow { Slide = StreamKind.Quiet });
        Assert.Equal(StreamShape.CameraOnly, prayer.Shape);
        Assert.True(prayer.Stream.HideSlide);
        Assert.False(prayer.ShowsSomething);
        Assert.False(Plan(new StreamNow()).ShowsSomething);
        // …unless the logo or an overlay is up on the stream.
        Assert.True(Plan(new StreamNow { LogoUp = true }).ShowsSomething);
        Assert.True(Plan(new StreamNow { Overlays = [("name", StreamAudience.Stream)] }).ShowsSomething);
        Assert.False(Plan(new StreamNow { Overlays = [("name", StreamAudience.Church)] }).ShowsSomething);
    }

    [Fact]
    public void StreamGraphicsOffMakesTheStreamCleanWhateverIsLive()
    {
        var plan = Plan(new StreamNow { Slide = StreamKind.Song, LogoUp = true }, new StreamSetup { GraphicsOn = false });
        Assert.True(plan.Stream.Clean);
        Assert.False(plan.ShowsSomething);
        Assert.False(plan.Church.HideSlide); // the hall is untouched
    }

    [Fact]
    public void ChurchOnlyAndStreamOnlyItemsNeverReachTheOtherScreens()
    {
        var plan = Plan(new StreamNow
        {
            Slide = StreamKind.Words, SlideAudience = StreamAudience.Stream,
            Overlays = [("strap", StreamAudience.Stream), ("notice", StreamAudience.Church), ("both", StreamAudience.Both)],
        });
        Assert.True(plan.Church.HideSlide);                          // a stream-only name strap: not in the hall
        Assert.False(plan.Stream.HideSlide);
        Assert.Contains("overlay-strap-", plan.Church.HiddenPrefixes);
        Assert.DoesNotContain("overlay-both-", plan.Church.HiddenPrefixes);
        Assert.Equal(["overlay-notice-"], plan.Stream.HiddenPrefixes); // a church-only notice: not on the stream

        var churchSlide = Plan(new StreamNow { Slide = StreamKind.Song, SlideAudience = StreamAudience.Church });
        Assert.True(churchSlide.Stream.HideSlide);
        Assert.Null(churchSlide.Content);
        Assert.False(churchSlide.Church.HideSlide);

        var streamVideo = Plan(new StreamNow { Media = StreamKind.Video, MediaLayer = LayerKind.Videos, MediaAudience = StreamAudience.Stream });
        Assert.Equal([LayerKind.Videos], streamVideo.Church.HiddenLayers);
        Assert.Empty(streamVideo.Stream.HiddenLayers);
    }

    [Fact]
    public void TheChurchRulesHideOrPlainTheSlide()
    {
        var setup = new StreamSetup();
        setup.SetChurch(StreamKind.Song, ChurchShape.Plain);
        Assert.True(Plan(new StreamNow { Slide = StreamKind.Song }, setup).Church.Plain);
        setup.SetChurch(StreamKind.Song, ChurchShape.Hidden);
        Assert.True(Plan(new StreamNow { Slide = StreamKind.Song }, setup).Church.HideSlide);
        Assert.False(Plan(new StreamNow { Slide = StreamKind.Scripture }, setup).Church.HideSlide);
    }

    // MARK: The pictures each screen gets

    private static RenderItem Shape(string id, SceneRect frame) => new()
    {
        Id = id, Frame = frame,
        Content = new ItemContent.Shape(new ShapeStyle(SceneShapeKind.Rect, new SceneFill.Solid(new SceneColor(0.1, 0.2, 0.6)))),
    };

    private static RenderItem Text(string id, SceneRect frame) => new() { Id = id, Frame = frame, Content = new ItemContent.Text(new StyledText { String = "Words" }) };

    private static AnimatedScene Program()
    {
        var full = new SceneRect(Canvas);
        var scene = new RenderScene(Canvas);
        scene.AddItem(new RenderItem { Id = "bg", Frame = full, Content = new ItemContent.Media("m", SceneMediaScaleMode.Fill) }, LayerKind.LoopingVideos);
        scene.AddItem(Shape("s1-backdrop", full), LayerKind.Slide);
        scene.AddItem(Text("s1-lyrics", new SceneRect(100, 300, 1720, 400)), LayerKind.Slide);
        scene.AddItem(Shape("overlay-strap-bar", new SceneRect(80, 860, 800, 120)), LayerKind.Overlays);
        scene.AddItem(Shape("overlay-corner-logo-1-logo", new SceneRect(1700, 40, 160, 160)), LayerKind.Overlays);
        return AnimatedScene.From(scene);
    }

    private static (OutputConfiguration Outputs, PlaceholderScreen Hall, PlaceholderScreen Stream) Screens()
    {
        var outputs = new OutputConfiguration();
        var hall = outputs.AddScreen("Hall TV", 1920, 1080)!;
        var stream = outputs.AddScreen("Stream", 1920, 1080)!;
        outputs.SetKeyFeed(stream.Id, KeyFeedMode.Blue);
        return (outputs, hall, stream);
    }

    private static IEnumerable<string> Shown(AnimatedScene scene) => scene.Layers.Where(l => !l.IsHidden).SelectMany(l => l.Items).Select(i => i.Id);

    private static AnimatedScene On(OutputConfiguration outputs, PlaceholderScreen screen, AnimatedScene program) =>
        outputs.KeyedProgram(outputs.Feed(SwiftUuid.Format(screen.Id)), program);

    [Fact]
    public void WithNoPlanEveryScreenIsAsBefore()
    {
        var (outputs, hall, _) = Screens();
        var program = Program();
        Assert.Same(program, On(outputs, hall, program));
        outputs.SetStreamPlan(Guid.NewGuid(), Plan(new StreamNow())); // not a screen: no plan
        Assert.Null(outputs.CurrentStreamPlan);
    }

    [Fact]
    public void TheStreamIsOverPureBlueAndTheHallKeepsItsBackground()
    {
        var (outputs, hall, stream) = Screens();
        outputs.SetStreamPlan(stream.Id, Plan(new StreamNow { Slide = StreamKind.Song, LogoUp = true }));
        var onStream = On(outputs, stream, Program());
        Assert.Equal(new SceneColor(0, 0, 1), onStream.Background);
        Assert.Equal(["s1-lyrics", "overlay-strap-bar", "overlay-corner-logo-1-logo"], Shown(onStream).Where(id => !id.StartsWith(StreamTreatments.PanelPrefix, StringComparison.Ordinal)));
        var inHall = On(outputs, hall, Program());
        Assert.Equal(["bg", "s1-backdrop", "s1-lyrics", "overlay-strap-bar"], Shown(inHall)); // the logo is the stream's
        Assert.Equal(KeyFeeds.Blue, KeyFeeds.Fill(KeyFeedMode.Blue));
        Assert.Equal(KeyFeedMode.Blue, KeyFeeds.Parse("blue"));
    }

    [Fact]
    public void FullScreenPassesTheBackgroundThroughOpaque()
    {
        var (outputs, _, stream) = Screens();
        outputs.SetStreamPlan(stream.Id, Plan(new StreamNow { Slide = StreamKind.Announcement }));
        var onStream = On(outputs, stream, Program());
        Assert.Contains("bg", Shown(onStream));
        Assert.Contains("s1-backdrop", Shown(onStream));
        Assert.NotEqual(KeyFeeds.Blue, onStream.Background);
    }

    [Fact]
    public void ACountdownSitsSmallInTheCornerOverTheKeyColour()
    {
        var (outputs, _, stream) = Screens();
        outputs.SetStreamPlan(stream.Id, Plan(new StreamNow { Slide = StreamKind.Countdown }));
        var onStream = On(outputs, stream, Program());
        Assert.Equal(KeyFeeds.Blue, onStream.Background);
        var placed = onStream[LayerKind.Slide].Placed;
        Assert.NotNull(placed);
        var frame = Assert.Single(placed.Frames).Rect;
        Assert.True(frame.X > 1200 && frame.Y > 600 && frame.Width < 700);
        Assert.Null(onStream[LayerKind.Overlays].Placed); // overlays stay where they are
    }

    [Fact]
    public void CleanAndCameraOnlyLeaveJustTheKeyColourAndTheHallUntouched()
    {
        var (outputs, hall, stream) = Screens();
        outputs.SetStreamPlan(stream.Id, Plan(new StreamNow { Slide = StreamKind.Song, LogoUp = true }, new StreamSetup { GraphicsOn = false }));
        Assert.Empty(Shown(On(outputs, stream, Program())));
        Assert.Contains("s1-lyrics", Shown(On(outputs, hall, Program())));

        outputs.SetStreamPlan(stream.Id, Plan(new StreamNow { Slide = StreamKind.Quiet }));
        Assert.DoesNotContain("s1-lyrics", Shown(On(outputs, stream, Program())));
    }

    [Fact]
    public void PlainInChurchIsTheWordsOverBlack()
    {
        var (outputs, hall, stream) = Screens();
        var setup = new StreamSetup();
        setup.SetChurch(StreamKind.Song, ChurchShape.Plain);
        outputs.SetStreamPlan(stream.Id, Plan(new StreamNow { Slide = StreamKind.Song }, setup));
        var inHall = On(outputs, hall, Program());
        Assert.Equal(SceneColor.Black, inHall.Background);
        Assert.Equal(["s1-lyrics", "overlay-strap-bar"], Shown(inHall));
    }

    [Fact]
    public void TheStreamsLookIsBuiltAndRoutedOnlyForTheStreamScreen()
    {
        var (outputs, hall, stream) = Screens();
        var plan = Plan(new StreamNow { Slide = StreamKind.Song });
        outputs.SetStreamPlan(stream.Id, plan);
        Assert.Equal(plan.Stream.Look!.Key, outputs.StreamLookKey(stream.Id));
        Assert.Null(outputs.StreamLookKey(hall.Id));
        Assert.True(outputs.ActiveLooks.ContainsKey(plan.Stream.Look.Key));
    }

    [Fact]
    public void OverAChromaKeyTheWordsStandOnSolidPanelsAndSoftBandsGo()
    {
        var canvas = Canvas;
        var scene = new RenderScene(canvas);
        var band = new RenderItem
        {
            Id = "look-band", Frame = new SceneRect(0, 540, 1920, 540),
            Content = new ItemContent.Shape(new ShapeStyle(SceneShapeKind.Rect, new SceneFill.LinearGradient(90,
                [new SceneGradientStop(new SceneColor(0, 0, 0, 0), 0), new SceneGradientStop(new SceneColor(0, 0, 0, 0.9), 1)]))),
        };
        scene.AddItem(band, LayerKind.Slide);
        scene.AddItem(Shape("look-rule", new SceneRect(900, 805.5, 120, 2)), LayerKind.Slide);
        scene.AddItem(Text("look-lyrics", new SceneRect(560.3, 850, 800, 140)), LayerKind.Slide);
        scene.AddItem(new RenderItem { Id = "look-empty", Frame = new SceneRect(0, 0, 1920, 100), Content = new ItemContent.Text(new StyledText { String = " " }) }, LayerKind.Slide);
        scene.AddItem(Text("overlay-strap-name", new SceneRect(150, 100, 600, 80)), LayerKind.Overlays);
        scene.AddItem(Shape("overlay-corner-logo-1-logo", new SceneRect(1700, 40, 160, 160)), LayerKind.Overlays);
        var solid = StreamTreatments.Solidify(AnimatedScene.From(scene));

        var slide = solid[LayerKind.Slide].Items.Select(i => i.Render).ToList();
        Assert.DoesNotContain(slide, i => i.Id == "look-band");          // the soft band is gone
        var panel = Assert.Single(slide, i => i.Id.StartsWith(StreamTreatments.PanelPrefix, StringComparison.Ordinal));
        Assert.Equal(panel, slide[0]);                                    // under the words
        Assert.Equal(StreamTreatments.PanelColor, Assert.IsType<SceneFill.Solid>(Assert.IsType<ItemContent.Shape>(panel.Content).Style.Fill).Color);
        Assert.Equal(1, StreamTreatments.PanelColor.Alpha);
        foreach (var edge in new[] { panel.Frame.X, panel.Frame.Y, panel.Frame.Width, panel.Frame.Height })
            Assert.Equal(Math.Round(edge), edge);                         // on whole pixels: its own edge doesn't blend
        foreach (var inside in slide.Where(i => i.Id is "look-rule" or "look-lyrics"))
            Assert.True(inside.Frame.X - panel.Frame.X >= 20 && panel.Frame.X + panel.Frame.Width - (inside.Frame.X + inside.Frame.Width) >= 20
                && inside.Frame.Y - panel.Frame.Y >= 20 && panel.Frame.Y + panel.Frame.Height - (inside.Frame.Y + inside.Frame.Height) >= 20,
                $"{inside.Id} sits well inside the panel");
        Assert.True(panel.Frame.Y > 700);                                 // the empty box at the top got no panel

        var overlays = solid[LayerKind.Overlays].Items.Select(i => i.Render).ToList();
        Assert.Equal(StreamTreatments.PanelPrefix, overlays[0].Id[..StreamTreatments.PanelPrefix.Length]); // the strap has its own
        Assert.Single(overlays, i => i.Id.StartsWith(StreamTreatments.PanelPrefix, StringComparison.Ordinal)); // the logo has none
        Assert.Contains(AnimatedScene.From(scene)[LayerKind.Slide].Items, i => i.Id == "look-band"); // the original is untouched
    }

    [Fact]
    public void OnlyAChromaKeyGetsPanelsAndAFullScreenSlidePassesThroughUntouched()
    {
        var (outputs, _, stream) = Screens();
        var song = Plan(new StreamNow { Slide = StreamKind.Song });
        outputs.SetStreamPlan(stream.Id, song);
        Assert.Contains(On(outputs, stream, Program())[LayerKind.Slide].Items, i => i.Id.StartsWith(StreamTreatments.PanelPrefix, StringComparison.Ordinal));
        outputs.SetKeyFeed(stream.Id, KeyFeedMode.Black);
        Assert.DoesNotContain(On(outputs, stream, Program()).AllItems, i => i.Id.StartsWith(StreamTreatments.PanelPrefix, StringComparison.Ordinal));
        outputs.SetKeyFeed(stream.Id, KeyFeedMode.Blue);
        outputs.SetStreamPlan(stream.Id, Plan(new StreamNow { Slide = StreamKind.Announcement }));
        Assert.DoesNotContain(On(outputs, stream, Program()).AllItems, i => i.Id.StartsWith(StreamTreatments.PanelPrefix, StringComparison.Ordinal));
    }

    [Fact]
    public void AQuoteCardMadeAsALowerThirdGoesOnTheStreamAsMade()
    {
        var lower = new Slide
        {
            Id = "q", Name = "Quote: Grace is enough",
            Objects =
            [
                new SlideObject { Id = "p", ObjectKind = SlideObjectKind.Shape, Name = Core.Sermon.QuoteCards.PlateName, Y = 680, Height = 400 },
                new SlideObject { Id = "s", ObjectKind = SlideObjectKind.Text, Name = Core.Sermon.QuoteCards.StatementName, Text = "Grace is enough" },
            ],
        };
        Assert.True(StreamRules.IsQuoteLowerThird(lower));
        Assert.Equal(StreamKind.Words, StreamRules.Classify(lower, Deck()));
        var plan = Plan(new StreamNow { Slide = StreamKind.Words, LiveSlide = lower });
        Assert.Equal(StreamShape.LowerThird, plan.Shape);
        Assert.Null(plan.Stream.Look);                                    // as made, not through the Point design
        Assert.False(StreamRules.IsQuoteLowerThird(SlideWith("Point 2", Box("Statement", "Grace"))));
        Assert.NotNull(Plan(new StreamNow { Slide = StreamKind.Words, LiveSlide = SlideWith("Point 2", Box("Statement", "Grace")) }).Stream.Look);
    }

    // MARK: The ATEM follows

    [Fact]
    public void TheKeyIsSentOnlyWhenWhatTheStreamShowsChanges()
    {
        var follow = new StreamKeyFollow();
        Assert.True(follow.Next(true));         // a song: on air
        Assert.Null(follow.Next(true));         // the next verse: nothing to send
        Assert.False(follow.Next(false));       // prayer: off air
        Assert.Null(follow.Next(false));
        Assert.Null(follow.Next(true, onAir: true)); // already on air (pressed on the desk): nothing to send
        Assert.Null(follow.Next(true, onAir: false)); // someone at the desk took it off: the app doesn't fight them
        follow.Reset();
        Assert.True(follow.Next(true, onAir: false)); // after reconnecting it says what it wants once
    }
}
