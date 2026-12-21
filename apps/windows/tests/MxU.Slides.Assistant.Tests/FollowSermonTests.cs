using System.Diagnostics;
using System.Speech.Synthesis;
using System.Text.Json;
using MxU.Slides.Assistant.Following;
using MxU.Slides.Assistant.Spotting;
using MxU.Slides.Assistant.Testing;
using MxU.Slides.Core.Scripture;

namespace MxU.Slides.Assistant.Tests;

/// <summary>
/// Phase 22, Follow the sermon: the point matcher, the marker phrases, the As-said wording, Distil
/// (with the stand-in server only) and the auto-show guards. Every sermon word here is made up.
/// </summary>
public sealed class FollowSermonTests : IDisposable
{
    private static readonly Bible Kjv = BibleCatalog.BuiltIn.Load("kjv");

    // A made-up five-point sermon, as the preacher's notes hold it.
    private static readonly SermonPoint[] Notes =
    [
        new(1, "Grace qualifies you; obedience positions you.", "s1"),
        new(2, "Your altar determines your capacity.", "s2"),
        new(3, "Delay is not denial when God is the author.", "s3"),
        new(4, "What you honour, you attract.", "s4"),
        new(5, "Encounter always comes before assignment.", "s5"),
    ];

    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    private readonly string folder = Path.Combine(Path.GetTempPath(), $"MxU follow tests {Guid.NewGuid():N}");
    private readonly FakeAnthropicServer server = new();

    public void Dispose()
    {
        server.Dispose();
        try { Directory.Delete(folder, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // MARK: The matcher

    [Fact]
    public void PointsSaidAsWrittenAreHeardInOrderAndSure()
    {
        var matcher = new PointMatcher(Notes);
        var heard = new List<PointHeard>();
        var t = 0.0;
        foreach (var point in Notes)
        {
            Assert.Null(matcher.Hear("Now let me move on, church.", S(t += 20)));
            if (matcher.Hear(point.Text, S(t += 4)) is { } h) heard.Add(h);
        }
        Assert.Equal([1, 2, 3, 4, 5], heard.Select(h => h.Point.Number));
        Assert.All(heard, h => Assert.True(h.Confidence >= PointMatcher.StrongAt, $"{h.Point.Number}: {h.Confidence} {h.Why}"));
        Assert.All(heard.Where(h => h.Point.Number != 4), h => Assert.True(h.Strong));
    }

    [Fact]
    public void ARewordedPointIsStillHeard()
    {
        var matcher = new PointMatcher(Notes);
        var h = matcher.Hear("It is obedience that positions you, and it is grace that qualified you in the first place", S(10));
        Assert.Equal(1, h?.Point.Number);
        var h2 = matcher.Hear("The capacity you carry is determined by the altar you keep", S(40));
        Assert.Equal(2, h2?.Point.Number);
    }

    [Fact]
    public void SkippedAndReorderedPointsAreHeardWhenTheyCome()
    {
        var matcher = new PointMatcher(Notes);
        Assert.Equal(3, matcher.Hear("Hear me, delay is not denial when God is the author of your story.", S(5))?.Point.Number);
        Assert.Equal(1, matcher.Hear("Grace qualifies you but obedience positions you.", S(60))?.Point.Number);
        Assert.Equal(5, matcher.Hear("Encounter always comes before assignment.", S(120))?.Point.Number);
        // A point already offered is not offered again.
        Assert.Null(matcher.Hear("Delay is not denial when God is the author.", S(180)));
        Assert.True(matcher.IsDone("s3"));
    }

    [Fact]
    public void ANumberSaidOutrightOffersThatPointAndABareSecondlyHelpsItsWords()
    {
        var matcher = new PointMatcher(Notes);
        var four = matcher.Hear("Point number four.", S(3));
        Assert.Equal(4, four?.Point.Number);
        Assert.False(four!.Strong); // a number alone is never sure enough to show by itself
        Assert.Equal(3, matcher.Hear("My third point this morning.", S(30))?.Point.Number);
        // "Secondly" with only some of point two's words.
        Assert.Equal(2, matcher.Hear("Secondly, the altar you keep determines a lot", S(60))?.Point.Number);
    }

    [Fact]
    public void EverydayTalkFlagsNothing()
    {
        var matcher = new PointMatcher(Notes);
        string[] talk =
        [
            "Good morning church, it is so good to see you all this morning.",
            "Please turn off your phones and greet the person next to you.",
            "God is good all the time, and all the time God is good.",
            "We thank God for the choir today, they sang beautifully.",
            "The offering baskets will come round after the sermon.",
            "Let us stand as we read from the book together.",
            "If you are visiting for the first time, you are very welcome.",
            "There is a number of announcements, so please stay seated.",
            "My second car broke down on the way here, can you believe it.",
            "When you get home, honour your parents and call your mother.",
        ];
        var t = 0.0;
        foreach (var line in talk) Assert.Null(matcher.Hear(line, S(t += 3)));
    }

    [Fact]
    public void WordsHeardLongApartDoNotAddUp()
    {
        var matcher = new PointMatcher(Notes);
        Assert.Null(matcher.Hear("Encounter", S(0)));
        Assert.Null(matcher.Hear("we spoke about the assignment", S(45)));
        Assert.Null(matcher.Hear("it always comes", S(90)));
    }

    // MARK: Marker phrases

    [Fact]
    public void AMarkedPointBecomesADraftWithTheSentenceThatFollows()
    {
        var markers = new PointMarkers();
        var first = markers.Hear("My first point this morning is that grace qualifies you before you feel ready.", S(10));
        Assert.Equal(("grace qualifies you before you feel ready.", 1), (first?.Heard, first?.Number));
        var second = markers.Hear("Secondly, delay is not denial for the believer.", S(70));
        Assert.Equal(("delay is not denial for the believer.", 2), (second?.Heard, second?.Number));
        var said = markers.Hear("Say it with me: encounter comes before assignment.", S(100));
        Assert.Equal("encounter comes before assignment.", said?.Heard);
        var lesson = markers.Hear("The lesson is this, pressure reveals what preparation produced.", S(130));
        Assert.Equal("pressure reveals what preparation produced.", lesson?.Heard);
    }

    [Fact]
    public void AMarkerOnItsOwnWaitsForTheNextSentence()
    {
        var markers = new PointMarkers();
        Assert.Null(markers.Hear("Write this down.", S(5)));
        var next = markers.Hear("Your altar determines your capacity.", S(8));
        Assert.Equal(("Your altar determines your capacity.", "Write this down"), (next?.Heard, next?.Marker));
        // Too late: the marker has gone stale.
        Assert.Null(markers.Hear("Note this.", S(20)));
        Assert.Null(markers.Hear("The traffic outside was terrible this morning.", S(40)));
    }

    [Fact]
    public void APhraseSaidThreeTimesIsOffered()
    {
        var markers = new PointMarkers();
        Assert.Null(markers.Hear("Your season is shifting.", S(1)));
        Assert.Null(markers.Hear("Your season is shifting.", S(3)));
        var third = markers.Hear("Your season is shifting.", S(5));
        Assert.Equal(("Your season is shifting.", "said 3 times"), (third?.Heard, third?.Marker));
    }

    [Fact]
    public void EverydayTalkIsNotMarkedAndAPointIsOfferedOnce()
    {
        var markers = new PointMarkers();
        string[] talk =
        [
            "Can you hear me at the back?", "Good, thank you, let us continue with the reading.",
            "The first thing I noticed was the traffic.", "We have a number of announcements today.",
            "God is good all the time.",
        ];
        var t = 0.0;
        foreach (var line in talk) Assert.Null(markers.Hear(line, S(t += 2)));
        Assert.NotNull(markers.Hear("Note this: obedience is the doorway to promotion.", S(30)));
        Assert.Null(markers.Hear("Hear me: obedience is the doorway to promotion.", S(50)));
    }

    // MARK: As said

    public static TheoryData<string, string, string?> AsSaidCases => new()
    {
        { "You know, church, grace qualifies you, but obedience positions you. Amen?", "Grace qualifies you, but obedience positions you.", "obedience" },
        { "I want you to know that your altar determines your capacity.", "Your altar determines your capacity.", "capacity" },
        { "Listen, the the place of prayer is the place of power.", "The place of prayer is the place of power.", "power" },
        { "Say amen somebody! Purpose is discovered in the presence of God.", "Purpose is discovered in the presence of God.", "presence" },
        { "Hallelujah, hallelujah. Your words today build your house tomorrow.", "Your words today build your house tomorrow.", "words" },
        { "Your capacity, your capacity, determines your harvest.", "Your capacity determines your harvest.", "harvest" },
        { "Um, uh, faith is not a feeling, it is a decision you make daily.", "Faith is not a feeling, it is a decision you make daily.", "Faith" },
        { "The enemy will always attack the place where your next level is hidden, and that is why you must guard your heart with all diligence every single day of your life.",
            "The enemy will always attack the place where your next level is hidden.", "hidden" },
        { "Church, the altar you neglect becomes the limit you live with.", "The altar you neglect becomes the limit you live with.", "altar" },
        { "So, so, so: encounter changes everything.", "Encounter changes everything.", "Encounter" },
        { "I'm telling you, destiny is not delayed by people; it is delayed by disobedience!", "Destiny is not delayed by people; it is delayed by disobedience.", "Destiny" },
        { "GRACE IS THE GROUND YOU STAND ON.", "Grace is the ground you stand on.", "Grace" },
        { "Your praise is your weapon, right?", "Your praise is your weapon.", "weapon" },
        { "Let me tell you something: the oil flows where honour is given.", "The oil flows where honour is given.", "honour" },
        { "Pressure, you know what, reveals what preparation produced.", "Pressure reveals what preparation produced.", "preparation" },
        { "When you understand the purpose of a thing you will stop abusing it and start honouring it in every area of your life",
            "When you understand the purpose of a thing you will stop abusing it.", "purpose" },
        { "He is faithful, he is faithful.", "He is faithful.", "faithful" },
        { "Beloved, small beginnings are seeds, not sentences.", "Small beginnings are seeds, not sentences.", "seeds" },
        { "So here it is. Mercy writes a second chapter where shame wrote the end.", "Mercy writes a second chapter where shame wrote the end.", "Mercy" },
        { "And that is why worship is not a song you sing; it is a life you live, amen.", "Worship is not a song you sing; it is a life you live.", "life" },
        { "Hear me well, the glory of tomorrow is hidden in the obedience of today, hallelujah!", "The glory of tomorrow is hidden in the obedience of today.", "obedience" },
        { "Amen, amen.", "", null },
    };

    [Theory]
    [MemberData(nameof(AsSaidCases))]
    public void AsSaidTrimsThePreachersOwnWords(string heard, string line, string? emphasis)
    {
        var trimmed = AsSaid.Trim(heard, Kjv);
        Assert.Equal(line, trimmed.Text);
        Assert.Equal(emphasis, trimmed.Emphasis);
        Assert.DoesNotContain("!", trimmed.Text, StringComparison.Ordinal);
        Assert.True(trimmed.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= AsSaid.MostWords);
    }

    [Fact]
    public void AsSaidKeepsAReferenceBeneathAndYorubaLettersExactly()
    {
        var withVerse = AsSaid.Trim("As Romans 8:28 says, nothing in your story is wasted in his hands.", Kjv);
        Assert.Equal(("Nothing in your story is wasted in his hands.", "Romans 8:28"), (withVerse.Text, withVerse.Reference));
        var spoken = AsSaid.Trim("Turn with me to John three sixteen, love always gives first.", Kjv);
        Assert.Equal(("Love always gives first.", "John 3:16"), (spoken.Text, spoken.Reference));
        var yoruba = AsSaid.Trim("Ọlọ́run is faithful in every season of your life, amen.", Kjv);
        Assert.Equal("Ọlọ́run is faithful in every season of your life.", yoruba.Text);
        Assert.Contains(yoruba.Emphasis!, yoruba.Text, StringComparison.Ordinal);
    }

    // MARK: Distil (the stand-in server only)

    private const string Key = "sk-ant-api03-test-0123456789abcdefghijklmnop";

    [Fact]
    public async Task DistilSendsOnlyThatPointsTextInTheHouseStyle()
    {
        var point = "you know church the grace of God will qualify you but it is your obedience that will position you";
        var request = PointDistil.Request(point, out var refused);
        Assert.Null(refused);
        Assert.Equal(point, request!.Ask);
        Assert.Contains("Do not imitate any particular person", request.Instructions, StringComparison.Ordinal);
        Assert.Contains("6 to 14 words", request.Instructions, StringComparison.Ordinal);

        server.ThenText("""{"line":"Grace qualifies you; obedience positions you!","emphasis":"obedience","kicker":"Point one"}""");
        var client = new AssistantClient(new AssistantLog(Path.Combine(folder, "log.jsonl")), server.Url);
        var reply = await client.Ask(Key, request, TestContext.Current.CancellationToken);
        var sent = Assert.Single(server.Requests);
        Assert.Contains(point, sent.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("audio", sent.Body, StringComparison.OrdinalIgnoreCase);
        var line = PointDistil.Read(reply.Json, point, null, out var why);
        Assert.Null(why);
        Assert.Equal(("Grace qualifies you; obedience positions you.", "obedience", "Point one"), (line!.Text, line.Emphasis, line.Kicker));
    }

    [Fact]
    public void DistilNeverSendsAPrayerRequestAndRefusesInventedIdeas()
    {
        Assert.Null(PointDistil.Request("Please pray for Mary Okafor, she has surgery on Tuesday", out var refused));
        Assert.Contains("pray", refused, StringComparison.Ordinal);

        var point = "your altar will determine your capacity in this season";
        using var invented = JsonDocument.Parse("""{"line":"Champions rise early and conquer mountains daily.","emphasis":"Champions"}""");
        Assert.Null(PointDistil.Read(invented.RootElement, point, null, out var why));
        Assert.Contains("didn't say", why, StringComparison.Ordinal);
        using var good = JsonDocument.Parse("""{"line":"Your altar determines your capacity.","emphasis":"nonsense"}""");
        var line = PointDistil.Read(good.RootElement, point, "Point two", out _);
        Assert.Equal(("capacity", "Point two"), (line!.Emphasis, line.Kicker)); // an emphasis not in the line is chosen again
    }

    // MARK: Auto-show guards

    [Fact]
    public void AutoShowOnlyWhenOnSureSpacedAndNothingElseIsLive()
    {
        var now = DateTimeOffset.Parse("2026-12-27T11:30:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var sure = new PointHeard(Notes[0], 0.93, true, "", S(0));
        var unsure = sure with { Strong = false, Confidence = 0.72 };
        Assert.Equal((false, (string?)null), AutoShow.Decide(false, sure, now, null, LiveNow.Slides));
        Assert.True(AutoShow.Decide(true, sure, now, null, LiveNow.Slides).Show);
        Assert.True(AutoShow.Decide(true, sure, now, now - S(21), LiveNow.Nothing).Show);
        Assert.False(AutoShow.Decide(true, unsure, now, null, LiveNow.Slides).Show);
        Assert.False(AutoShow.Decide(true, sure, now, now - S(19), LiveNow.Slides).Show);
        Assert.Contains("video", AutoShow.Decide(true, sure, now, null, LiveNow.Video).Why, StringComparison.Ordinal);
        Assert.Contains("scripture", AutoShow.Decide(true, sure, now, null, LiveNow.Scripture).Why, StringComparison.Ordinal);
        Assert.Contains("song", AutoShow.Decide(true, sure, now, null, LiveNow.Song).Why, StringComparison.Ordinal);
    }

    // MARK: The real model (skipped without it)

    [Fact]
    public void ASynthesizedFivePointSermonIsFollowedInOrderByWhisper()
    {
        var model = WhisperTests.RealModel();
        if (model is null) Assert.Skip("This PC has no Whisper model file (models\\ggml-small.en.bin).");
        Directory.CreateDirectory(folder);
        var wav = Path.Combine(folder, "five points.wav");
        var said = new Dictionary<int, TimeSpan>();
        using (var voice = new SpeechSynthesizer())
        {
            if (voice.GetInstalledVoices().Count == 0) Assert.Skip("This PC has no text-to-speech voice to make the test sermon with.");
            voice.Rate = -1;
            voice.SetOutputToWaveFile(wav, SpeechWorker.Format);
            voice.BookmarkReached += (_, e) => said[int.Parse(e.Bookmark, System.Globalization.CultureInfo.InvariantCulture)] = e.AudioPosition;
            voice.Speak(FivePointSermon());
        }
        var lines = new StringWriter();
        Assert.True(WhisperWorker.Run(model, wav, null, lines, TestContext.Current.CancellationToken, out var problem), problem);

        var matcher = new PointMatcher(Notes);
        var heard = new List<PointHeard>();
        foreach (var line in lines.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var message = JsonDocument.Parse(line).RootElement;
            if (message.GetProperty("t").GetString() != "heard") continue;
            var text = message.GetProperty("text").GetString()!;
            var at = TimeSpan.FromSeconds(message.GetProperty("at").GetDouble());
            TestContext.Current.TestOutputHelper?.WriteLine($"{at.TotalSeconds,6:0.0}  {text}");
            if (matcher.Hear(text, at) is { } h) heard.Add(h);
        }
        foreach (var h in heard)
            TestContext.Current.TestOutputHelper?.WriteLine($"point {h.Point.Number} flagged at {h.At.TotalSeconds:0.0} s (said from {said[h.Point.Number].TotalSeconds:0.0} s), {h.Confidence:0.00}, {h.Why}");
        Assert.Equal([1, 2, 3, 4, 5], heard.Select(h => h.Point.Number));
        // Sensible timing: each flag comes after its point began and within 15 s of it (Whisper's pieces are up to 8 s).
        Assert.All(heard, h => Assert.InRange((h.At - said[h.Point.Number]).TotalSeconds, -1, 15));
    }

    /// <summary>A made-up sermon with each point said once, a little reworded, between ordinary talk; a bookmark marks each point.</summary>
    internal static PromptBuilder FivePointSermon()
    {
        var prompt = new PromptBuilder();
        prompt.AppendText("Good morning church. It is good to be in the house of God today. Let us look at five things this morning. ");
        prompt.AppendBookmark("1");
        prompt.AppendText("Here is the first one. Grace qualifies you, and obedience positions you. ");
        prompt.AppendText("Many of us wait to feel ready before we move. ");
        prompt.AppendBookmark("2");
        prompt.AppendText("Number two. Your altar determines your capacity. ");
        prompt.AppendText("What you build in private will carry you in public. ");
        prompt.AppendBookmark("3");
        prompt.AppendText("Thirdly, delay is not denial when God is the author. ");
        prompt.AppendText("Some of you have been waiting a long time. ");
        prompt.AppendBookmark("4");
        prompt.AppendText("Fourth point. What you honour, you attract. ");
        prompt.AppendText("Treat what matters with respect. ");
        prompt.AppendBookmark("5");
        prompt.AppendText("And finally, encounter always comes before assignment. Let us pray.");
        return prompt;
    }
}
