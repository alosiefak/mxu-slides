using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace MxU.Slides.Core.Scripture;

/// <summary>The kinds of Bible file the app can add.</summary>
public enum BibleFileFormat
{
    /// <summary>OpenSong: <c>&lt;bible&gt;&lt;b n="Genesis"&gt;&lt;c n="1"&gt;&lt;v n="1"&gt;</c>.</summary>
    OpenSong,

    /// <summary>Zefania XML: <c>&lt;XMLBIBLE&gt;&lt;BIBLEBOOK bnumber="1"&gt;&lt;CHAPTER cnumber="1"&gt;&lt;VERS vnumber="1"&gt;</c>.</summary>
    Zefania,

    /// <summary>OpenLP's two CSV files: <c>books.csv</c> and <c>verses.csv</c>.</summary>
    OpenLpCsv,
}

/// <summary>One verse read from a file: its book's place (0 = Genesis), chapter, verse and words.</summary>
public readonly record struct ImportedVerse(int Book, int Chapter, int Verse, string Text);

/// <summary>
/// A Bible read from a file, ready to keep (<see cref="AddedBibles.Save"/>): its verses mapped to
/// the 66 books, the file's own name for each book ("Johanu"; null where it's the English name),
/// any short forms the file gives, a name and abbreviation to suggest, and what was left out.
/// </summary>
public sealed record ImportedBible(
    BibleFileFormat Format,
    IReadOnlyList<ImportedVerse> Verses,
    IReadOnlyList<string?> BookNames,
    IReadOnlyList<string?> BookAbbreviations,
    string SuggestedName,
    string SuggestedAbbreviation,
    string Source,
    string SourceSha256,
    IReadOnlyList<string> SkippedBooks);

/// <summary>
/// Reads Bible files in the three formats churches move between programs (OpenSong, Zefania and
/// OpenLP's CSV pair) into verses of the 66 books. Windows only (the Mac has no Bible yet).
/// <para>
/// <b>Books.</b> Every book is matched to its place among the 66, so an English reference ("John
/// 3:16") finds the right verse in a Bible whose book names are Yoruba. Zefania numbers its books
/// (<c>bnumber</c>), OpenLP's books.csv does too (its id); OpenSong only names them, so a file
/// with all 66 books is read in order, and one with fewer by its English names. Books outside the
/// 66 (the Apocrypha) are left out and listed in <see cref="ImportedBible.SkippedBooks"/>.
/// </para>
/// <para>
/// <b>Words.</b> Kept exactly as the file has them (Yoruba tone marks and under-dots too), except
/// that runs of spaces, tabs and line breaks become one space, and a verse that starts with its
/// own number (OpenLP's Yoruba file: " 1 Ní atetekọṣe…") loses that number.
/// </para>
/// </summary>
public static class BibleImport
{
    static BibleImport()
    {
        // Older files declare Windows code pages ("windows-1252"), which .NET only reads with this.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <summary>
    /// What's at <paramref name="path"/>: an OpenSong or Zefania file, or OpenLP's CSV pair (a
    /// folder holding books.csv and verses.csv, or either of those files). Null when it's none of them.
    /// </summary>
    public static BibleFileFormat? Detect(string path)
    {
        if (CsvPair(path) is not null) return BibleFileFormat.OpenLpCsv;
        if (!File.Exists(path)) return null;
        try
        {
            using var reader = XmlReader.Create(path, XmlSettings);
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element) continue;
                return reader.LocalName.ToLowerInvariant() switch
                {
                    "bible" => BibleFileFormat.OpenSong,
                    "xmlbible" => BibleFileFormat.Zefania,
                    _ => null,
                };
            }
        }
        catch (XmlException) { }
        catch (IOException) { }
        return null;
    }

    /// <summary>
    /// Reads the Bible at <paramref name="path"/> (whatever <see cref="Detect"/> finds there).
    /// <paramref name="progress"/> hears how far it has got (0 to 1). Throws
    /// <see cref="InvalidDataException"/>, with words for the operator, when it can't be read.
    /// </summary>
    public static ImportedBible Read(string path, Action<double>? progress = null, CancellationToken cancel = default)
    {
        var format = Detect(path) ?? throw new InvalidDataException(
            "That isn't a Bible file the app knows. It reads OpenSong and Zefania XML files, and OpenLP's books.csv and verses.csv.");
        var bible = format switch
        {
            BibleFileFormat.OpenSong => ReadOpenSong(path, progress, cancel),
            BibleFileFormat.Zefania => ReadZefania(path, progress, cancel),
            _ => ReadOpenLpCsv(CsvPair(path)!.Value, progress, cancel),
        };
        if (bible.Verses.Count == 0) throw new InvalidDataException("No verses were found in that file.");
        progress?.Invoke(1);
        return bible;
    }

    // MARK: OpenSong

    private static ImportedBible ReadOpenSong(string path, Action<double>? progress, CancellationToken cancel)
    {
        var root = Load(path, progress);
        var books = root.Elements().Where(e => Is(e, "b")).ToList();
        var verses = new List<ImportedVerse>();
        var names = new string?[66];
        var skipped = new List<string>();
        for (var at = 0; at < books.Count; at++)
        {
            cancel.ThrowIfCancellationRequested();
            var name = Attribute(books[at], "n")?.Trim() ?? "";
            // All 66: in order, whatever their names (a Yoruba file's "Genesisi" first). Fewer: by English name.
            var book = books.Count == 66 ? at : BibleBooks.FindExact(name, english: true)?.Index ?? -1;
            if (book < 0)
            {
                skipped.Add(name.Length > 0 ? name : $"book {at + 1}");
                continue;
            }
            names[book] = OwnName(name, book);
            var chapterAt = 0;
            foreach (var chapter in books[at].Elements().Where(e => Is(e, "c")))
            {
                chapterAt = Number(Attribute(chapter, "n")) ?? chapterAt + 1;
                var verseAt = 0;
                foreach (var verse in chapter.Elements().Where(e => Is(e, "v")))
                {
                    verseAt = Number(Attribute(verse, "n")) ?? verseAt + 1;
                    Take(verses, book, chapterAt, verseAt, Words(verse));
                }
            }
            progress?.Invoke(0.5 + 0.5 * (at + 1) / books.Count);
        }
        var title = Attribute(root, "n") ?? Attribute(root, "name");
        return Finish(BibleFileFormat.OpenSong, verses, names, new string?[66], title, null, path, [path], skipped);
    }

    // MARK: Zefania

    private static ImportedBible ReadZefania(string path, Action<double>? progress, CancellationToken cancel)
    {
        var root = Load(path, progress);
        var info = root.Elements().FirstOrDefault(e => Is(e, "information"));
        string? Info(string name) => info?.Elements().FirstOrDefault(e => Is(e, name))?.Value.Trim() is { Length: > 0 } v ? v : null;
        var books = root.Elements().Where(e => Is(e, "biblebook")).ToList();
        var verses = new List<ImportedVerse>();
        var names = new string?[66];
        var shortNames = new string?[66];
        var skipped = new List<string>();
        for (var at = 0; at < books.Count; at++)
        {
            cancel.ThrowIfCancellationRequested();
            var element = books[at];
            var name = Attribute(element, "bname")?.Trim();
            // bnumber 1–66 is the book's place; without one, its English name, then its place in the file.
            var book = Number(Attribute(element, "bnumber")) is { } number
                ? number - 1
                : (name is null ? null : BibleBooks.FindExact(name, english: true)?.Index) ?? (books.Count == 66 ? at : -1);
            if (book is < 0 or >= 66)
            {
                skipped.Add(name ?? $"book {Attribute(element, "bnumber") ?? (at + 1).ToString(CultureInfo.InvariantCulture)}");
                continue;
            }
            if (name is { Length: > 0 }) names[book] = OwnName(name, book);
            if (Attribute(element, "bsname")?.Trim() is { Length: > 0 } shortName) shortNames[book] = shortName;
            var chapterAt = 0;
            foreach (var chapter in element.Elements().Where(e => Is(e, "chapter")))
            {
                chapterAt = Number(Attribute(chapter, "cnumber")) ?? chapterAt + 1;
                var verseAt = 0;
                foreach (var verse in chapter.Elements().Where(e => Is(e, "vers")))
                {
                    verseAt = Number(Attribute(verse, "vnumber")) ?? verseAt + 1;
                    Take(verses, book, chapterAt, verseAt, Words(verse));
                }
            }
            progress?.Invoke(0.5 + 0.5 * (at + 1) / books.Count);
        }
        return Finish(BibleFileFormat.Zefania, verses, names, shortNames, Info("title") ?? Attribute(root, "biblename"),
            Info("identifier"), path, [path], skipped);
    }

    // MARK: OpenLP CSV

    /// <summary>books.csv and verses.csv for a folder holding them, or for either file; null otherwise.</summary>
    private static (string Books, string Verses)? CsvPair(string path)
    {
        var folder = Directory.Exists(path) ? path
            : File.Exists(path) && Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(path) : null;
        if (folder is null) return null;
        var books = Path.Combine(folder, "books.csv");
        var verses = Path.Combine(folder, "verses.csv");
        return File.Exists(books) && File.Exists(verses) ? (books, verses) : null;
    }

    private static ImportedBible ReadOpenLpCsv((string Books, string Verses) files, Action<double>? progress, CancellationToken cancel)
    {
        // books.csv: id, testament, name, abbreviation. The id (1–66) is the book's place.
        var names = new string?[66];
        var shortNames = new string?[66];
        var byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var byId = new Dictionary<int, int>();
        var skipped = new List<string>();
        foreach (var row in Csv(ReadText(files.Books)))
        {
            if (row.Count < 3 || Number(row[0]) is not { } id) continue; // a heading row, or a blank one
            var name = row[2].Trim();
            if (id is < 1 or > 66)
            {
                skipped.Add(name);
                continue;
            }
            byId[id] = id - 1;
            if (name.Length > 0)
            {
                byName.TryAdd(name, id - 1);
                byName.TryAdd(BibleBooks.Key(name), id - 1);
                names[id - 1] = OwnName(name, id - 1);
            }
            if (row.Count > 3 && row[3].Trim() is { Length: > 0 } shortName) shortNames[id - 1] = shortName;
        }
        if (byId.Count == 0) throw new InvalidDataException("books.csv has no books in it (each row: id, testament, name, abbreviation).");

        // verses.csv: book (its name, or its id), chapter, verse, text.
        var verses = new List<ImportedVerse>();
        var text = ReadText(files.Verses);
        var lost = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = 0;
        foreach (var row in Csv(text))
        {
            if ((++rows & 4095) == 0)
            {
                cancel.ThrowIfCancellationRequested();
                progress?.Invoke(Math.Min(0.95, 0.95 * rows / 31102.0));
            }
            if (row.Count < 4 || Number(row[1]) is not { } chapter || Number(row[2]) is not { } verse) continue;
            var bookText = row[0].Trim();
            int? book = Number(bookText) is { } id
                ? byId.TryGetValue(id, out var place) ? place : null
                : byName.TryGetValue(bookText, out var named) || byName.TryGetValue(BibleBooks.Key(bookText), out named) ? named : null;
            if (book is not { } b)
            {
                if (lost.Add(bookText) && !skipped.Contains(bookText)) skipped.Add(bookText);
                continue;
            }
            Take(verses, b, chapter, verse, row[3]);
        }
        var folder = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(files.Verses)) ?? "");
        return Finish(BibleFileFormat.OpenLpCsv, verses, names, shortNames, folder, null, files.Verses, [files.Books, files.Verses], skipped);
    }

    /// <summary>
    /// Splits CSV text into rows of fields: commas between fields, a field in "quotes" may hold
    /// commas and line breaks, and "" inside quotes is one quote mark.
    /// </summary>
    public static IEnumerable<List<string>> Csv(string text)
    {
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"') field.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else quoted = false;
                continue;
            }
            switch (c)
            {
                case '"': quoted = true; break;
                case ',': row.Add(field.ToString()); field.Clear(); break;
                case '\r': break;
                case '\n':
                    row.Add(field.ToString());
                    field.Clear();
                    yield return row;
                    row = [];
                    break;
                default: field.Append(c); break;
            }
        }
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            yield return row;
        }
    }

    // A text file as UTF-8 (with or without its byte-order mark); one that isn't valid UTF-8 is
    // an older Windows file, read as Windows-1252.
    private static string ReadText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('﻿');
        }
        catch (DecoderFallbackException)
        {
            return Encoding.GetEncoding(1252).GetString(bytes);
        }
    }

    // MARK: Shared

    private static readonly XmlReaderSettings XmlSettings = new()
    {
        // Some files name a DTD; it's never fetched or used (and no file can make the app read others).
        DtdProcessing = DtdProcessing.Ignore,
        XmlResolver = null,
        IgnoreComments = true,
    };

    // The whole file (a few megabytes) in memory; the XML declaration's encoding is honoured
    // ("ISO-8859-1" in older OpenSong files). Reading it is the first half of the progress.
    private static XElement Load(string path, Action<double>? progress)
    {
        progress?.Invoke(0.05);
        using var reader = XmlReader.Create(path, XmlSettings);
        var root = XDocument.Load(reader).Root ?? throw new InvalidDataException("The file is empty.");
        progress?.Invoke(0.5);
        return root;
    }

    private static bool Is(XElement element, string name) => string.Equals(element.Name.LocalName, name, StringComparison.OrdinalIgnoreCase);

    private static string? Attribute(XElement element, string name) =>
        element.Attributes().FirstOrDefault(a => string.Equals(a.Name.LocalName, name, StringComparison.OrdinalIgnoreCase))?.Value;

    // A number at the start ("16", "16-17", " 3 "), or null.
    private static int? Number(string? text)
    {
        if (text is null) return null;
        var digits = new string(text.Trim().TakeWhile(char.IsDigit).ToArray());
        return digits.Length > 0 && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null;
    }

    // A verse's words without the notes some files carry inside it (Zefania's <NOTE>).
    private static string Words(XElement verse) =>
        string.Concat(verse.DescendantNodes().OfType<XText>()
            .Where(t => !t.Ancestors().TakeWhile(a => a != verse).Any(a => Is(a, "note"))));

    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex LeadingNumber = new(@"^(\d+)[\s.:)\]]+", RegexOptions.Compiled);

    private static void Take(List<ImportedVerse> verses, int book, int chapter, int verse, string raw)
    {
        var text = Spaces.Replace(raw, " ").Trim();
        // " 1 Ní atetekọṣe…": a verse that starts with its own number loses it.
        if (LeadingNumber.Match(text) is { Success: true } match
            && int.TryParse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number == verse)
            text = text[match.Length..];
        if (text.Length > 0) verses.Add(new ImportedVerse(book, chapter, verse, text));
    }

    // The file's name for a book, or null when it's just the English name (then the app's own
    // English, with "Psalm 23" for one psalm, is used).
    private static string? OwnName(string name, int book) =>
        name.Length == 0 || BibleBooks.FindExact(name, english: true)?.Index == book ? null : name;

    private static ImportedBible Finish(BibleFileFormat format, List<ImportedVerse> verses, string?[] names, string?[] shortNames,
        string? title, string? identifier, string source, IEnumerable<string> files, List<string> skipped)
    {
        var stem = Path.GetFileNameWithoutExtension(source);
        if (format == BibleFileFormat.OpenLpCsv) stem = title ?? stem;
        var looksYoruba = names.Count(n => n is not null) >= 10 && verses.Take(500).Any(v => v.Text.IndexOfAny(['ọ', 'ẹ', 'ṣ', 'Ọ', 'Ẹ', 'Ṣ']) >= 0);
        var name = !string.IsNullOrWhiteSpace(title) && format != BibleFileFormat.OpenLpCsv ? title.Trim() : looksYoruba ? "Yoruba Bible" : stem;
        var abbreviation = SuggestAbbreviation(identifier) ?? (looksYoruba ? "Yoruba" : SuggestAbbreviation(stem)) ?? "Added";
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in files) hash.AppendData(File.ReadAllBytes(file));
        return new ImportedBible(format, verses, names, shortNames, name, abbreviation,
            string.Join(" + ", files.Select(Path.GetFileName)), Convert.ToHexStringLower(hash.GetHashAndReset()), skipped);
    }

    // "niv.xml" → "NIV", "nkjv-2" → "NKJV", "Yoruba" → "Yoruba": letters only, short ones in capitals.
    private static string? SuggestAbbreviation(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var letters = new string(text.TakeWhile(c => char.IsLetter(c) || c is ' ' or '-' or '_').Where(char.IsLetter).ToArray());
        if (letters.Length is < 2 or > 12) return null;
        return letters.Length <= 5 ? letters.ToUpperInvariant() : char.ToUpperInvariant(letters[0]) + letters[1..];
    }
}
