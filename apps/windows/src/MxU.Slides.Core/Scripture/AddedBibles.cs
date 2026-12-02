using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace MxU.Slides.Core.Scripture;

/// <summary>
/// The Bibles added on this PC (the Yoruba Bible, the NIV…), kept in one folder of the PC's own
/// data (the app passes <c>%LOCALAPPDATA%\MxU Slides\Bibles</c>). Windows only.
/// <para>
/// <b>Copyright.</b> Most modern translations are copyrighted, so the app never carries them: the
/// church adds the files it has, and the converted text stays in this folder on this PC. It isn't
/// in the library (which is shared with the Mac and synced), isn't in backups or exports, and is
/// never sent anywhere.
/// </para>
/// <para>
/// <b>The folder.</b> <c>bibles.json</c> lists them, in the same form as the built-in manifest,
/// and each one's text is <c>&lt;id&gt;.tsv.gz</c>, in the same form as the built-in texts (book
/// code, chapter, verse, words; gzip'd). Converting happens once, when a Bible is added; after
/// that it loads exactly as quickly as a built-in one. Files are written beside their final name
/// and then moved into place, so a crash mid-write never leaves half a Bible.
/// </para>
/// </summary>
public sealed class AddedBibles
{
    private const string ManifestName = "bibles.json";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly BibleCatalog catalog;
    private readonly Lock gate = new();

    public AddedBibles(string folder, BibleCatalog catalog)
    {
        Folder = folder;
        this.catalog = catalog;
    }

    /// <summary>Where the added Bibles live.</summary>
    public string Folder { get; }

    /// <summary>The added Bibles, in the order they were added.</summary>
    public IReadOnlyList<BibleTranslation> Translations { get; private set; } = [];

    /// <summary>
    /// Reads the folder's list and puts each Bible whose text is there into the catalog (the app
    /// does this once, when the Bible tool is first used). A missing or damaged list is no Bibles.
    /// </summary>
    public void Load()
    {
        List<BibleTranslation> listed = [];
        try
        {
            var path = Path.Combine(Folder, ManifestName);
            if (File.Exists(path)) listed = JsonSerializer.Deserialize<List<BibleTranslation>>(File.ReadAllText(path, Encoding.UTF8)) ?? [];
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            listed = [];
        }
        lock (gate)
        {
            Translations = [.. listed.Where(t => File.Exists(TextPath(t)))];
            foreach (var translation in Translations) Register(translation);
        }
        UseNames();
    }

    /// <summary>
    /// Why <paramref name="abbreviation"/> can't be used, or null when it can: 2–12 letters, not
    /// another translation's, not a book's name ("John 3:16 NIV" must read as the NIV).
    /// </summary>
    public string? Problem(string abbreviation)
    {
        var text = abbreviation.Trim();
        if (text.Length is < 2 or > 12 || !text.All(char.IsLetter)) return "Use 2 to 12 letters, like NIV or Yoruba.";
        if (catalog.Find(text) is { } other) return $"{other.Name} already uses “{other.Abbreviation}”.";
        if (BibleBooks.FindExact(text) is { } book) return $"“{text}” is the name of a book ({book.Name}).";
        return null;
    }

    /// <summary>
    /// Keeps a Bible read from a file: writes its text and adds it to the list and the catalog.
    /// Takes a second or two for a whole Bible, so the app calls it off the UI thread.
    /// </summary>
    public BibleTranslation Save(ImportedBible bible, string name, string abbreviation)
    {
        abbreviation = abbreviation.Trim();
        name = string.IsNullOrWhiteSpace(name) ? abbreviation : name.Trim();
        if (Problem(abbreviation) is { } problem) throw new ArgumentException(problem, nameof(abbreviation));
        Directory.CreateDirectory(Folder);
        // A fresh id each time, so a Bible removed and added again never meets an old copy in memory.
        var id = "added-" + Guid.NewGuid().ToString("N")[..8];
        var translation = new BibleTranslation(id, name, abbreviation,
            $"Added on this PC from {bible.Source} ({Describe(bible.Format)}) on {DateTime.Now:d MMMM yyyy}. "
                + "Its text is kept only on this PC, for this church's own use.",
            bible.Source, bible.SourceSha256, bible.Verses.Select(v => (v.Book, v.Chapter, v.Verse)).Distinct().Count(), id + ".tsv.gz",
            Added: true, BookNames: bible.BookNames, BookAbbreviations: bible.BookAbbreviations);

        var target = TextPath(translation);
        var temporary = target + ".writing";
        using (var file = File.Create(temporary))
        using (var gzip = new GZipStream(file, CompressionLevel.Optimal))
        using (var writer = new StreamWriter(gzip, new UTF8Encoding(false)))
        {
            writer.NewLine = "\n";
            foreach (var verse in bible.Verses)
                writer.WriteLine($"{BibleBooks.All[verse.Book].Code}\t{verse.Chapter}\t{verse.Verse}\t{verse.Text}");
        }
        File.Move(temporary, target, overwrite: true);

        lock (gate)
        {
            Translations = [.. Translations, translation];
            WriteManifest();
            Register(translation);
        }
        UseNames();
        return translation;
    }

    /// <summary>Removes an added Bible: from the catalog, the list and the folder. False for a built-in one.</summary>
    public bool Remove(string id)
    {
        BibleTranslation? translation;
        lock (gate)
        {
            translation = Translations.FirstOrDefault(t => t.Id == id);
            if (translation is null) return false;
            Translations = [.. Translations.Where(t => t.Id != id)];
            WriteManifest();
            catalog.Remove(id);
        }
        try { File.Delete(TextPath(translation)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // a reader still has it open: it goes next time
        UseNames();
        return true;
    }

    private string TextPath(BibleTranslation translation) => Path.Combine(Folder, Path.GetFileName(translation.File));

    private void Register(BibleTranslation translation)
    {
        var path = TextPath(translation);
        catalog.Add(translation, () => File.OpenRead(path));
    }

    private void WriteManifest()
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, ManifestName);
        var temporary = path + ".writing";
        File.WriteAllText(temporary, JsonSerializer.Serialize(Translations, Json), new UTF8Encoding(false));
        File.Move(temporary, path, overwrite: true);
    }

    // The added Bibles' book names, short forms and abbreviations become things people can type.
    private void UseNames()
    {
        var all = Translations;
        static IEnumerable<(string, int)> Each(IReadOnlyList<string?>? names) =>
            (names ?? []).Take(66).Select((name, book) => (name ?? "", book));
        BibleBooks.UseAddedNames(all.SelectMany(t => Each(t.BookNames).Concat(Each(t.BookAbbreviations))));
        PassageReference.AddedAbbreviations = [.. all.Select(t => t.Abbreviation)];
    }

    private static string Describe(BibleFileFormat format) => format switch
    {
        BibleFileFormat.OpenSong => "OpenSong",
        BibleFileFormat.Zefania => "Zefania XML",
        _ => "OpenLP CSV",
    };
}
