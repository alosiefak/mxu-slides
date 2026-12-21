using MxU.Slides.Assistant.Builder;
using MxU.Slides.Core.Model;

namespace MxU.Slides.Assistant.Tests;

/// <summary>
/// The Service builder review's findings, one test each (Phase 19 review): the prayer list kept
/// private however it's laid out, the programme lines the reader misread, the lyrics splitter,
/// and the cue notes. Every name, song and request here is made up.
/// </summary>
public sealed class ServiceBuilderReviewTests
{
    private static Presentation Song(string id, string name, string? folder = null) => new()
    {
        Id = id, Name = name, PresentationKind = PresentationKind.Song, ThemeId = "theme", Slides = [], Folder = folder,
    };

    private static readonly Presentation[] Library =
    [
        Song("s-faithful", "O Come All Ye Faithful"),
        Song("s-joy", "Joy to the World"),
        Song("s-silent", "Silent Night"),
        Song("h-245", "245. Abide With Me", "Hymns"),
    ];

    private static List<ProgrammeLine> Moments(string text, string? names = null) => [.. ProgrammeReader.Read(text, Library, names).Moments];

    // b-tests-1, b-ai-sec-2: every line of a prayer list stays on the laptop, even ones that look like moments.
    [Fact]
    public void APrayerListOfManyLinesIsNeverReadOrSentEvenWhenALineLooksLikeAMoment()
    {
        const string text = """
            10:00 Opening prayer
            Prayer points:
            Mrs Adeyemi – healing after surgery
            Youth exams next week
            Children's choir trip safety
            The Okoro family, new baby
            Choir rehearsal on Saturday for Bro. Femi's recovery
            10:30 Hymn 245
            Benediction
            """;
        var programme = ProgrammeReader.Read(text, Library);
        foreach (var secret in new[] { "Adeyemi", "exams", "trip", "Okoro", "Femi" })
        {
            Assert.DoesNotContain(programme.Lines, l => l.Raw.Contains(secret, StringComparison.Ordinal));
            Assert.DoesNotContain(secret, programme.SafeText, StringComparison.Ordinal);
            Assert.Contains(programme.Withheld, w => w.Contains(secret, StringComparison.Ordinal));
        }
        Assert.NotNull(programme.PrivacyWarning);
        Assert.Contains(programme.Moments, l => l.Moment == Moment.Hymn && l.HymnNumber == 245);
        Assert.Equal(Moment.Closing, programme.Moments.Last().Moment);

        var design = ServiceDesigner.Design(programme, new LibrarySnapshot(Library), MotionIndex.Empty, new BuilderChoices { Date = new DateOnly(2026, 12, 27), NoMotionFolder = true });
        var ask = BuilderAi.Prepare(programme, design).Request.Ask;
        foreach (var secret in new[] { "Adeyemi", "exams", "trip", "Okoro", "Femi" }) Assert.DoesNotContain(secret, ask, StringComparison.Ordinal);
    }

    // b-logic-2: a moment of the service that is a prayer stays in the service.
    [Fact]
    public void PrayerForTheChurchIsAMomentAndNotAPrivateList()
    {
        var lines = Moments("10:00 Welcome\nPrayer for the Church – Deacon Bayo\nHymn 245");
        var prayer = Assert.Single(lines, l => l.Moment == Moment.Prayer);
        Assert.Equal("Deacon Bayo", prayer.Person);
        Assert.Equal(3, lines.Count);
    }

    // b-logic-1: a header row ("Time | Item | Person") and a title line aren't moments; a capital moment before a hymn is a moment.
    [Fact]
    public void HeaderRowsAreDroppedAndACapitalSermonBeforeAHymnIsAMoment()
    {
        var lines = Moments("Order of Service\nTime\tItem\tPerson\n10:00\tWelcome\tSis. Bola\nSERMON\nHymn 245");
        Assert.DoesNotContain(lines, l => l.Raw.Contains("Item", StringComparison.Ordinal));
        Assert.Equal([Moment.Welcome, Moment.Sermon, Moment.Hymn], lines.Select(l => l.Moment));
        Assert.Equal("Sis. Bola", lines[0].Person);
    }

    // b-logic-8: a Word table pasted as tab-separated cells.
    [Fact]
    public void ATabSeparatedWordTableIsReadAsTimeItemAndPerson()
    {
        var lines = Moments("9:55\tCountdown\t\n10:00\tCall to worship\tSis. Bola\n10:10\tFirst reading: Isaiah 9:2-7\tBro. Ade");
        Assert.Equal([Moment.Countdown, Moment.OpeningPrayer, Moment.Reading], lines.Select(l => l.Moment));
        Assert.Equal(("Sis. Bola", 10 * 60), (lines[1].Person, lines[1].StartsAt));
        Assert.Equal(("Bro. Ade", "Isaiah 9:2–7"), (lines[2].Person, lines[2].Reference?.Display));
    }

    // b-logic-3: songs listed under a timed praise line are the praise, starting at its time.
    [Fact]
    public void SongsUnderATimedPraiseLineAreItsSongsAndShareItsTime()
    {
        var lines = Moments("10:00 Welcome\n10:05 Praise & Worship (20 min)\n  • Joy to the World\n  • O Come All Ye Faithful\n10:25 Hymn 245");
        var songs = lines.Where(l => l.SongTitle is not null && l.Moment != Moment.Hymn).ToList();
        Assert.Equal(["Joy to the World", "O Come All Ye Faithful"], songs.Select(s => s.SongTitle));
        Assert.All(songs, s => Assert.Equal(Moment.Praise, s.Moment));
        Assert.Equal(10 * 60 + 5, songs[0].StartsAt);
        Assert.Equal(20, songs.Sum(s => s.Minutes ?? 0));
        Assert.Equal(10 * 60 + 25, Assert.Single(lines, l => l.Moment == Moment.Hymn).StartsAt);
    }

    // b-logic-4: "Carol:" is a sung line.
    [Fact]
    public void ACarolLabelIsASong()
    {
        var carol = Assert.Single(Moments("Carol: Silent Night"));
        Assert.Equal(("Silent Night", "s-silent"), (carol.SongTitle, carol.Song?.Id));
        Assert.Equal(Moment.Hymn, carol.Moment);
    }

    // b-logic-5, b-tests-3: 12:xx is noon, pm is the evening, and an evening programme without pm runs forward.
    [Theory]
    [InlineData(12, 0, "", null, 12 * 60)]
    [InlineData(12, 15, "pm", null, 12 * 60 + 15)]
    [InlineData(12, 5, "am", null, 5)]
    [InlineData(1, 30, "", null, 13 * 60 + 30)]
    [InlineData(7, 30, "", null, 7 * 60 + 30)]
    [InlineData(7, 45, "", 19 * 60, 19 * 60 + 45)]
    [InlineData(8, 0, "", 19 * 60 + 45, 20 * 60)]
    [InlineData(11, 45, "", 10 * 60, 11 * 60 + 45)]
    [InlineData(12, 10, "", 11 * 60 + 45, 12 * 60 + 10)]
    public void ClockTimesAreReadAsAChurchWritesThem(int hour, int minute, string ampm, int? previous, int expected) =>
        Assert.Equal(expected, ProgrammeReader.ClockOf(hour, minute, ampm, previous));

    [Fact]
    public void AProgrammePastNoonAndAnEveningProgrammeKeepTheirOrder()
    {
        var noon = Moments("11:30 Sermon\n12:00 Offering\n12:15 Benediction");
        Assert.Equal([11 * 60 + 30, 12 * 60, 12 * 60 + 15], noon.Select(l => l.StartsAt ?? 0));
        Assert.Equal(30, noon[0].Minutes);
        var evening = Moments("7:00 pm Welcome\n7:45 Sermon\n8:30 Benediction");
        Assert.Equal([19 * 60, 19 * 60 + 45, 20 * 60 + 30], evening.Select(l => l.StartsAt ?? 0));
        var night = Moments("11:45 pm Watchnight prayer\n12:05 am Benediction");
        Assert.Equal(20, night[0].Minutes);
    }

    // b-logic-6: UK dates, ordinals and weekdays.
    [Theory]
    [InlineData("03/01/2027", 2027, 1, 3)]
    [InlineData("Sunday 27th December 2026", 2026, 12, 27)]
    [InlineData("Carol Service – 27 December 2026", 2026, 12, 27)]
    [InlineData("1st January 2027", 2027, 1, 1)]
    [InlineData("27.12.2026", 2026, 12, 27)]
    public void DatesAreReadDayFirst(string line, int year, int month, int day) =>
        Assert.Equal(new DateOnly(year, month, day), ProgrammeReader.DateOf(line));

    [Fact]
    public void TheProgrammesOwnDateIsFoundUnderItsTitle()
    {
        var programme = ProgrammeReader.Read("Cornerstone Fellowship Order of Service\nSunday 3rd January 2027\n10:00 Welcome", Library);
        Assert.Equal("2027-01-03", programme.Date);
        Assert.Equal(Moment.Welcome, Assert.Single(programme.Moments).Moment);
    }

    // b-logic-7: the sermon line's title, preacher and passage come apart.
    [Fact]
    public void ASermonLineGivesTitlePreacherAndPassage()
    {
        var sermon = Assert.Single(Moments("Sermon (Iwaasu): \"The Word Became Flesh\" - Pastor Ojo, John 1:1-14"));
        Assert.Equal(Moment.Sermon, sermon.Moment);
        Assert.Equal("Pastor Ojo", sermon.Person);
        Assert.Equal("John 1:1–14", sermon.Reference?.Display);
        Assert.Equal("The Word Became Flesh", sermon.Detail);
    }

    // b-logic-9: a group after a dash is who leads it, not a song to find.
    [Fact]
    public void AGroupAfterADashIsWhoLeadsItNotASong()
    {
        var special = Assert.Single(Moments("Special Number - Youth Choir"));
        Assert.Equal(Moment.SpecialItem, special.Moment);
        Assert.Equal("Youth Choir", special.Person);
        Assert.Null(special.SongTitle);
    }

    // b-tests-7: welcome and opening prayer on one line is the welcome (the person is welcomed first).
    [Fact]
    public void WelcomeAndOpeningPrayerIsTheWelcome() =>
        Assert.Equal(Moment.Welcome, Builder.Moments.Classify("Welcome & Opening Prayer"));

    // b-logic-10, b-tests-2: the lyrics splitter keeps every word and never glues two songs.
    [Fact]
    public void TheLyricsSplitterKeepsWordsBeforeTheFirstTitleAndCutsAtEveryTitle()
    {
        const string file = "Lead me gently home\nHold my hand\n\nRiver of Mercy\nRiver of mercy flowing down\n\nMorning Has Come\n\nMorning has come and the night is gone\nThe day is new\n\nChorus\nSing, sing, sing\n\nChorus\nSing, sing, sing";
        var songs = LyricsSplitter.Split(file, ["River of Mercy"]);
        Assert.Equal(["", "River of Mercy", "Morning Has Come"], songs.Select(s => s.Title));
        Assert.Contains("Lead me gently home", songs[0].Body, StringComparison.Ordinal);
        Assert.Contains("Sing, sing, sing", songs[2].Body, StringComparison.Ordinal);
        var words = string.Join("\n", songs.Select(s => s.Title + "\n" + s.Body));
        foreach (var word in file.Split(['\n', ' ', ','], StringSplitOptions.RemoveEmptyEntries)) Assert.Contains(word, words, StringComparison.Ordinal);
        // A line of a verse that happens to end with a full stop isn't a title.
        Assert.Single(LyricsSplitter.Split("Amazing love\n\nHow can it be.\nThat thou my God"));
    }

    // b-tests-8, b-ux-10: what the operator reads starts with a capital.
    [Fact]
    public void YouDoAndTheCueStartWithACapital()
    {
        var programme = ProgrammeReader.Read("Praise\n- River of Mercy\n- Joy to the World\nHymn 245", Library);
        var design = ServiceDesigner.Design(programme, new LibrarySnapshot(Library), MotionIndex.Empty,
            new BuilderChoices { Date = new DateOnly(2026, 12, 27), NoMotionFolder = true, NewSongs = [new LyricsSong("River of Mercy", "River of mercy flowing down")] });
        Assert.All(design.Rows, r =>
        {
            Assert.True(r.YouDo.Length == 0 || char.IsUpper(r.YouDo[0]), r.YouDo);
            Assert.True(r.Cue.Length == 0 || !char.IsLower(r.Cue[0]), r.Cue);
        });
    }

    // b-ai-sec-4, b-ux-3, b-ux-8: a typed cue note survives a change of drop-down and is on the cue sheet.
    [Fact]
    public void ATypedCueNoteSurvivesARedescribeAndIsOnTheCueSheet()
    {
        var programme = ProgrammeReader.Read("10:00 Welcome – Sis. Bola\nHymn 245", Library);
        var design = ServiceDesigner.Design(programme, new LibrarySnapshot(Library), MotionIndex.Empty, new BuilderChoices { Date = new DateOnly(2026, 12, 27), NoMotionFolder = true });
        var hymn = design.Rows.Single(r => r.Moment == Moment.Hymn) with { Cue = "Wait for the organ's last chord.", CueEdited = true };
        var again = ServiceDesigner.Described(hymn with { Background = Pick.Keep });
        Assert.Equal("Wait for the organ's last chord.", again.Cue);
        Assert.Contains("Note: Wait for the organ's last chord.", CueSheet.NotesOf(again));
        var sheet = CueSheet.Html(design with { Rows = [.. design.Rows.Select(r => r.Number == again.Number ? again : r)] });
        Assert.Contains("Note: Wait for the organ&#39;s last chord.", sheet, StringComparison.Ordinal);
        // An untouched row's cue is the designer's own, and isn't repeated as a note.
        Assert.DoesNotContain(CueSheet.NotesOf(design.Rows[0]), n => n.StartsWith("Note:", StringComparison.Ordinal));
    }

    // b-ai-sec-7: section headings print in black, with no background needed.
    [Fact]
    public void SectionHeadingsPrintWithoutBackgrounds()
    {
        var design = ServiceDesigner.Design(ProgrammeReader.Read("Praise\n- Joy to the World\n- O Come All Ye Faithful\nSermon", Library), new LibrarySnapshot(Library), MotionIndex.Empty,
            new BuilderChoices { Date = new DateOnly(2026, 12, 27), NoMotionFolder = true });
        var html = CueSheet.Html(design);
        Assert.Contains("tr.section td { background:none; color:#000;", html, StringComparison.Ordinal);
        Assert.Contains("@page", html, StringComparison.Ordinal);
    }

    // b-ai-sec-5/6: a countdown of unknown length isn't chosen over one that says its length.
    [Fact]
    public void ACountdownOfUnknownLengthIsNotTheFirstChoice()
    {
        var motion = new MotionIndex([
            MotionIndex.Classify("a", "Countdowns/Plain Countdown.mp4", null),
            MotionIndex.Classify("b", "Countdowns/Christmas Snow Countdown 5 min.mp4", 300),
        ], "x");
        var design = ServiceDesigner.Design(ProgrammeReader.Read("9:55 Countdown\n10:00 Welcome", Library), new LibrarySnapshot(Library), motion,
            new BuilderChoices { Date = new DateOnly(2026, 12, 27), Style = ServiceStyle.Carol });
        var countdown = design.Rows.Single(r => r.Moment == Moment.Countdown);
        Assert.Equal("motion:Countdowns/Christmas Snow Countdown 5 min.mp4", countdown.Motion.Key);
        Assert.Contains(countdown.MotionChoices, c => c.Label.Contains("(length unknown)", StringComparison.Ordinal));
    }

    // b-ai-sec-1: an online-only cloud file is never opened for its length.
    [Fact]
    public void AnOnlineOnlyFileIsNotOpenedAndOnlyCountdownsWithNoLengthInTheNameAre()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"MxU motion scan {Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(folder, "Countdowns"));
        try
        {
            foreach (var name in new[] { "Countdowns/Plain Countdown.mp4", "Countdowns/Snow Countdown 5 min.mp4", "Calm Waters Loop.mp4", "Mini Movie Hope.mp4" })
                File.WriteAllBytes(Path.Combine(folder, name), [0]);
            var opened = new List<string>();
            var index = MotionIndex.Scan(folder, path => { opened.Add(Path.GetFileName(path)); return 300; }, null, TestContext.Current.CancellationToken);
            Assert.Equal(4, index.Files.Count);
            Assert.Equal(["Plain Countdown.mp4"], opened);
            Assert.True(MotionIndex.IsOnThisPc(new FileInfo(Path.Combine(folder, "Calm Waters Loop.mp4"))));
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            Assert.ThrowsAny<OperationCanceledException>(() => MotionIndex.Scan(folder, _ => 1, null, cancelled.Token));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // b-ai-sec-5: a bare "Praise" or "Prayer" line is a moment, not a prayer list; nothing is held back.
    [Fact]
    public void ABarePraiseLineIsNotAPrayerListAndTheWholeProgrammeIsSent()
    {
        var programme = ProgrammeReader.Read("Welcome\nOpening Prayer\nPraise\nWorship\nHymn 245\nBible reading: John 1:1-5\nSermon\nOffering\nClosing", Library);
        Assert.Null(programme.PrivacyWarning);
        Assert.Empty(programme.Withheld);
        var design = ServiceDesigner.Design(programme, new LibrarySnapshot(Library), MotionIndex.Empty, new BuilderChoices { Date = new DateOnly(2026, 12, 27), NoMotionFolder = true });
        var prepared = BuilderAi.Prepare(programme, design);
        Assert.Null(prepared.PrivacyWarning);
        Assert.DoesNotContain("(private: not sent)", prepared.Request.Ask, StringComparison.Ordinal);
        Assert.Contains("Offering", prepared.Request.Ask, StringComparison.Ordinal);
    }

    // b-ai-sec-6: the preacher's notes never reach the assistant, not even their first line in a label.
    [Fact]
    public void ThePreachersNotesAreNotSentInsideAChoiceLabel()
    {
        var programme = ProgrammeReader.Read("10:00 Welcome\nSermon", Library);
        var design = ServiceDesigner.Design(programme, new LibrarySnapshot(Library), MotionIndex.Empty,
            new BuilderChoices { Date = new DateOnly(2026, 12, 27), NoMotionFolder = true, SermonNotes = "Pray for Deacon Tunde before we start\nThe Light Has Come" });
        var ask = BuilderAi.Prepare(programme, design).Request.Ask;
        Assert.DoesNotContain("Tunde", ask, StringComparison.Ordinal);
        Assert.Contains("Sermon title opener", ask, StringComparison.Ordinal);
    }

    // Found by the full self-test: a library presentation named like a moment doesn't turn the moment into a song.
    [Fact]
    public void AMomentNamedLikeALibraryPresentationStaysThatMoment()
    {
        Presentation[] library = [.. Library, Song("p-ann", "Announcements"), Song("p-ann2", "Announcements"), Song("p-off", "Offering")];
        var lines = ProgrammeReader.Read("Announcements\nOffering\nCarol: Silent Night", library).Moments.ToList();
        Assert.Equal([Moment.Announcements, Moment.Offering, Moment.Hymn], lines.Select(l => l.Moment));
        Assert.Null(lines[0].SongTitle);
        Assert.False(lines[0].Ambiguous);
    }
}
