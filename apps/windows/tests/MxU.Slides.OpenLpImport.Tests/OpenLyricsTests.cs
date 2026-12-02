using System.IO.Compression;
using System.Text;
using MxU.Slides.Core.Model;
using MxU.Slides.OpenLpImport.Testing;
using static MxU.Slides.OpenLpImport.Testing.OpenLyricsSampleData;

namespace MxU.Slides.OpenLpImport.Tests;

/// <summary>
/// OpenLyrics song files (OpenLP's export format), made up and written at run time, through the
/// same import the OpenLP database uses. No real song or church file is ever opened.
/// </summary>
public class OpenLyricsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Task<OpenLpImportResult> Import(TestLibrary library, params string[] paths) =>
        new OpenLpImporter(library.Store) { LinesPerSlide = 4 }.ImportAsync(paths, cancellationToken: Token);

    private static string WriteFile(TempFolder folder, string name, string text)
    {
        var path = folder.Combine(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return path;
    }

    private static Presentation Named(TestLibrary library, string name) =>
        library.Store.All<Presentation>().Single(p => p.Name == name);

    private static List<string> SungOrder(Presentation song)
    {
        var arrangement = Assert.Single(song.Arrangements ?? []);
        return arrangement.SectionIds.Select(id => song.Sections!.Single(section => section.Id == id).Name).ToList();
    }

    private static string AllText(Presentation song) =>
        string.Join("\n", song.Slides.SelectMany(slide => slide.Objects).Select(o => o.Text));

    private static List<string> SlideTexts(Presentation song, string sectionName)
    {
        var section = song.Sections!.Last(candidate => candidate.Name == sectionName);
        return song.Slides.Where(slide => slide.SectionId == section.Id).Select(slide => string.Join("\n", slide.Objects.Select(o => o.Text))).ToList();
    }

    private static OpenLyricsRead Read(string xml) =>
        OpenLyricsReader.Read(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "test.xml", 1);

    [Fact]
    public async Task VersesTheirOrderSlidesAndLineBreaksComeAcross()
    {
        using var folder = new TempFolder();
        using var library = new TestLibrary();
        var data = WriteFolder(folder.Combine("songs"));

        var result = await Import(library, Path.Combine(data, $"{Harvest} (Ada Testwell).xml"));

        Assert.Equal(1, result.SongsImported);
        var song = Named(library, Harvest);
        Assert.Equal(["Intro", "Verse 1", "Chorus", "Verse 2", "Chorus"], SungOrder(song));
        // Two <lines> in verse 1 are two slides; <br/> is a new line, and the file's indenting is not.
        Assert.Equal(["Seeds in the furrow\nRain on the hill", "Wait for the morning\nPatient and still"], SlideTexts(song, "Verse 1"));
        Assert.Equal(PresentationKind.Song, song.PresentationKind);
        Assert.Equal(PresentationOriginSource.LyricsFile, song.Origin?.Source);
        Assert.Equal(OpenLpSongMapper.OriginDetail, song.Origin?.Detail);
        Assert.Equal(7654399, song.Ccli?.SongNumber);
        Assert.Equal("Ada Testwell", song.Ccli?.Author);
        Assert.Equal(2021, song.Ccli?.CopyrightYear);
        // No song-book field exists: the title is left as it is, without the hymn number.
        Assert.DoesNotContain("12", song.Name);
    }

    [Fact]
    public void AVerseOrderNamingAMissingVerseLeavesThatStepOutAndSaysSo()
    {
        var read = Read(Song("Gone Missing", [new Verse("v1", "One line"), new Verse("c1", "Chorus line")], verseOrder: "v1 c1 v4 c1"));
        var mapped = OpenLpSongMapper.MapSong(read.Song!, linesPerSlide: 4);
        Assert.Equal(["Intro", "Verse 1", "Chorus", "Chorus"], SungOrder(mapped.Presentation!));
        Assert.Contains(mapped.Warnings, w => w.Contains("\"v4\""));
    }

    [Fact]
    public void VerseNamesFollowOpenLpsLetters()
    {
        Assert.Equal(("v", "1"), OpenLyricsReader.VerseName("v1"));
        Assert.Equal(("c", "2"), OpenLyricsReader.VerseName("C2"));
        Assert.Equal(("b", "1"), OpenLyricsReader.VerseName("b"));
        Assert.Equal(("v", "1"), OpenLyricsReader.VerseName("v1a"));
        Assert.Equal(("c", "3"), OpenLyricsReader.VerseName("chorus03"));
        Assert.Equal(("v", "1"), OpenLyricsReader.VerseName(null));

        // Parts of one verse (v1a, v1b) become one verse with a slide each.
        var read = Read(Song("Parts", [new Verse("v1a", "First part"), new Verse("v1b", "Second part"), new Verse("e1", "The end")]));
        var song = OpenLpSongMapper.MapSong(read.Song!, linesPerSlide: 4).Presentation!;
        Assert.Equal(["First part", "Second part"], SlideTexts(song, "Verse 1"));
        Assert.Equal(["The end"], SlideTexts(song, "Ending"));
    }

    [Fact]
    public void FormattingTagsGoAndTheirWordsStay()
    {
        var read = Read(Song("Tags", [new Verse("v1", "<tag name=\"r\">Red</tag> and <tag name=\"gold\">gold</tag> glass<br/><comment>softly</comment>Light <tag name=\"it\">on</tag> the floor")]));
        var song = OpenLpSongMapper.MapSong(read.Song!, linesPerSlide: 4);
        Assert.Equal(["Red and gold glass\nLight on the floor"], SlideTexts(song.Presentation!, "Verse 1"));
        Assert.Empty(song.Warnings);
    }

    [Fact]
    public void ChordsOfBothKindsAreKeptAsChords()
    {
        var verse = new Verse("v1",
            "<chord name=\"C\"/>Wooden <chord name=\"G/B\"/>strings<br/><chord root=\"A\" structure=\"min\"/>Hum <chord root=\"D\" structure=\"dom7\" bass=\"F#\">a</chord> tune");
        var lines = OpenLyricsReader.LinesText(System.Xml.Linq.XElement.Parse(
            $"<lines xmlns=\"http://openlyrics.info/namespace/2009/song\">{verse.Lines[0]}</lines>"));
        Assert.Equal("[C]Wooden [G/B]strings\n[Am]Hum [D7/F#]a tune", lines);

        var song = OpenLpSongMapper.MapSong(Read(Song("Chords", [verse])).Song!, linesPerSlide: 4).Presentation!;
        Assert.DoesNotContain('[', AllText(song));
        Assert.Contains("Wooden strings", AllText(song));
        Assert.Equal(4, song.Slides.SelectMany(s => s.Objects).Sum(o => o.Chords?.Count ?? 0));
    }

    [Theory]
    [InlineData("Author Unknown")]
    [InlineData(".")]
    [InlineData("...")]
    public void AStandInAuthorComesInAsNoAuthor(string standIn)
    {
        var read = Read(Song("Stand In", [new Verse("v1", "Words")], authors: [standIn]));
        var song = OpenLpSongMapper.MapSong(read.Song!).Presentation!;
        Assert.Null(song.Ccli?.Author);
    }

    [Fact]
    public async Task YorubaWordsSurviveExactly()
    {
        using var folder = new TempFolder();
        using var library = new TestLibrary();
        var data = WriteFolder(folder.Combine("songs"));

        await Import(library, data);

        var song = Named(library, Yoruba);
        Assert.Contains(YorubaLine, AllText(song), StringComparison.Ordinal);
        Assert.Equal("Fọlákẹ́ Àpẹẹrẹ", song.Ccli?.Author);
    }

    [Fact]
    public void OnlyTheFirstLanguageIsKept()
    {
        var xml = Song("Two Tongues", [new Verse("v1", "English words")], lang: "en")
            .Replace("</lyrics>", "<verse name=\"v1\" lang=\"yo\"><lines>Ọ̀rọ̀ Yorùbá</lines></verse></lyrics>");
        var read = Read(xml);
        Assert.Contains(read.Warnings, w => w.Contains("more than one language"));
        var song = OpenLpSongMapper.MapSong(read.Song!, linesPerSlide: 4).Presentation!;
        Assert.Equal(["English words"], SlideTexts(song, "Verse 1"));
    }

    [Fact]
    public void OtherXmlIsNotASongAndBrokenXmlSaysWhy()
    {
        Assert.False(Read("<settings><volume>3</volume></settings>").IsSong);
        var broken = Read("<song><properties><titles><title>Torn");
        Assert.True(broken.IsSong);
        Assert.Null(broken.Song);
        Assert.Contains(broken.Warnings, w => w.Contains("damaged XML"));
        // A song with no title takes its file's name.
        Assert.Equal("test", Read("<song><lyrics><verse name=\"v1\"><lines>Hi</lines></verse></lyrics></song>").Song?.Title);
    }

    [Fact]
    public async Task AFolderImportsEverySongEvenWithABrokenFileAndOtherXml()
    {
        using var folder = new TempFolder();
        using var library = new TestLibrary();
        var data = WriteFolder(folder.Combine("songs"));

        var result = await Import(library, data);

        Assert.Equal(5, result.SongsFound);
        Assert.Equal(4, result.SongsImported);
        Assert.Equal([BrokenFile], result.NotImported);
        Assert.Contains(result.Warnings, w => w.Title == BrokenFile && w.Message.Contains("damaged XML"));
        Assert.Contains(result.Warnings, w => w.Message.Contains("1 .xml file was not an OpenLyrics song"));
        Assert.Equal(new[] { Colours, Harvest, Yoruba, Strings }.Order(), library.Store.All<Presentation>().Select(p => p.Name).Order());
        // The stand-in authors "." and "..." are no credit at all.
        Assert.Null(Named(library, Strings).Ccli);
        Assert.Equal("Red and gold glass\nLight on the floor", SlideTexts(Named(library, Colours), "Verse 1").Single());
    }

    [Fact]
    public async Task AZipOfSongFilesImports()
    {
        using var folder = new TempFolder();
        using var library = new TestLibrary();
        var data = WriteFolder(folder.Combine("songs"));
        var zip = folder.Combine("exports.zip");
        ZipFile.CreateFromDirectory(data, zip);

        var result = await Import(library, zip);

        Assert.Equal(4, result.SongsImported);
        Assert.Contains(Yoruba, library.Store.All<Presentation>().Select(p => p.Name));
        Assert.Single(result.NotImported, name => name.EndsWith(BrokenFile, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AZipWithAnUnsafeNameIsRefused()
    {
        using var folder = new TempFolder();
        using var library = new TestLibrary();
        var zip = folder.Combine("bad.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(archive.CreateEntry("../../escape.xml").Open());
            writer.Write(Song("Escape", [new Verse("v1", "Out")]));
        }
        var error = await Assert.ThrowsAsync<OpenLpImportException>(() => Import(library, zip));
        Assert.Contains("unsafe", error.Message);
        Assert.Empty(library.Store.All<Presentation>());
    }

    [Fact]
    public async Task AFolderMixingAnOpenLpDataFolderAndSongFilesImportsBoth()
    {
        using var folder = new TempFolder();
        using var library = new TestLibrary();
        var root = folder.Combine("everything");
        OpenLpSampleData.WriteDataFolder(Path.Combine(root, "data"), OpenLpShape.V3);
        WriteFolder(Path.Combine(root, "exports"));

        var result = await Import(library, root);

        // Twelve database songs (two unusable) and five files (one damaged), and the three custom slides.
        Assert.Equal(17, result.SongsFound);
        Assert.Equal(14, result.SongsImported);
        Assert.Equal(3, result.CustomSlidesImported);
        var names = library.Store.All<Presentation>().Select(p => p.Name).ToList();
        Assert.Contains(OpenLpSampleData.MorningLight, names);
        Assert.Contains(Harvest, names);
    }

    [Fact]
    public async Task DuplicatesAreLeftOutAgainstTheLibraryAndAgainstEachOther()
    {
        using var folder = new TempFolder();
        using var library = new TestLibrary();
        var harvest = Song(Harvest, [new Verse("v1", "Seeds in the furrow<br/>Rain on the hill")], ccli: "7654399");
        var first = WriteFile(folder, "a/Harvest.xml", harvest);
        var twin = WriteFile(folder, "b/Harvest copy.xml", harvest);

        // The same song twice in one import: the second is left out.
        var result = await Import(library, first, twin);
        Assert.Equal(1, result.SongsImported);
        Assert.Equal([Harvest], result.SkippedDuplicates);

        // And again later: the library already has it.
        var again = await Import(library, first);
        Assert.Equal(0, again.SongsImported);
        Assert.Equal([Harvest], again.SkippedDuplicates);
        Assert.Single(library.Store.All<Presentation>());
    }

    [Fact]
    public async Task TheSameSongFromTheDatabaseAndFromAFileIsCaughtAsADuplicate()
    {
        using var folder = new TempFolder();
        using var library = new TestLibrary();
        var data = OpenLpSampleData.WriteDataFolder(folder.Combine("data"), OpenLpShape.V3);
        await Import(library, data);

        // OpenLP's export of a song the database import already brought in.
        var file = WriteFile(folder, "Morning.xml", Song(OpenLpSampleData.MorningLight,
            [new Verse("v1", "Morning light has come again<br/>Over roof and road and rain")], ccli: "7654321"));
        var result = await Import(library, file);

        Assert.Equal(0, result.SongsImported);
        Assert.Equal([OpenLpSampleData.MorningLight], result.SkippedDuplicates);
    }

    [Fact]
    public async Task FilesThatAreNotSongsAreRefusedWithAPlainMessage()
    {
        using var folder = new TempFolder();
        using var library = new TestLibrary();
        var file = WriteFile(folder, "settings.xml", "<settings/>");
        var error = await Assert.ThrowsAsync<OpenLpImportException>(() => Import(library, file));
        Assert.Contains("songs.sqlite", error.Message);
    }

    [Fact]
    public async Task ThousandsOfFilesImportQuickly()
    {
        using var folder = new TempFolder();
        using var library = new TestLibrary();
        var songs = folder.Combine("many");
        Directory.CreateDirectory(songs);
        for (var i = 0; i < 3500; i++)
            File.WriteAllText(Path.Combine(songs, $"Song {i}.xml"), Song($"Made Up Song {i}",
                [new Verse("v1", $"Line one of song {i}<br/>Line two", "Line three<br/>Line four"), new Verse("c1", $"Chorus of song {i}<br/>Sing it")],
                verseOrder: "v1 c1 v1 c1"));
        var progressReports = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var result = await new OpenLpImporter(library.Store).ImportAsync([songs], new SyncProgress(() => progressReports++), Token);

        clock.Stop();
        TestContext.Current.SendDiagnosticMessage($"3,500 OpenLyrics files imported in {clock.Elapsed.TotalSeconds:0.0} s");
        Assert.Equal(3500, result.SongsImported);
        Assert.True(progressReports > 3500);
        // The brief's goal is under a minute; this is a generous ceiling so a busy shared PC doesn't fail it.
        Assert.True(clock.Elapsed < TimeSpan.FromMinutes(2), $"took {clock.Elapsed}");
    }

    /// <summary>Counts reports on the importer's own thread (Progress&lt;T&gt; would post them elsewhere).</summary>
    private sealed class SyncProgress(Action report) : IProgress<OpenLpImportProgress>
    {
        public void Report(OpenLpImportProgress value) => report();
    }
}
