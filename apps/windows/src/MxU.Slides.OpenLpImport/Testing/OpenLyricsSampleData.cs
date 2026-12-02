using System.Text;

namespace MxU.Slides.OpenLpImport.Testing;

/// <summary>
/// Writes <b>made-up</b> OpenLyrics song files (OpenLP's export format) for the unit tests and the
/// app's self-test. As with <see cref="OpenLpSampleData"/>, every title, name and line here was
/// written for this file: no real song and no church's data is checked in.
/// </summary>
public static class OpenLyricsSampleData
{
    public const string Harvest = "Harvest Of Small Things";
    public const string Yoruba = "Ìmọ́lẹ̀ Òwúrọ̀";
    public const string Strings = "Wooden Strings";
    public const string Colours = "Coloured Windows";

    /// <summary>A Yoruba line, with under-dots and tone marks, for tests to look for.</summary>
    public const string YorubaLine = "Ìmọ́lẹ̀ dé, ẹ jẹ́ ká yọ̀";

    /// <summary>The name of the damaged file <see cref="WriteFolder"/> writes.</summary>
    public const string BrokenFile = "Torn Paper (Nobody).xml";

    /// <summary>One verse: its OpenLyrics name ("v1") and its slides, each the raw inside of a &lt;lines&gt; element.</summary>
    public sealed record Verse(string Name, params string[] Lines);

    /// <summary>An OpenLyrics 0.8 document, written the way OpenLP 2.4 exports one.</summary>
    public static string Song(
        string title, IEnumerable<Verse> verses, string verseOrder = "", string[]? authors = null,
        string ccli = "", string copyright = "", string songbook = "", string entry = "", string lang = "")
    {
        static string Escape(string text) => System.Security.SecurityElement.Escape(text);
        var xml = new StringBuilder();
        xml.Append("<?xml version='1.0' encoding='UTF-8'?>\n");
        xml.Append("<song xmlns=\"http://openlyrics.info/namespace/2009/song\" version=\"0.8\" createdIn=\"OpenLP 2.4.6\" modifiedIn=\"OpenLP 2.4.6\">\n");
        xml.Append("  <properties>\n    <titles>\n      <title>").Append(Escape(title)).Append("</title>\n    </titles>\n");
        if (copyright.Length > 0) xml.Append("    <copyright>").Append(Escape(copyright)).Append("</copyright>\n");
        if (ccli.Length > 0) xml.Append("    <ccliNo>").Append(Escape(ccli)).Append("</ccliNo>\n");
        if (verseOrder.Length > 0) xml.Append("    <verseOrder>").Append(Escape(verseOrder)).Append("</verseOrder>\n");
        xml.Append("    <authors>\n");
        foreach (var author in authors ?? ["Author Unknown"]) xml.Append("      <author>").Append(Escape(author)).Append("</author>\n");
        xml.Append("    </authors>\n");
        if (songbook.Length > 0) xml.Append("    <songbooks>\n      <songbook name=\"").Append(Escape(songbook)).Append("\" entry=\"").Append(Escape(entry)).Append("\"/>\n    </songbooks>\n");
        xml.Append("  </properties>\n  <lyrics>\n");
        foreach (var verse in verses)
        {
            xml.Append("    <verse name=\"").Append(verse.Name).Append('"').Append(lang.Length > 0 ? $" lang=\"{lang}\"" : "").Append(">\n");
            // Indented across lines, as real exports often are: only <br/> may start a new line.
            foreach (var lines in verse.Lines) xml.Append("      <lines>\n        ").Append(lines).Append("\n      </lines>\n");
            xml.Append("    </verse>\n");
        }
        xml.Append("  </lyrics>\n</song>\n");
        return xml.ToString();
    }

    /// <summary>
    /// A folder of four good songs (one in a subfolder), one damaged file and one XML file that is
    /// not a song, as an operator's folder of exports might look. Returns the folder.
    /// </summary>
    public static string WriteFolder(string folder)
    {
        Directory.CreateDirectory(Path.Combine(folder, "Hymns"));
        void Write(string name, string text) => File.WriteAllText(Path.Combine(folder, name), text, new UTF8Encoding(false));

        Write($"{Harvest} (Ada Testwell).xml", Song(Harvest,
            [
                new Verse("v1", "Seeds in the furrow<br/>Rain on the hill", "Wait for the morning<br/>Patient and still"),
                new Verse("c1", "Gather the harvest<br/>Of small things and slow"),
                new Verse("v2", "Bread on the table<br/>Lamps in a row"),
            ],
            verseOrder: "v1 c1 v2 c1", authors: ["Ada Testwell"], ccli: "7654399", copyright: "2021 Made-Up Hymns Ltd",
            songbook: "The Made-Up Hymnal", entry: "12"));
        Write(Path.Combine("Hymns", $"{Yoruba} (Fọlákẹ́ Àpẹẹrẹ).xml"), Song(Yoruba,
            [new Verse("v1", YorubaLine + "<br/>Ọjọ́ tuntun ti dé"), new Verse("c1", "Ọpẹ́ o, ọpẹ́ o<br/>Ẹ̀yin ará, ẹ yọ̀")],
            verseOrder: "v1 c1", authors: ["Fọlákẹ́ Àpẹẹrẹ"]));
        Write($"{Strings} (Bayo Sample).xml", Song(Strings,
            [new Verse("v1", "<chord name=\"C\"/>Wooden <chord name=\"G\"/>strings<br/><chord root=\"A\" structure=\"min\"/>Hum a <chord root=\"D\" bass=\"F#\"/>tune")],
            authors: ["."]));
        Write($"{Colours} (Nobody).xml", Song(Colours,
            [new Verse("v1", "<tag name=\"r\">Red</tag> and <tag name=\"gold\">gold</tag> glass<br/>Light on the floor")],
            authors: ["..."]));
        Write(BrokenFile, "<?xml version='1.0' encoding='UTF-8'?><song xmlns=\"http://openlyrics.info/namespace/2009/song\"><properties><titles><title>Torn");
        Write("settings.xml", "<?xml version='1.0'?><settings><volume>3</volume></settings>");
        return folder;
    }
}
