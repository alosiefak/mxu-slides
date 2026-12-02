using System.Text;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Scripture;

namespace MxU.Slides.Core.Tests.Scripture;

/// <summary>
/// Adding Bibles from files. Every Bible here is a tiny made-up one, written at run time into a
/// scratch folder: no real translation is ever in the repository (most are copyrighted).
/// One class, so its tests run one at a time: the added book names are app-wide.
/// </summary>
public sealed class AddedBiblesTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mxu-added-bibles-" + Guid.NewGuid().ToString("N")[..8]);

    public AddedBiblesTests() => Directory.CreateDirectory(root);

    private static ImportedBible Read(string path) => BibleImport.Read(path, cancel: TestContext.Current.CancellationToken);

    public void Dispose()
    {
        BibleBooks.UseAddedNames([]);
        PassageReference.AddedAbbreviations = [];
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    // Made-up words with Yoruba letters: under-dots (ọ ẹ ṣ), tone marks as one letter (á) and as a
    // separate mark (ọ́ = ọ + U+0301), so the test sees both survive.
    private const string Sixteen = "Ọ̀rọ̀ àdánwò kẹrìndínlógún, Ọlọ́run ṣe é";

    // An OpenLP CSV pair in Yoruba style: Yoruba book names and verses that start with their own number.
    private string YorubaCsv()
    {
        var folder = Path.Combine(root, "Yoruba");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "books.csv"),
            "1,1,\"Genesisi\",\"Gen\"\n43,2,\"Johanu\",\"Joh\"\n44,2,\"Iṣe Awọn Aposteli\",\"Iṣe\"\n70,3,\"Tobiti\",\"Tob\"\n",
            new UTF8Encoding(true));
        File.WriteAllText(Path.Combine(folder, "verses.csv"),
            "\"Genesisi\",1,1,\" 1 Ìdánwò àkọ́kọ́.\"\n"
            + "\"Genesisi\",1,2,\" 2 Ìdánwò, \"\"kejì\"\".\"\n"
            + "\"Johanu\",3,15,\" 15 Ẹsẹ àdánwò karùndínlógún.\"\n"
            + $"\"Johanu\",3,16,\" 16 {Sixteen}\"\n"
            + "\"Johanu\",3,17,\"17 Ẹsẹ àdánwò, 12 ọ̀rọ̀.\"\n"
            + "\"Johanu\",4,1,\" 1 Orí kẹrin.\"\n"
            + "\"Iṣe Awọn Aposteli\",1,1,\" 1 Ìwé kejì.\"\n"
            + "\"Tobiti\",1,1,\" 1 Kò sí.\"\n",
            new UTF8Encoding(false));
        return folder;
    }

    private (BibleCatalog Catalog, AddedBibles Store) Fresh()
    {
        var catalog = BibleCatalog.FromAssembly(typeof(BibleCatalog).Assembly);
        return (catalog, new AddedBibles(Path.Combine(root, "Data", "Bibles"), catalog));
    }

    [Fact]
    public void CsvFieldsMayHoldCommasQuotesAndLineBreaks()
    {
        var rows = BibleImport.Csv("1,\"a, b\",\"say \"\"hi\"\"\"\r\n2,\"two\nlines\",x").ToList();
        Assert.Equal(["1", "a, b", "say \"hi\""], rows[0]);
        Assert.Equal(["2", "two\nlines", "x"], rows[1]);
    }

    [Fact]
    public void TheFormatIsDetected()
    {
        var csv = YorubaCsv();
        Assert.Equal(BibleFileFormat.OpenLpCsv, BibleImport.Detect(csv));
        Assert.Equal(BibleFileFormat.OpenLpCsv, BibleImport.Detect(Path.Combine(csv, "verses.csv")));
        Assert.Equal(BibleFileFormat.OpenSong, BibleImport.Detect(OpenSongLatin1()));
        Assert.Equal(BibleFileFormat.Zefania, BibleImport.Detect(Zefania()));
        var other = Path.Combine(root, "song.xml");
        File.WriteAllText(other, "<song><title>Not a Bible</title></song>");
        Assert.Null(BibleImport.Detect(other));
        Assert.Throws<InvalidDataException>(() => Read(other));
    }

    [Fact]
    public void AYorubaCsvBibleIsReadWithItsOwnNamesAndExactLetters()
    {
        var bible = Read(YorubaCsv());
        Assert.Equal(BibleFileFormat.OpenLpCsv, bible.Format);
        Assert.Equal(7, bible.Verses.Count);
        Assert.Equal(["Tobiti"], bible.SkippedBooks); // id 70 is outside the 66
        var john316 = bible.Verses.Single(v => v is { Book: 42, Chapter: 3, Verse: 16 });
        Assert.Equal(Sixteen, john316.Text); // the leading "16" gone, every mark kept exactly
        Assert.Equal("Ẹsẹ àdánwò, 12 ọ̀rọ̀.", bible.Verses.Single(v => v is { Book: 42, Verse: 17 }).Text);
        Assert.Equal("Ìdánwò, \"kejì\".", bible.Verses[1].Text);
        Assert.Equal("Johanu", bible.BookNames[42]);
        Assert.Equal("Iṣe Awọn Aposteli", bible.BookNames[43]);
        Assert.Equal("Yoruba", bible.SuggestedAbbreviation);
        Assert.Equal(64, bible.SourceSha256.Length);
    }

    [Fact]
    public void AnAddedBibleWorksLikeABuiltInOne()
    {
        var (catalog, store) = Fresh();
        var changes = 0;
        catalog.Changed += () => changes++;
        var added = store.Save(Read(YorubaCsv()), "Yoruba Bible", "Yoruba");
        Assert.True(added.Added);
        Assert.Equal(1, changes);
        Assert.Same(added, catalog.Translations[^1]);
        Assert.Same(added, catalog.Find("yoruba"));
        Assert.False(catalog.IsBuiltIn(added.Id));
        Assert.Equal(7, added.Verses);

        var bible = catalog.Load(added.Id);
        Assert.Equal(7, bible.VerseCount);
        // English references find the verse in the Yoruba Bible; so do its own names, typed with or without marks.
        foreach (var typed in new[] { "John 3:16", "jn 3 16", "Johanu 3:16", "johanu 3.16", "Jòhánù 3:16" })
        {
            var reference = PassageReference.Parse(typed);
            Assert.NotNull(reference);
            var passage = bible.Read(reference);
            Assert.Equal(Sixteen, Assert.Single(passage.Verses).Text);
            Assert.Equal("Johanu 3:16", passage.Display);
        }
        Assert.Equal("yoruba", PassageReference.Parse("John 3:16 Yoruba")?.Translation?.ToLowerInvariant());
        // English names still mean what they did.
        Assert.Equal(42, BibleBooks.FindExact("John")!.Index);

        // Next verse across a chapter, then a book.
        var john = BibleBooks.WithCode("JOH")!.Index;
        Assert.Equal(new VerseRef(john, 4, 1), bible.After(new VerseRef(john, 3, 17)));
        Assert.Equal(new VerseRef(john + 1, 1, 1), bible.After(new VerseRef(john, 4, 1)));
        Assert.Equal(new VerseRef(john, 4, 1), bible.Before(new VerseRef(john + 1, 1, 1)));

        // Search finds the words with or without their marks.
        var hit = Assert.Single(catalog.Index(added.Id).Search("olorun", cancel: TestContext.Current.CancellationToken));
        Assert.Equal(16, hit.Verse.Ref.Verse);
        Assert.Equal("Ọlọ́run", hit.Verse.Text.Substring(hit.Matches[0].Start, hit.Matches[0].Length));
        Assert.NotEmpty(catalog.Index(added.Id).Search("Ọlọ́run", cancel: TestContext.Current.CancellationToken));

        // The slides name the book as the translation does.
        var deck = ScriptureSlides.Build(bible.Read(PassageReference.Parse("John 3:16-17")!), StarterPack.CleanGeometric.MakeTheme(), new() { VersesPerSlide = 1 });
        Assert.Equal("Johanu 3:16–17 (Yoruba)", deck.Name);
        Assert.Equal("Johanu 3:16 Yoruba", deck.Slides[0].Objects.Single(o => o.Name == "Reference").Text);
        Assert.Equal("Johanu 3", deck.Sections![0].Name);
        Assert.Contains(Sixteen, deck.Slides[0].Objects.Single(o => o.Name == "Verse").Text);
    }

    [Fact]
    public void AddedBiblesAreKeptOnlyInTheirFolderAndComeBackNextTime()
    {
        var csv = YorubaCsv();
        var before = Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToHashSet();
        var (_, store) = Fresh();
        var added = store.Save(Read(csv), "Yoruba Bible", "YOR");
        var written = Directory.GetFiles(root, "*", SearchOption.AllDirectories).Where(f => !before.Contains(f)).ToList();
        Assert.All(written, f => Assert.StartsWith(store.Folder, f));
        Assert.Equal(new[] { "bibles.json", added.Id + ".tsv.gz" }.Order(), written.Select(Path.GetFileName).Order());

        // Next start: a new store reads the list back into a new catalog.
        var (again, reopened) = Fresh();
        reopened.Load();
        var back = Assert.Single(reopened.Translations);
        Assert.Equal(added.Id, back.Id);
        Assert.Equal("Johanu", back.BookName(42));
        Assert.Equal(Sixteen, again.Load(back.Id)[new VerseRef(42, 3, 16)]);

        // Removing takes it out of the catalog and the folder; built-in ones can't be removed.
        Assert.False(reopened.Remove("kjv"));
        Assert.False(again.Remove("kjv"));
        Assert.True(reopened.Remove(back.Id));
        Assert.Null(again.Find("YOR"));
        Assert.Null(again.Loaded(back.Id));
        Assert.Equal(3, again.Translations.Count);
        Assert.False(File.Exists(Path.Combine(store.Folder, added.Id + ".tsv.gz")));
        Assert.Null(BibleBooks.FindExact("Johanu"));
        var (_, third) = Fresh();
        third.Load();
        Assert.Empty(third.Translations);
    }

    [Fact]
    public void AbbreviationsMustBeLettersAndNotTaken()
    {
        var (_, store) = Fresh();
        Assert.Null(store.Problem("NIV"));
        Assert.Null(store.Problem("Yoruba"));
        Assert.NotNull(store.Problem("KJV"));
        Assert.NotNull(store.Problem("web"));
        Assert.NotNull(store.Problem("John"));
        Assert.NotNull(store.Problem("N1V"));
        Assert.NotNull(store.Problem("X"));
        Assert.Throws<ArgumentException>(() => store.Save(Read(YorubaCsv()), "x", "KJV"));
    }

    // An OpenSong file in ISO-8859-1 with three books named in English.
    private string OpenSongLatin1()
    {
        var path = Path.Combine(root, "test.xmm");
        var xml = "<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?>\n<bible><b n=\"Genesis\"><c n=\"1\"><v n=\"1\">Au début, café.</v><v n=\"2\">Deuxième   ligne\n suite.</v></c></b>"
            + "<b n=\"John\"><c n=\"3\"><v n=\"16\">Père aimé.</v><v n=\"17-18\">Deux en un.</v></c></b>"
            + "<b n=\"Revelation\"><c n=\"22\"><v n=\"21\">Fin.</v></c></b></bible>";
        File.WriteAllBytes(path, Encoding.Latin1.GetBytes(xml));
        return path;
    }

    [Fact]
    public void AnOpenSongFileInIso88591KeepsItsAccents()
    {
        var bible = Read(OpenSongLatin1());
        Assert.Equal(BibleFileFormat.OpenSong, bible.Format);
        Assert.Equal(5, bible.Verses.Count);
        Assert.Equal("Au début, café.", bible.Verses[0].Text);
        Assert.Equal("Deuxième ligne suite.", bible.Verses[1].Text);
        Assert.Equal(new ImportedVerse(42, 3, 16, "Père aimé."), bible.Verses[2]);
        Assert.Equal(17, bible.Verses[3].Verse); // "17-18" is read as 17
        Assert.Equal(65, bible.Verses[4].Book);
        Assert.All(bible.BookNames, Assert.Null); // English names: the app's own are used
        Assert.Equal("TEST", bible.SuggestedAbbreviation);
    }

    [Fact]
    public void AnOpenSongFileWithAll66BooksIsReadInOrderWhateverItsNames()
    {
        var xml = new StringBuilder("<bible>");
        for (var b = 1; b <= 66; b++) xml.Append($"<b n=\"Ìwé {b}\"><c n=\"1\"><v n=\"1\">Ẹsẹ {b}.</v></c></b>");
        var path = Path.Combine(root, "sixty-six");
        File.WriteAllText(path, xml.Append("</bible>").ToString());
        var bible = Read(path);
        Assert.Equal(66, bible.Verses.Count);
        Assert.Equal("Ẹsẹ 43.", bible.Verses.Single(v => v.Book == 42).Text);
        Assert.Equal("Ìwé 43", bible.BookNames[42]);
    }

    private string Zefania()
    {
        var path = Path.Combine(root, "zefania.xml");
        File.WriteAllText(path, """
            <?xml version="1.0" encoding="utf-8"?>
            <!DOCTYPE XMLBIBLE SYSTEM "zef2005.dtd">
            <XMLBIBLE biblename="Made-up Test Bible">
              <INFORMATION><title>Made-up Test Bible</title><identifier>MTB</identifier></INFORMATION>
              <BIBLEBOOK bnumber="1" bname="Genesis" bsname="Gen">
                <CHAPTER cnumber="1"><VERS vnumber="1">In the test <STYLE fs="italic">beginning</STYLE>.<NOTE>a footnote</NOTE></VERS><VERS>Second.</VERS></CHAPTER>
              </BIBLEBOOK>
              <BIBLEBOOK bnumber="43" bname="Jòhánù" bsname="Jhn">
                <CHAPTER cnumber="3"><VERS vnumber="16">Test love.</VERS></CHAPTER>
              </BIBLEBOOK>
              <BIBLEBOOK bnumber="67" bname="Tobit"><CHAPTER cnumber="1"><VERS vnumber="1">Left out.</VERS></CHAPTER></BIBLEBOOK>
            </XMLBIBLE>
            """);
        return path;
    }

    [Fact]
    public void AZefaniaFileIsReadByBookNumberWithoutItsNotes()
    {
        var bible = Read(Zefania());
        Assert.Equal(BibleFileFormat.Zefania, bible.Format);
        Assert.Equal(3, bible.Verses.Count);
        Assert.Equal(new ImportedVerse(0, 1, 1, "In the test beginning."), bible.Verses[0]);
        Assert.Equal(new ImportedVerse(0, 1, 2, "Second."), bible.Verses[1]); // no vnumber: the next one
        Assert.Equal(new ImportedVerse(42, 3, 16, "Test love."), bible.Verses[2]);
        Assert.Equal(["Tobit"], bible.SkippedBooks);
        Assert.Equal("Jòhánù", bible.BookNames[42]);
        Assert.Equal("Jhn", bible.BookAbbreviations[42]);
        Assert.Equal("Made-up Test Bible", bible.SuggestedName);
        Assert.Equal("MTB", bible.SuggestedAbbreviation);
    }
}
