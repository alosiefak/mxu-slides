using System.Text.Json;
using MxU.Slides.Assistant.Builder;
using MxU.Slides.Assistant.Testing;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Openers;

namespace MxU.Slides.Assistant.Tests;

/// <summary>
/// The Service builder's thinking (MxU.Slides.Assistant/Builder): reading an order of programme
/// in English and Yoruba, cutting a lyrics file into songs, describing motion files by their names,
/// designing the service, the four rules, the service and cue sheet it makes, and Design with AI
/// against the stand-in server. Every song, name and file here is made up or public domain.
/// </summary>
public sealed class ServiceBuilderTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"MxU builder tests {Guid.NewGuid():N}");

    public ServiceBuilderTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        try { Directory.Delete(folder, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static Presentation Song(string id, string name, string? folder = null) => new()
    {
        Id = id, Name = name, PresentationKind = PresentationKind.Song, ThemeId = "theme", Slides = [], Folder = folder,
    };

    private static readonly Presentation[] Library =
    [
        Song("s-faithful", "O Come All Ye Faithful"),
        Song("s-joy", "Joy to the World"),
        Song("h-12", "GHB 12 - Praise to the Holiest", "Hymns"),
        Song("h-245", "245. Abide With Me", "Hymns"),
    ];

    private const string Programme =
        """
        Carol Service – 27 December 2026
        9:55 Countdown
        10:00 Welcome & Opening Prayer – Sis. Bola Ade
        PRAISE & WORSHIP:
        - O Come All Ye Faithful
        - River of Mercy
        Ìjọsìn – Bro. Tunde
        Hymn 245
        First reading: Isaiah 9:2-7 – Bro. Ade
        Second reading: Luke 2:8-14 (Sis. Kemi)
        Choir ministration (5 min)
        Sermon: The Light Has Come – Pastor Grace
        Ọrẹ
        Ìkéde
        Prayer requests: Mary Okafor, surgery Tuesday
        Benediction
        """;

    private static BuilderChoices Choices(params LyricsSong[] songs) => new()
    {
        Date = new DateOnly(2026, 12, 27), Style = ServiceStyle.Carol, NewSongs = songs, SermonNotes = "The Light Has Come\nIsaiah 9:2\nThe people that walked in darkness",
        Announcements = [new AnnouncementCard("Watchnight", "Thursday 31 December, 10pm"), new AnnouncementCard("New Year Service", "Friday 1 January, 11am")],
    };

    // MARK: Reading the programme

    [Theory]
    [InlineData("Ìjọsìn", Moment.Worship)]
    [InlineData("IYIN", Moment.Praise)]
    [InlineData("Adura", Moment.Prayer)]
    [InlineData("Ọrẹ àti Ìdámẹ́wàá", Moment.Offering)]
    [InlineData("Ìkéde", Moment.Announcements)]
    [InlineData("Ìwàásù", Moment.Sermon)]
    [InlineData("Bíbélì kíkà", Moment.Reading)]
    [InlineData("Closing hymn", Moment.Hymn)]
    [InlineData("Call to worship", Moment.OpeningPrayer)]
    [InlineData("Thanksgiving offering", Moment.Offering)]
    [InlineData("Before the service", Moment.Other)]
    [InlineData("Amazing Grace", Moment.Other)]
    public void EachLineIsReadAsAMomentInEnglishAndYoruba(string line, Moment expected) =>
        Assert.Equal(expected, Moments.Classify(line));

    [Fact]
    public void TheProgrammeGivesMomentsPeopleHymnsAndReadingsAndKeepsPrayerRequestsPrivate()
    {
        var programme = ProgrammeReader.Read(Programme, Library);
        var lines = programme.Moments.ToList();
        Assert.Equal("2026-12-27", programme.Date);
        Assert.NotNull(programme.PrivacyWarning);
        Assert.DoesNotContain(programme.Lines, l => l.Raw.Contains("Okafor", StringComparison.Ordinal));

        var welcome = Assert.Single(lines, l => l.Moment == Moment.Welcome);
        Assert.Equal("Sis. Bola Ade", welcome.Person);
        Assert.Equal(10 * 60, welcome.StartsAt);
        Assert.Equal(Moment.Countdown, lines[0].Moment);
        Assert.Equal(5, lines[0].Minutes);

        var header = Assert.Single(programme.Lines, l => l.IsHeader);
        Assert.Equal(Moment.Praise, header.Moment);
        var faithful = Assert.Single(lines, l => l.SongTitle == "O Come All Ye Faithful");
        Assert.Equal("s-faithful", faithful.Song?.Id);
        Assert.Equal(Moment.Praise, faithful.Moment);
        var missing = Assert.Single(lines, l => l.SongTitle == "River of Mercy");
        Assert.Null(missing.Song);
        Assert.Equal(Moment.Praise, missing.Moment);

        Assert.Equal("Bro. Tunde", Assert.Single(lines, l => l.Moment == Moment.Worship).Person);
        var hymn = Assert.Single(lines, l => l.Moment == Moment.Hymn);
        Assert.Equal(245, hymn.HymnNumber);
        Assert.Equal("h-245", hymn.Song?.Id);

        var readings = lines.Where(l => l.Moment == Moment.Reading).ToList();
        Assert.Equal(2, readings.Count);
        Assert.Equal("Bro. Ade", readings[0].Person);
        Assert.Equal("Sis. Kemi", readings[1].Person);
        Assert.Equal("Isaiah 9:2–7", readings[0].Reference?.Display);
        Assert.Equal(5, Assert.Single(lines, l => l.Moment == Moment.SpecialItem).Minutes);
        var sermon = Assert.Single(lines, l => l.Moment == Moment.Sermon);
        Assert.Equal(("Pastor Grace", "The Light Has Come"), (sermon.Person, sermon.Detail));
        Assert.Contains(lines, l => l.Moment == Moment.Offering);
        Assert.Contains(lines, l => l.Moment == Moment.Announcements);
        Assert.Equal(Moment.Closing, lines[^1].Moment);
    }

    [Fact]
    public void ACapitalLineWithNoListUnderItIsAMomentAndNamesFillTheirMoments()
    {
        var programme = ProgrammeReader.Read("OPENING PRAYER\nBible reading: John 1:1-5\nPraise\nGHB 12\nSermon", Library,
            names: "Reader: Bro. Ade\nPreacher – Pastor Grace\nNot a role: someone");
        var lines = programme.Moments.ToList();
        Assert.DoesNotContain(programme.Lines, l => l.IsHeader);
        Assert.Equal(Moment.OpeningPrayer, lines[0].Moment);
        Assert.Equal("Bro. Ade", lines[1].Person);
        Assert.Equal(Moment.Praise, lines[2].Moment);
        Assert.Equal("h-12", lines[3].Song?.Id);
        Assert.Equal("Pastor Grace", lines[4].Person);
    }

    // MARK: Lyrics files

    [Fact]
    public void ALyricsFileIsCutIntoSongsByTheTitlesWeAreLookingFor()
    {
        const string file = "River of Mercy\n\nVerse 1\nRiver of mercy flowing down\nWashing every heart\n\nChorus\nFlow, river, flow\n\nMorning Has Come\n\nMorning has come and the night is gone\nSing to the King";
        // A second title the programme doesn't name is still a song of its own, never glued to the first.
        var songs = LyricsSplitter.Split(file, ["River of Mercy"]);
        Assert.Equal(["River of Mercy", "Morning Has Come"], songs.Select(s => s.Title));
        Assert.DoesNotContain("Morning has come", songs[0].Body, StringComparison.Ordinal);

        var both = LyricsSplitter.Split(file);
        Assert.Equal(["River of Mercy", "Morning Has Come"], both.Select(s => s.Title));
        Assert.StartsWith("Verse 1", both[0].Body, StringComparison.Ordinal);
        Assert.DoesNotContain("Morning", both[0].Body, StringComparison.Ordinal);

        var labelled = LyricsSplitter.Split("Title: Song One\nLine a\nLine b\nTitle: Song Two\nLine c");
        Assert.Equal(["Song One", "Song Two"], labelled.Select(s => s.Title));
        Assert.Equal("", Assert.Single(LyricsSplitter.Split("Just one\nsong of words")).Title);
        Assert.True(LyricsSplitter.Same("2. RIVER OF MERCY!", "River of Mercy"));
    }

    // MARK: The motion library

    [Fact]
    public void MotionFilesAreDescribedByTheirNamesAndFolders()
    {
        var countdown = MotionIndex.Classify("x", "Christmas/MW_ChristmasGlow_CountDown_5min.mp4", 300);
        Assert.Equal((MotionKind.Countdown, 5), (countdown.Kind, countdown.Minutes));
        Assert.Contains("christmas", countdown.Seasons);
        Assert.Equal(10, MotionIndex.Classify("x", "Countdowns/Plain Clock.mp4", 600).Minutes);
        Assert.Equal(MotionKind.MiniMovie, MotionIndex.Classify("x", "Mini Movies/Born This Day.mp4", 90).Kind);
        var loop = MotionIndex.Classify("x", "Backgrounds/Calm Blue Waters Loop.mov", 30);
        Assert.Equal(MotionKind.Background, loop.Kind);
        Assert.Contains(Mood.Calm, loop.Moods);
        Assert.Equal(MotionKind.Overlay, MotionIndex.Classify("x", "Gold Light Leak.mp4", 12).Kind);
        Assert.Equal(MotionKind.Still, MotionIndex.Classify("x", "Stills/Easter Sunrise.jpg", null).Kind);
        Assert.Equal(MotionKind.Title, MotionIndex.Classify("x", "Christmas Title.png", null).Kind);
        // A background word beats a film word in one name.
        Assert.Equal(MotionKind.Background, MotionIndex.Classify("x", "Mini Movies/Announcement Loop.mp4", 20).Kind);
    }

    [Fact]
    public void AScanOpensEachFileOnceAndRemembersItsLength()
    {
        var library = Path.Combine(folder, "Motion");
        Directory.CreateDirectory(Path.Combine(library, "Countdowns"));
        File.WriteAllBytes(Path.Combine(library, "Countdowns", "Glow.mp4"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(library, "Calm Loop.mp4"), [4]);
        File.WriteAllText(Path.Combine(library, "readme.txt"), "not media");
        var cache = Path.Combine(folder, "cache.json");
        var opened = 0;
        double? Length(string _) { opened++; return 300; }

        // Only the countdown whose name gives no length is opened (a loop's length doesn't matter).
        var first = MotionIndex.Scan(library, Length, cache, TestContext.Current.CancellationToken);
        Assert.Equal(2, first.Files.Count);
        Assert.Equal(1, opened);
        var again = MotionIndex.Scan(library, Length, cache, TestContext.Current.CancellationToken);
        Assert.Equal(1, opened);
        Assert.Equal(300, again.Find("Countdowns/Glow.mp4")?.Seconds);
        Assert.Empty(MotionIndex.Scan(Path.Combine(folder, "nowhere"), Length, null, TestContext.Current.CancellationToken).Files);
    }

    // MARK: Designing

    [Fact]
    public void TheWelcomeGetsAWelcomeCardAndItsCueSaysSo()
    {
        var welcome = Assert.Single(Designed().Rows, r => r.Moment == Moment.Welcome);
        Assert.Equal(OpenerKind.Welcome, welcome.Opener!.Kind);
        Assert.Equal("opener", welcome.Motion.Key);
        Assert.StartsWith("Welcome card (10 s) first, then a title card", welcome.RoomSees);
    }

    private static ServiceDesign Designed(MotionIndex? motion = null, BuilderChoices? choices = null) =>
        ServiceDesigner.Design(ProgrammeReader.Read(Programme, Library), new LibrarySnapshot(Library), motion ?? MotionIndex.Empty,
            choices ?? Choices() with { NoMotionFolder = motion is null });

    [Fact]
    public void WithNoMotionLibraryEverythingIsMadeHereAndTheScreenIsNeverBlack()
    {
        var design = Designed();
        Assert.Contains(design.Notes, n => n.Contains("No motion library folder", StringComparison.Ordinal));
        Assert.Equal("Carol Service · 27 Dec 2026", design.ServiceName);
        Assert.Equal([Moment.WalkIn, Moment.Countdown, Moment.Opener], design.Rows.Take(3).Select(r => r.Moment));
        Assert.Equal("Walk-out", design.Rows[^1].Title);
        Assert.Equal(("9:30", "9:55", "10:00"), (design.Rows[0].Clock, design.Rows[1].Clock, design.Rows[2].Clock));
        Assert.Equal("opener", design.Rows[1].Motion.Key);
        Assert.Equal((OpenerKind.Countdown, 300.0), (design.Rows[1].Opener?.Kind, design.Rows[1].Opener?.Seconds));
        Assert.Equal(OpenerKind.Bumper, design.Rows[2].Opener?.Kind);
        Assert.All(design.Rows.Where(r => r.Background.Key != "keep"), r => Assert.StartsWith("made:", r.Background.Key, StringComparison.Ordinal));
        Assert.DoesNotContain(design.Warnings, w => w.Rule == FourRules.NeverBlack);
        // The walk-in is the announcement loop, and so is the announcements moment.
        Assert.Equal("announcements", design.Rows[0].Content.Key);
        Assert.Equal(OpenerKind.Announcements, design.Rows.Single(r => r.Moment == Moment.Announcements).Opener?.Kind);
    }

    [Fact]
    public void TheDesignChoosesRealThingsAndSaysWhatIsMissing()
    {
        var design = Designed();
        var missing = Assert.Single(design.Missing);
        Assert.Equal("River of Mercy", missing.Title);
        Assert.Contains(design.Warnings, w => w.Rule == FourRules.WordsFirst && w.Row == missing.Number);
        Assert.Contains(Pick.Plain, missing.ContentChoices);
        Assert.Equal("song:s-faithful", design.Rows.Single(r => r.Title == "O Come All Ye Faithful").Content.Key);
        var reading = design.Rows.First(r => r.Moment == Moment.Reading);
        Assert.Equal("reading:Isaiah 9:2–7", reading.Content.Key);
        Assert.Equal(new NameStrap("Bro. Ade", "Isaiah 9:2–7"), reading.Strap);
        var sermon = design.Rows.Single(r => r.Moment == Moment.Sermon);
        Assert.Equal(("notes", "opener"), (sermon.Content.Key, sermon.Motion.Key));
        Assert.Equal("The Light Has Come", sermon.Opener?.Title);
        Assert.Equal(new NameStrap("Pastor Grace", "Preacher"), sermon.Strap);
        Assert.Equal("card", design.Rows.Single(r => r.Moment == Moment.Offering).Content.Key);
        Assert.All(design.Rows.Where(r => r.Content.Key == "card" || r.Content.Kind == "reading"), r => Assert.Equal(1, FourRules.Presses(r)));
        Assert.All(design.Rows, r => Assert.False(string.IsNullOrWhiteSpace(r.YouDo), r.Title));
        Assert.All(design.Rows, r => Assert.False(string.IsNullOrWhiteSpace(r.Cue), r.Title));
        Assert.True(design.Rows.Select(r => r.Section).OfType<string>().Distinct().Count() >= 5, string.Join(", ", design.Rows.Select(r => r.Section)));
    }

    [Fact]
    public void LyricsGivenFillTheMissingSongAndTheSameInputsGiveTheSameDesign()
    {
        var song = new LyricsSong("River of Mercy", "Verse 1\nRiver of mercy flowing down\n\nChorus\nFlow, river, flow");
        var design = Designed(choices: Choices(song) with { NoMotionFolder = true });
        Assert.Empty(design.Missing);
        Assert.Equal("new:0", design.Rows.Single(r => r.Title == "River of Mercy").Content.Key);
        var again = Designed(choices: Choices(song) with { NoMotionFolder = true });
        Assert.Equal(design.Rows.Select(r => (r.Content.Key, r.Background.Key, r.Motion.Key, r.Cue)), again.Rows.Select(r => (r.Content.Key, r.Background.Key, r.Motion.Key, r.Cue)));
    }

    [Fact]
    public void BackgroundsChangeWithTheMoodButNeverBetweenTwoQuietMoments()
    {
        var design = Designed();
        var praise = design.Rows.First(r => r.Moment == Moment.Praise);
        Assert.Equal("made:Bright", praise.Background.Key);
        Assert.Equal("keep", design.Rows.Single(r => r.Title == "River of Mercy").Background.Key);
        var readings = design.Rows.Where(r => r.Moment == Moment.Reading).ToList();
        Assert.Equal("made:Deep", readings[0].Background.Key);
        Assert.Equal("keep", readings[1].Background.Key);
        // The benediction follows the announcements, both spoken: the background stays.
        Assert.Equal("keep", design.Rows.Single(r => r.Moment == Moment.Closing).Background.Key);
        Assert.DoesNotContain(design.Warnings, w => w.Rule == FourRules.UnderSound);
    }

    [Fact]
    public void TheMotionLibraryIsUsedFirstAndTheSeasonDecides()
    {
        var motion = new MotionIndex(
        [
            MotionIndex.Classify("a", "Countdowns/Easter Dawn Countdown 5 min.mp4", 300),
            MotionIndex.Classify("b", "Countdowns/Christmas Snow Countdown 5 min.mp4", 300),
            MotionIndex.Classify("c", "Countdowns/Christmas Snow Countdown 10 min.mp4", 600),
            MotionIndex.Classify("d", "Mini Movies/Christmas Wonder.mp4", 80),
            MotionIndex.Classify("e", "Mini Movies/Easter Morning.mp4", 80),
            MotionIndex.Classify("f", "Backgrounds/Bright Praise Loop.mp4", 20),
            MotionIndex.Classify("g", "Backgrounds/Deep Night Sky Loop.mp4", 20),
            MotionIndex.Classify("h", "Overlays/Gold Sparkle Overlay.mp4", 20),
        ], "x");
        var design = Designed(motion);
        Assert.Empty(design.Notes);
        Assert.Equal("motion:Countdowns/Christmas Snow Countdown 5 min.mp4", design.Rows[1].Motion.Key);
        Assert.Equal("motion:Mini Movies/Christmas Wonder.mp4", design.Rows[2].Motion.Key);
        Assert.DoesNotContain(design.Rows[2].MotionChoices, p => p.Key.Contains("Easter", StringComparison.Ordinal));
        Assert.Equal("motion:Backgrounds/Bright Praise Loop.mp4", design.Rows.First(r => r.Moment == Moment.Praise).Background.Key);
        Assert.Equal("motion:Backgrounds/Deep Night Sky Loop.mp4", design.Rows.First(r => r.Moment == Moment.Reading).Background.Key);
        Assert.Equal("motion:Overlays/Gold Sparkle Overlay.mp4", design.Rows.Single(r => r.Moment == Moment.Closing).Overlay?.Key);
        Assert.Equal(["christmas", "new year"], ServiceDesigner.SeasonsFor(ServiceStyle.Sunday, new DateOnly(2026, 12, 27)));
    }

    // MARK: The four rules

    [Fact]
    public void TheFourRulesExplainWhatTheyWouldChange()
    {
        DesignRow Row(int n, Moment moment, Pick content, Pick background, string? section = null) =>
            new() { Number = n, Moment = moment, Title = $"Row {n}", Content = content, Background = background, Section = section, Line = new ProgrammeLine(n, moment, "x", "x") };
        var rows = new List<DesignRow>
        {
            Row(1, Moment.Welcome, new Pick("card", "Card"), Pick.None, "Welcome"),
            Row(2, Moment.Prayer, new Pick("card", "Card"), new Pick("made:Calm", "Calm")),
            Row(3, Moment.Reading, new Pick("card", "Card"), new Pick("made:Deep", "Deep")),
            Row(4, Moment.Praise, new Pick("song:x", "A song"), new Pick("made:Bright", "Bright")),
            Row(5, Moment.Praise, Pick.Missing, Pick.Keep),
        };
        var warnings = FourRules.Check(rows);
        Assert.Contains(warnings, w => w is { Rule: FourRules.NeverBlack, Row: 1 });
        Assert.Contains(warnings, w => w is { Rule: FourRules.UnderSound, Row: 3 });
        Assert.Contains(warnings, w => w is { Rule: FourRules.OnePress, Row: 4 });
        Assert.Contains(warnings, w => w is { Rule: FourRules.WordsFirst, Row: 5 });
        Assert.Contains(warnings, w => w is { Rule: FourRules.NeverBlack, Row: null });
    }

    // MARK: What is built

    [Fact]
    public void TheServiceHasHeadersCueNotesAndABackgroundRowBeforeALibrarySong()
    {
        var design = Designed();
        var service = ServiceBuild.Make(design, row => row.Content.Kind switch
        {
            "song" => new RowParts(PresentationId: row.Content.Value, BackgroundId: row.Background.Key == "keep" ? null : "bg-" + row.Background.Value),
            "card" or "notes" or "reading" => new RowParts(PresentationId: "deck-" + row.Number),
            _ when row.Moment == Moment.Countdown => new RowParts(Making: "Countdown 5:00"),
            _ => new RowParts(BackgroundId: "bg-walk"),
        });
        Assert.Equal("2026-12-27", service.ServiceDate);
        Assert.Equal("Carol Service · 27 Dec 2026", service.Name);
        Assert.Equal("Before the service", service.Items[0].Name);
        Assert.Equal(ServiceItemKind.Header, service.Items[0].ItemKind);
        var faithful = service.Items.FindIndex(i => i.RefId == "s-faithful");
        Assert.Equal(ServiceItemKind.Media, service.Items[faithful - 1].ItemKind);
        Assert.StartsWith("Background", service.Items[faithful - 1].Name, StringComparison.Ordinal);
        var missing = service.Items.Single(i => i.MxuSongTitle == "River of Mercy");
        Assert.Equal((ServiceItemKind.Info, "song"), (missing.ItemKind, missing.MxuKind));
        var countdown = service.Items.Single(i => i.Name.Contains("making", StringComparison.Ordinal));
        Assert.Equal(ServiceItemKind.Info, countdown.ItemKind);
        Assert.All(service.Items.Where(i => i.ItemKind != ServiceItemKind.Header), i =>
        {
            Assert.False(string.IsNullOrWhiteSpace(i.MxuDescription));
            Assert.Contains(i.MxuNotes!, n => n.Label == "You do");
        });
        Assert.True(ServiceBuild.Finish(service, countdown.Id, "m-1", "Countdown"));
        Assert.Equal((ServiceItemKind.Media, "m-1"), (countdown.ItemKind, countdown.RefId));
    }

    [Fact]
    public void TheCueSheetHasTheRulesTheColumnsAndAChecklist()
    {
        var design = Designed() with { Name = "Carol <Service>" };
        var html = CueSheet.Html(design, ["Countdown 5:00"]);
        Assert.StartsWith("<!DOCTYPE html>", html, StringComparison.Ordinal);
        foreach (var rule in FourRules.All) Assert.Contains(rule, html, StringComparison.Ordinal);
        foreach (var column in new[] { "When", "What the room sees", "You do", "Filler", "Notes" }) Assert.Contains($"<th>{column}</th>", html, StringComparison.Ordinal);
        Assert.Contains("Carol &lt;Service&gt;", html, StringComparison.Ordinal);
        Assert.Contains("Rehearsal checklist", html, StringComparison.Ordinal);
        Assert.Contains("Lyrics for “River of Mercy” added", html, StringComparison.Ordinal);
        Assert.Contains("“Countdown 5:00” has finished being made", html, StringComparison.Ordinal);
        Assert.Contains("Bro. Ade", html, StringComparison.Ordinal);
    }

    [Fact]
    public void OpenersComeFromOneFunctionAndTheSameAskGivesTheSameRecipe()
    {
        var a = OpenerChoices.For(Moment.Countdown, ServiceStyle.Carol, new OpenerAsk("Carol Service", Minutes: 7));
        Assert.Equal(JsonSerializer.Serialize(a), JsonSerializer.Serialize(OpenerChoices.For(Moment.Countdown, ServiceStyle.Carol, new OpenerAsk("Carol Service", Minutes: 7))));
        Assert.Equal((OpenerKind.Countdown, 420.0, "Carols begin in"), (a!.Kind, a.Seconds, a.Title));
        // Since Phase 19B each moment gets the opener kind made for it.
        var sermon = OpenerChoices.For(Moment.Sermon, ServiceStyle.Sunday, new OpenerAsk("Rooted", Speaker: "Pastor Grace", Reference: "John 1:1"))!;
        Assert.Equal((OpenerKind.SermonTitle, "cinematic", "Pastor Grace", "John 1:1"), (sermon.Kind, sermon.Look, sermon.Speaker, sermon.Reference));
        Assert.Equal(OpenerKind.Welcome, OpenerChoices.For(Moment.Welcome, ServiceStyle.Sunday, new OpenerAsk("Sunday Service"))!.Kind);
        Assert.Equal(OpenerKind.Offering, OpenerChoices.For(Moment.Offering, ServiceStyle.Sunday, new OpenerAsk("Offering"))!.Kind);
        Assert.Equal(OpenerKind.Bumper, OpenerChoices.For(Moment.Opener, ServiceStyle.Sunday, new OpenerAsk("Opener"))!.Kind);
        Assert.Equal("Christmas Gold", OpenerChoices.For(Moment.Welcome, ServiceStyle.Carol, new OpenerAsk("Carol Service"))!.Palette);
        Assert.Equal("vibrant", OpenerChoices.For(Moment.Announcements, ServiceStyle.Sunday, new OpenerAsk("x", Cards: [new("Tea", "After the service")]))!.Look);
        Assert.Null(OpenerChoices.For(Moment.Prayer, ServiceStyle.Sunday, new OpenerAsk("x")));
        Assert.Null(OpenerChoices.For(Moment.Announcements, ServiceStyle.Sunday, new OpenerAsk("x")));
        Assert.Equal(JsonSerializer.Serialize(MadeBackgrounds.For(Mood.Calm, ServiceStyle.Carol)), JsonSerializer.Serialize(MadeBackgrounds.For(Mood.Calm, ServiceStyle.Carol)));
        Assert.Equal("Advent", MadeBackgrounds.For(Mood.Calm, ServiceStyle.Carol).Palette);
    }

    // MARK: Design with AI

    [Fact]
    public void TheAiIsSentNoPrayerRequestsAndOnlyItsRowsChoicesAreKept()
    {
        var design = Designed();
        var prepared = BuilderAi.Prepare(ProgrammeReader.Read(Programme, Library), design);
        Assert.DoesNotContain("Okafor", prepared.Request.Ask, StringComparison.Ordinal);
        Assert.NotNull(prepared.PrivacyWarning);
        var contentKeys = JsonDocument.Parse(BuilderAi.Schema(design)).RootElement.GetProperty("properties").GetProperty("rows").GetProperty("items")
            .GetProperty("properties").GetProperty("content").GetProperty("enum").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Contains("song:s-faithful", contentKeys);

        var praise = design.Rows.First(r => r.Moment == Moment.Praise);
        var reading = design.Rows.First(r => r.Moment == Moment.Reading);
        var reply = JsonDocument.Parse($$"""
            {"rows":[
              {"row":{{praise.Number}},"content":"song:s-faithful","background":"made:Celebration","motion":"none","cue":"Bring the words up on the first note."},
              {"row":{{reading.Number}},"content":"song:invented","background":"motion:Not/There.mp4","motion":"none","cue":"Wait for the reader."},
              {"row":999,"content":"none","background":"keep","motion":"none","cue":"x"}
            ]}
            """).RootElement;
        var applied = BuilderAi.Read(reply, design);
        var newPraise = applied.Design.Rows.First(r => r.Number == praise.Number);
        Assert.Equal("made:Celebration", newPraise.Background.Key);
        Assert.StartsWith("Bring the words up", newPraise.Cue, StringComparison.Ordinal);
        var newReading = applied.Design.Rows.First(r => r.Number == reading.Number);
        Assert.Equal(reading.Content.Key, newReading.Content.Key);
        Assert.Equal(reading.Background.Key, newReading.Background.Key);
        Assert.Equal(3, applied.Ignored);
    }

    [Fact]
    public async Task DesignWithAiTalksToTheStandInServerAndKeepsTheRulesChoiceWhenTheReplyIsWrong()
    {
        using var server = new FakeAnthropicServer();
        var client = new AssistantClient(new AssistantLog(Path.Combine(folder, "log.jsonl")), server.Url);
        var design = Designed();
        server.ThenText("""{"rows":[{"row":2,"content":"none","background":"made:Nowhere","motion":"opener","cue":"Start it at 9:55 exactly."}]}""");
        var prepared = BuilderAi.Prepare(ProgrammeReader.Read(Programme, Library), design);
        var reply = await client.Ask("sk-ant-api03-test-0123456789abcdefghijklmnop", prepared.Request, TestContext.Current.CancellationToken);
        var applied = BuilderAi.Read(reply.Json, design);
        var countdown = applied.Design.Rows.Single(r => r.Number == 2);
        Assert.Equal(design.Rows[1].Background.Key, countdown.Background.Key);
        Assert.StartsWith("Start it at 9:55", countdown.Cue, StringComparison.Ordinal);
        Assert.Equal(1, applied.Ignored);
        var sent = server.Requests.Last(r => r.Method == "POST").Body;
        Assert.DoesNotContain("Okafor", sent, StringComparison.Ordinal);
        Assert.Contains("output_config", sent, StringComparison.Ordinal);
    }
}
