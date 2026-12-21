using System.Text.RegularExpressions;
using MxU.Slides.Core.Lyrics;

namespace MxU.Slides.Assistant.Builder;

/// <summary>One song cut out of a lyrics file: its title and its words, as typed.</summary>
public sealed record LyricsSong(string Title, string Body);

/// <summary>
/// Cuts a lyrics file holding several songs (a Word file the worship leader sends, say) into
/// songs, by their title lines. Three ways to see a title, most certain first:
/// <list type="number">
/// <item>a line that is one of the titles we are looking for (the songs the library doesn't have);</item>
/// <item>a line that says so: "Title: Way Maker", "Song 2: Way Maker";</item>
/// <item>a short line standing alone in its paragraph, not a section label (Verse 1, Chorus), with a
/// paragraph of words under it.</item>
/// </list>
/// The first of these that finds anything is used for the whole file. A file with no title in it
/// is one song, named after the one title we were looking for (or left for the person to name).
/// The words are only ever cut, never changed: the song is made from them with Reflow, as typed.
/// </summary>
public static partial class LyricsSplitter
{
    public static IReadOnlyList<LyricsSong> Split(string text, IReadOnlyList<string>? lookingFor = null)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n').Select(l => l.TrimEnd()).ToList();
        var wanted = (lookingFor ?? []).Where(t => t.Trim().Length > 0).ToList();

        var titles = Titles(lines, (line, _) => wanted.FirstOrDefault(w => Same(line, w)));
        if (titles.Count == 0) titles = Titles(lines, (line, _) => Labelled().Match(line.Trim()) is { Success: true } m ? m.Groups[1].Value.Trim() : null);
        if (titles.Count == 0) titles = Titles(lines, (line, at) => StandsAlone(lines, at) ? line.Trim() : null);
        if (titles.Count == 0)
        {
            var body = string.Join("\n", lines).Trim();
            return body.Length == 0 ? [] : [new LyricsSong(wanted.Count == 1 ? wanted[0] : "", body)];
        }

        var songs = new List<LyricsSong>();
        for (var t = 0; t < titles.Count; t++)
        {
            var from = titles[t].Line + 1;
            var to = t + 1 < titles.Count ? titles[t + 1].Line : lines.Count;
            var body = string.Join("\n", lines.Skip(from).Take(to - from)).Trim();
            if (body.Length > 0) songs.Add(new LyricsSong(titles[t].Title, body));
        }
        return songs;
    }

    /// <summary>The same title, ignoring case, accents, punctuation and a leading number ("2. Way Maker").</summary>
    public static bool Same(string line, string title)
    {
        var a = Key(line);
        return a.Length > 0 && a == Key(title);
    }

    private static string Key(string text) =>
        NotLetters().Replace(LeadingNumber().Replace(Moments.Plain(Labelled().Match(text.Trim()) is { Success: true } m ? m.Groups[1].Value : text), ""), "");

    private static List<(int Line, string Title)> Titles(List<string> lines, Func<string, int, string?> title)
    {
        var found = new List<(int, string)>();
        for (var i = 0; i < lines.Count; i++)
            if (lines[i].Trim().Length > 0 && title(lines[i], i) is { Length: > 0 } t) found.Add((i, t));
        return found;
    }

    // A short line alone in its paragraph, not a section label, with at least two lines of words under it.
    private static bool StandsAlone(List<string> lines, int at)
    {
        var line = lines[at].Trim();
        if (line.Length is 0 or > 60 || Reflow.LabelName(line) is not null || line.EndsWith(',') || line.EndsWith(';')) return false;
        if (at > 0 && lines[at - 1].Trim().Length > 0) return false;
        if (at + 1 >= lines.Count || lines[at + 1].Trim().Length > 0) return false;
        var next = lines.Skip(at + 1).SkipWhile(l => l.Trim().Length == 0).ToList();
        var paragraph = next.TakeWhile(l => l.Trim().Length > 0).ToList();
        // A label line ("Verse 1") under it counts as the start of a song.
        return paragraph.Count >= 2 || (paragraph.Count >= 1 && Reflow.LabelName(paragraph[0].Trim()) is not null);
    }

    [GeneratedRegex(@"^(?:title|song(?:\s*\d+)?|orin(?:\s*\d+)?)\s*[:\-–—]\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Labelled();

    [GeneratedRegex(@"^\s*\d{1,3}\s*[.)\-–—:]?\s*", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingNumber();

    [GeneratedRegex(@"[^\p{L}\p{N}]+", RegexOptions.CultureInvariant)]
    private static partial Regex NotLetters();
}
