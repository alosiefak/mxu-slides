using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace MxU.Slides.OpenLpImport;

/// <summary>What <see cref="OpenLyricsReader.Read"/> made of one file.</summary>
/// <param name="Song">The song as an OpenLP row, or null when the file could not be used.</param>
/// <param name="IsSong">False when the file is some other XML (not an OpenLyrics song): it is left alone quietly.</param>
/// <param name="Warnings">What to tell the operator about this file (why it failed, or what was left out).</param>
public sealed record OpenLyricsRead(OpenLpSong? Song, bool IsSong, IReadOnlyList<string> Warnings);

/// <summary>
/// Reads one <b>OpenLyrics</b> file: the XML song format OpenLP exports (Tools › Export › OpenLyrics),
/// one song per <c>.xml</c> file. The format is public (openlyrics.org, versions 0.8 and 0.9):
/// <code>
/// &lt;song xmlns="http://openlyrics.info/namespace/2009/song" version="0.8"&gt;
///   &lt;properties&gt; titles, authors, copyright, ccliNo, verseOrder, songbooks… &lt;/properties&gt;
///   &lt;lyrics&gt;
///     &lt;verse name="v1"&gt;&lt;lines&gt;First line&lt;br/&gt;second line&lt;/lines&gt;&lt;/verse&gt;
///   &lt;/lyrics&gt;
/// &lt;/song&gt;
/// </code>
/// It does not make a song itself. It turns the file into the very same <see cref="OpenLpSong"/>
/// row the database reader makes, with the words written the way OpenLP keeps them in its database
/// (<c>&lt;verse type="v" label="1"&gt;</c>, <c>[---]</c> between slides, <c>{r}…{/r}</c> for
/// formatting, <c>[G]</c> for chords). From there the database import's own route takes over
/// (<see cref="OpenLpSongMapper.MapSong"/>, then the lyric importer), so a song from a file and the
/// same song from OpenLP's database come out identical, and are caught as duplicates of each other.
/// This is also what OpenLP itself does when it imports an OpenLyrics file.
/// </summary>
public static class OpenLyricsReader
{
    /// <summary>Reads a file from disk. <paramref name="displayName"/> is what warnings call it.</summary>
    public static OpenLyricsRead ReadFile(string path, string displayName, long id)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Read(stream, displayName, id);
    }

    /// <summary>
    /// Reads one OpenLyrics document. The text's encoding comes from the file itself (UTF-8 unless
    /// it says otherwise), so Yoruba letters arrive exactly as they were written.
    /// </summary>
    public static OpenLyricsRead Read(Stream stream, string displayName, long id)
    {
        XDocument document;
        try
        {
            // A DOCTYPE is skipped, never followed: a file from somewhere else must not make the reader fetch anything.
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            document = XDocument.Load(reader);
        }
        catch (XmlException error)
        {
            return new OpenLyricsRead(null, IsSong: true, [$"the file could not be read (damaged XML: {error.Message})"]);
        }

        // Namespaces are ignored (only the local names count): some exporters leave the namespace out.
        if (document.Root is not { } song || song.Name.LocalName != "song")
            return new OpenLyricsRead(null, IsSong: false, []);

        var warnings = new List<string>();
        var properties = Child(song, "properties");
        var titles = Children(Child(properties, "titles"), "title").Select(t => OneLine(t.Value)).Where(t => t.Length > 0).ToList();
        var title = titles.FirstOrDefault() ?? Path.GetFileNameWithoutExtension(displayName);
        var authors = Children(Child(properties, "authors"), "author").Select(a => OneLine(a.Value)).Where(a => a.Length > 0).ToList();

        var lyrics = LyricsXml(Child(song, "lyrics"), warnings);
        if (lyrics is null)
            return new OpenLyricsRead(null, IsSong: true, [.. warnings, "it has no <lyrics> part, so it was not imported"]);

        var row = new OpenLpSong(
            id, title, titles.Skip(1).FirstOrDefault(), lyrics,
            Text(Child(properties, "verseOrder")),
            Text(Child(properties, "copyright")),
            Text(Child(properties, "ccliNo")),
            authors);
        // Song books (<songbooks><songbook name="…" entry="12"/>) are not kept: the app has no place
        // for them, and the database import leaves them out too (see docs/phase15/openlp-import.md).
        return new OpenLyricsRead(row, IsSong: true, warnings);
    }

    /// <summary>
    /// The song's words in OpenLP's database form. Verse names like <c>v1</c>, <c>c2</c> or
    /// <c>v1a</c> become a type letter and a label; several <c>&lt;lines&gt;</c> in one verse become
    /// several slides (OpenLP's <c>[---]</c> mark); a verse split into parts (<c>v1a</c>, <c>v1b</c>)
    /// becomes one verse with a slide per part, as OpenLP does.
    /// </summary>
    internal static string? LyricsXml(XElement? lyrics, List<string> warnings)
    {
        if (lyrics is null) return null;
        var verses = Children(lyrics, "verse").ToList();

        // A song can hold its words in several languages, as repeated verses with a lang attribute.
        // Only the first language is kept: one song shows one set of words.
        var firstLanguage = Attribute(verses.FirstOrDefault(), "lang");
        if (verses.Any(verse => Attribute(verse, "lang") != firstLanguage))
        {
            warnings.Add($"it holds words in more than one language; only the first ({firstLanguage ?? "unnamed"}) was imported");
            verses = verses.Where(verse => Attribute(verse, "lang") == firstLanguage).ToList();
        }

        // Kept in the order first seen; parts of the same verse are joined.
        var merged = new List<(string Type, string Label, List<string> Slides)>();
        foreach (var verse in verses)
        {
            var (type, label) = VerseName(Attribute(verse, "name"));
            var slides = Children(verse, "lines").Select(LinesText).Where(text => text.Trim().Length > 0).ToList();
            var index = merged.FindIndex(m => m.Type == type && m.Label == label);
            if (index >= 0) merged[index].Slides.AddRange(slides);
            else merged.Add((type, label, slides));
        }

        return new XElement("song", new XAttribute("version", "1.0"),
            new XElement("lyrics", merged.Select(verse => new XElement("verse",
                new XAttribute("type", verse.Type), new XAttribute("label", verse.Label),
                new XCData(string.Join("\n" + OpenLpLyrics.OptionalSplit + "\n", verse.Slides)))))).ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>
    /// "v1" → ("v", "1"), "c" → ("c", "1"), "v1a" → ("v", "1"), "chorus2" → ("c", "2"). Only the
    /// first letter decides the type (OpenLP's own rule, applied later by <see cref="OpenLpLyrics"/>).
    /// </summary>
    internal static (string Type, string Label) VerseName(string? name)
    {
        var match = Regex.Match((name ?? "").Trim().ToLowerInvariant(), @"^(\D*)(\d*)");
        var letters = match.Groups[1].Value.Trim();
        var digits = match.Groups[2].Value;
        return (letters.Length > 0 ? letters[..1] : "v", digits.Length > 0 ? digits.TrimStart('0').PadLeft(1, '0') : "1");
    }

    /// <summary>
    /// One <c>&lt;lines&gt;</c> element as plain text. The words are "mixed content": text with
    /// elements among it. Line breaks in the file itself are only layout (files are often indented),
    /// so runs of spaces and newlines become one space; <c>&lt;br/&gt;</c> is what starts a new line.
    /// </summary>
    internal static string LinesText(XElement lines)
    {
        var text = new StringBuilder();
        Append(lines, text);
        return string.Join("\n", text.ToString().Split('\n').Select(line => line.Trim()));
    }

    private static void Append(XElement element, StringBuilder text)
    {
        foreach (var node in element.Nodes())
        {
            switch (node)
            {
                case XText run: // XCData is a kind of XText too
                    text.Append(Regex.Replace(run.Value, @"\s+", " "));
                    break;
                case XElement child:
                    switch (child.Name.LocalName)
                    {
                        case "br":
                            text.Append('\n');
                            break;
                        case "comment": // a note for the singers (e.g. "softly"), never shown
                            break;
                        case "line": // very old files (OpenLyrics 0.7) put each line in its own element
                            Append(child, text);
                            text.Append('\n');
                            break;
                        case "tag":
                            // Formatting: written as OpenLP's {name}…{/name}, which the database
                            // import already knows how to take out while keeping the words.
                            var name = Attribute(child, "name") ?? "";
                            text.Append('{').Append(name).Append('}');
                            Append(child, text);
                            text.Append("{/").Append(name).Append('}');
                            break;
                        case "chord":
                            if (ChordName(child) is { Length: > 0 } chord) text.Append('[').Append(chord).Append(']');
                            Append(child, text); // a 0.9 chord may wrap the syllable it sits on
                            break;
                        default: // anything else (a newer element this reader doesn't know): keep its words
                            Append(child, text);
                            break;
                    }
                    break;
            }
        }
    }

    /// <summary>
    /// A chord's name, as the app writes chords (<c>Am</c>, <c>G/B</c>). OpenLP 2 wrote
    /// <c>&lt;chord name="G/B"/&gt;</c>; OpenLyrics 0.9 writes <c>root</c>, <c>structure</c> and
    /// <c>bass</c> (<c>&lt;chord root="A" structure="min"/&gt;</c>). The common structure names are
    /// turned into the usual letters; a full chord formula ("3-5-m7-13") is too rare to be worth
    /// decoding, so such a chord keeps just its root.
    /// </summary>
    internal static string ChordName(XElement chord)
    {
        if (Attribute(chord, "name") is { } name) return name.Trim();
        var root = (Attribute(chord, "root") ?? "").Trim();
        if (root.Length == 0) return "";
        var structure = (Attribute(chord, "structure") ?? "").Trim();
        var suffix = structure switch
        {
            "" or "maj" or "major" => "",
            _ when structure.Contains('-') => "",
            _ when structure.StartsWith("min", StringComparison.Ordinal) => "m" + structure[3..],
            _ when structure.StartsWith("dom", StringComparison.Ordinal) => structure[3..],
            _ => structure,
        };
        var bass = (Attribute(chord, "bass") ?? "").Trim();
        return root + suffix + (bass.Length > 0 ? "/" + bass : "");
    }

    private static XElement? Child(XElement? parent, string name) =>
        parent?.Elements().FirstOrDefault(element => element.Name.LocalName == name);

    private static IEnumerable<XElement> Children(XElement? parent, string name) =>
        parent?.Elements().Where(element => element.Name.LocalName == name) ?? [];

    private static string? Attribute(XElement? element, string name) =>
        element?.Attributes().FirstOrDefault(attribute => attribute.Name.LocalName == name)?.Value;

    private static string? Text(XElement? element) => element is null ? null : element.Value.Trim();

    private static string OneLine(string text) => Regex.Replace(text, @"\s+", " ").Trim();
}
