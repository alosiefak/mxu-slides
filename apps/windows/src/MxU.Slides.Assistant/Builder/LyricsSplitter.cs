using System.Text.RegularExpressions;
using MxU.Slides.Core.Lyrics;

namespace MxU.Slides.Assistant.Builder;

/// <summary>One song cut out of a lyrics file: its title and its words, as typed.</summary>
public sealed record LyricsSong(string Title, string Body);

/// <summary>
/// Cuts a lyrics file holding several songs (a Word file the worship leader sends, say) into
/// songs, by their title lines. A title line is any of:
/// <list type="number">
/// <item>one of the titles we are looking for (the songs the library doesn't have), where it starts
/// a paragraph, the first time only (so a chorus line that repeats the title stays in the words);</item>
/// <item>a line that says so: "Title: Way Maker", "Song 2: Way Maker";</item>
/// <item>a short title-like line standing alone in its paragraph, not a section label (Verse 1,
/// Chorus) and not repeated elsewhere in the file, with a paragraph of words under it.</item>
/// </list>
/// All three are used together, so a song nobody named is still cut off on its own. Words above
/// the first title are kept as a song of their own. No word is dropped or changed: the songs are
/// made from them with Reflow, as typed.
/// </summary>
public static partial class LyricsSplitter
{
    public static IReadOnlyList<LyricsSong> Split(string text, IReadOnlyList<string>? lookingFor = null)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n').Select(l => l.TrimEnd()).ToList();
        var wanted = (lookingFor ?? []).Where(t => t.Trim().Length > 0).ToList();

        var cuts = new SortedDictionary<int, string>();
        var used = new HashSet<string>();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0) continue;
            var startsParagraph = i == 0 || lines[i - 1].Trim().Length == 0;
            if (startsParagraph && wanted.FirstOrDefault(w => Same(line, w)) is { } title && used.Add(Key(title)))
                cuts[i] = title;
            else if (Labelled().Match(line) is { Success: true } m)
                cuts[i] = m.Groups[1].Value.Trim();
            else if (StandsAlone(lines, i) && !Repeated(lines, i) && wanted.All(w => !Same(line, w) || used.Add(Key(w))))
                cuts[i] = line;
        }
        if (cuts.Count == 0)
        {
            var body = string.Join("\n", lines).Trim();
            return body.Length == 0 ? [] : [new LyricsSong(wanted.Count == 1 ? wanted[0] : "", body)];
        }

        var songs = new List<LyricsSong>();
        var titles = cuts.ToList();
        var before = string.Join("\n", lines.Take(titles[0].Key)).Trim();
        if (before.Length > 0) songs.Add(new LyricsSong("", before));
        for (var t = 0; t < titles.Count; t++)
        {
            var from = titles[t].Key + 1;
            var to = t + 1 < titles.Count ? titles[t + 1].Key : lines.Count;
            var body = string.Join("\n", lines.Skip(from).Take(to - from)).Trim();
            if (body.Length > 0) songs.Add(new LyricsSong(titles[t].Value, body));
        }
        return songs;
    }

    // The same line elsewhere in the file: a refrain, not a title.
    private static bool Repeated(List<string> lines, int at) =>
        lines.Where((l, i) => i != at && Key(l) == Key(lines[at])).Any();

    /// <summary>The same title, ignoring case, accents, punctuation and a leading number ("2. Way Maker").</summary>
    public static bool Same(string line, string title)
    {
        var a = Key(line);
        return a.Length > 0 && a == Key(title);
    }

    private static string Key(string text) =>
        NotLetters().Replace(LeadingNumber().Replace(Moments.Plain(Labelled().Match(text.Trim()) is { Success: true } m ? m.Groups[1].Value : text), ""), "");

    // A short line alone in its paragraph, not a section label, with at least two lines of words under it.
    private static bool StandsAlone(List<string> lines, int at)
    {
        var line = lines[at].Trim();
        if (line.Length is 0 or > 60 || Reflow.LabelName(line) is not null || line.EndsWith(',') || line.EndsWith(';') || line.EndsWith('.')) return false;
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
