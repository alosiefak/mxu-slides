using System.Globalization;
using System.Text.RegularExpressions;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scripture;

namespace MxU.Slides.Assistant.Builder;

/// <summary>One line of the order of programme, read.</summary>
/// <param name="Title">The line without its time, length and person: "Bible reading: Isaiah 9:2-7".</param>
/// <param name="Detail">What follows the moment's label: the passage, the sermon's title, the song's title; null when the line is only a label.</param>
/// <param name="StartsAt">The start time written on the line, in minutes after midnight.</param>
/// <param name="Person">Who leads it ("Bro. Ade"), from the line or from the names given.</param>
/// <param name="SongTitle">For a sung line naming a song: its title, whether or not the library has it.</param>
/// <param name="Song">The library's song, when it has exactly one that fits.</param>
/// <param name="Section">The header the line sits under, if any.</param>
public sealed record ProgrammeLine(
    int Number, Moment Moment, string Title, string Raw, string? Detail = null,
    int? Minutes = null, int? StartsAt = null, string? Person = null, PassageReference? Reference = null,
    int? HymnNumber = null, string? SongTitle = null, Presentation? Song = null, bool Ambiguous = false,
    string? Section = null, bool IsHeader = false);

/// <summary>The order of programme, read: its name and date if it gave them, and its lines in order.</summary>
public sealed record Programme(string? Name, string? Date, IReadOnlyList<ProgrammeLine> Lines, string? PrivacyWarning = null)
{
    /// <summary>The lines that are moments (headers left out).</summary>
    public IEnumerable<ProgrammeLine> Moments => Lines.Where(l => !l.IsHeader);
}

/// <summary>
/// Reads an order of programme, as pasted or from a Word, PDF, ODT or text file, with no AI.
/// It builds on the Assistant's order-of-service reader (<see cref="ServicePlanReader"/>): that
/// reader finds the service's name and date, and reads each line for a song in the library; this
/// one adds what a builder needs on top:
/// <list type="bullet">
/// <item>the <b>moment</b> each line is (<see cref="Moments.Classify"/>, English and Yoruba);</item>
/// <item>the <b>person</b> leading it: "Bible reading – Bro. Ade", "Sermon (Pastor Grace)", "Prayer led by Sis. Bola";</item>
/// <item><b>hymn numbers</b> ("GHB 12", "Hymn 245") matched to the library's hymns;</item>
/// <item>the <b>Bible reference</b> anywhere in the line, read by the app's own parser;</item>
/// <item>start times and lengths, as the Assistant's reader reads them.</item>
/// </list>
/// A line in capitals or ending in a colon is a <b>header</b> only when the lines under it are a
/// list (bullets or songs); otherwise "OPENING PRAYER" is a moment like any other. Lines under a
/// sung header ("PRAISE & WORSHIP:") that name nothing else are taken as songs.
/// Prayer requests are held back first (<see cref="PrayerPrivacy"/>), as everywhere.
/// </summary>
public static partial class ProgrammeReader
{
    public static Programme Read(string text, IReadOnlyList<Presentation> library, string? names = null)
    {
        var raw = text.ReplaceLineEndings("\n").Split('\n').ToList();
        var lines = raw.Select(l => l.Trim()).ToList();
        // A line that is just "Praise" or "Prayer:" is that part of the service here, not the heading
        // of a list of praise reports or prayer requests to keep private; and any other moment ends such a list.
        var probe = lines.Select(l => PraiseLabel().IsMatch(l) ? "Praise and worship:" : PrayerLabel().IsMatch(l) ? "Prayer time:" : l).ToList();
        var safe = PrayerPrivacy.Strip(probe, i => Moments.Classify(lines[i]) is not (Moment.Prayer or Moment.Other));
        var whole = ServicePlanReader.ReadPlainly(string.Join("\n", lines.Where((_, i) => !safe.Withheld.Contains(i))), []);
        var named = whole.Name != "Order of service" ? whole.Name : null;
        var hymns = HymnNumbers(library);

        var read = new List<ProgrammeLine>();
        string? section = null;
        Moment? sectionMoment = null;
        var first = true;
        for (var i = 0; i < lines.Count; i++)
        {
            if (safe.Withheld.Contains(i) || lines[i].Length == 0) continue;
            var line = lines[i];
            var wasFirst = first;
            first = false;
            if (wasFirst && named is not null && line == named) continue;

            var rest = line;
            int? startsAt = null;
            if (StartTime().Match(rest) is { Success: true } time)
            {
                var hour = int.Parse(time.Groups[1].Value, CultureInfo.InvariantCulture) % 12 + (time.Groups[3].Value.StartsWith('p') || time.Groups[3].Value.StartsWith('P') ? 12 : 0);
                // "6:30" in a morning bulletin with no am/pm is 6:30; a service at 1–7 with no am/pm is the afternoon.
                if (time.Groups[3].Value.Length == 0 && int.Parse(time.Groups[1].Value, CultureInfo.InvariantCulture) is >= 1 and <= 7) hour += 12;
                startsAt = hour * 60 + int.Parse(time.Groups[2].Value, CultureInfo.InvariantCulture);
                rest = rest[time.Length..].Trim();
            }
            rest = Bullet().Replace(rest, "");
            int? minutes = null;
            if (Length().Match(rest) is { Success: true } length)
            {
                minutes = int.Parse(length.Groups[1].Value, CultureInfo.InvariantCulture);
                rest = rest.Remove(length.Index, length.Length).Trim(' ', '-', '–', '—', ',', '(', ')');
            }
            string? person = null;
            if (PersonAtEnd().Match(rest) is { Success: true } who)
            {
                person = who.Groups["who"].Value.Trim();
                rest = rest[..who.Index].Trim(' ', '-', '–', '—', ',', ':', '(');
            }
            if (rest.Length == 0) continue;

            // A header: capitals or a trailing colon, with a list under it.
            var looksLikeHeader = (rest.EndsWith(':') || (rest.Length <= 40 && rest.Any(char.IsLetter) && rest == rest.ToUpperInvariant()))
                && minutes is null && startsAt is null && person is null;
            if (looksLikeHeader && ListFollows(raw, lines, i, library))
            {
                section = Tidy(rest.TrimEnd(':'));
                sectionMoment = Moments.Classify(section);
                read.Add(new ProgrammeLine(read.Count + 1, sectionMoment ?? Moment.Other, section, line, IsHeader: true, Section: section));
                continue;
            }
            if (looksLikeHeader) rest = Tidy(rest.TrimEnd(':'));

            var moment = Moments.Classify(rest);
            var detail = LabelAndDetail(rest, moment);
            var reference = ScriptureReference.Matches(rest).Select(m => PassageReference.Parse(m.Text)).FirstOrDefault(r => r is not null);
            if (reference is not null && moment is Moment.Other) moment = Moment.Reading;
            // A header's list ends at a line that isn't in the list (not indented, no bullet) and is a moment of another kind.
            var listed = raw[i].Length > 0 && (char.IsWhiteSpace(raw[i][0]) || "-•*–·>".Contains(line[0], StringComparison.Ordinal));
            if (section is not null && !listed && moment != Moment.Other && sectionMoment is { } open
                && moment != open && !(Moments.IsSung(moment) && Moments.IsSung(open)))
            {
                section = null;
                sectionMoment = null;
            }

            // Hymns by number, then songs by title (the Assistant's reader, one line at a time).
            int? hymn = HymnNumber().Match(rest) is { Success: true } h ? int.Parse(h.Groups[1].Value, CultureInfo.InvariantCulture) : null;
            Presentation? song = null;
            var ambiguous = false;
            string? songTitle = null;
            if (hymn is { } number)
            {
                moment = Moment.Hymn;
                song = hymns.GetValueOrDefault(number);
                var after = HymnNumber().Replace(rest, "").Trim(' ', '-', '–', '—', ':', ',', '(', ')', '.');
                songTitle = song?.Name ?? (after.Length > 0 && Moments.Classify(after) is Moment.Other or Moment.Hymn && Moments.Plain(after) != "hymn" ? after : $"Hymn {number}");
            }
            else if (moment is not (Moment.Reading or Moment.Sermon) && reference is null)
            {
                var candidate = SongText(detail ?? rest);
                var asSong = ServicePlanReader.ReadPlainly(candidate, library).Rows.FirstOrDefault();
                var sungSection = sectionMoment is { } s && Moments.IsSung(s);
                if (asSong is { Kind: ServicePlanReader.Song } found && (found.Song is not null || found.Ambiguous))
                {
                    song = found.Song;
                    ambiguous = found.Ambiguous;
                    songTitle = found.Song?.Name ?? found.Title;
                }
                else if (Labelled(rest) || (Moments.IsSung(moment) && detail is not null) || (moment == Moment.Other && sungSection))
                {
                    songTitle = asSong is { Kind: ServicePlanReader.Song } labelled ? labelled.Title : candidate;
                }
                if (songTitle is not null && !Moments.IsSung(moment))
                    moment = sectionMoment is { } sung && Moments.IsSung(sung) ? sung : LooksLikeHymn(song) ? Moment.Hymn : Moment.Praise;
            }
            if (moment == Moment.Other && sectionMoment is { } inherited && songTitle is null) moment = inherited;

            read.Add(new ProgrammeLine(read.Count + 1, moment, rest, line, detail ?? songTitle, minutes, startsAt, person, reference, hymn, songTitle, song, ambiguous, section));
        }

        // Start times give lengths, as in the Assistant's reader: a line lasts until the next line with a time.
        for (var i = 0; i < read.Count; i++)
        {
            if (read[i].Minutes is not null || read[i].IsHeader || read[i].StartsAt is not { } from) continue;
            if (read.Skip(i + 1).FirstOrDefault(r => r.StartsAt is not null)?.StartsAt is { } until && until > from && until - from <= 180)
                read[i] = read[i] with { Minutes = until - from };
        }
        return new Programme(named, whole.Date, GiveNames(read, ReadNames(names)), safe.Warning);
    }

    /// <summary>
    /// The names box: one "role: name" per line ("Reader: Bro. Ade", "Preacher – Pastor Grace").
    /// Each becomes the person for the first line of that moment that has nobody yet.
    /// </summary>
    public static IReadOnlyList<(Moment Moment, string Name)> ReadNames(string? names)
    {
        if (string.IsNullOrWhiteSpace(names)) return [];
        var found = new List<(Moment, string)>();
        foreach (var line in names.ReplaceLineEndings("\n").Split('\n'))
        {
            var parts = NameLine().Match(line.Trim());
            if (!parts.Success) continue;
            var role = Moments.Plain(parts.Groups[1].Value);
            var moment = role switch
            {
                "host" or "mc" or "compere" or "anchor" => Moment.Welcome,
                "reader" or "readers" or "bible reader" or "lesson" => Moment.Reading,
                "preacher" or "minister" or "speaker" or "sermon" => Moment.Sermon,
                "choir" or "choirmaster" or "choir master" => Moment.SpecialItem,
                "worship leader" => Moment.Worship,
                "praise leader" or "praise" => Moment.Praise,
                "prayer" or "prayer leader" => Moment.Prayer,
                _ => Moments.Classify(role),
            };
            if (moment == Moment.Other) continue;
            foreach (var name in parts.Groups[2].Value.Split([',', ';', '&'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                found.Add((moment, name));
        }
        return found;
    }

    private static List<ProgrammeLine> GiveNames(List<ProgrammeLine> lines, IReadOnlyList<(Moment Moment, string Name)> names)
    {
        foreach (var (moment, name) in names)
        {
            var at = lines.FindIndex(l => !l.IsHeader && l.Moment == moment && l.Person is null);
            if (at >= 0) lines[at] = lines[at] with { Person = name };
        }
        return lines;
    }

    // "Bible reading: Isaiah 9:2-7" → "Isaiah 9:2-7"; "Sermon – The Light Has Come" → "The Light Has Come".
    private static string? LabelAndDetail(string line, Moment moment)
    {
        var split = LabelSplit().Match(line);
        if (!split.Success) return null;
        var detail = split.Groups[2].Value.Trim();
        if (detail.Length == 0) return null;
        // Only when the part before the separator is itself the label ("Sermon:"), not a title with a colon in it.
        return (Moments.Classify(split.Groups[1].Value) == moment && moment != Moment.Other) || Labelled(line) ? detail : null;
    }

    private static bool Labelled(string line) => SongLabel().IsMatch(line);

    private static string SongText(string text) => SongLabel().Replace(text, "").Trim();

    // A list follows a header: the next line with words is a bullet, indented, or a song.
    private static bool ListFollows(List<string> raw, List<string> lines, int i, IReadOnlyList<Presentation> library)
    {
        var at = lines.FindIndex(i + 1, l => l.Length > 0);
        if (at < 0) return false;
        var next = raw[at];
        if (next.Length > next.TrimStart().Length) return true;
        if (Bullet().IsMatch(lines[at])) return true;
        var row = ServicePlanReader.ReadPlainly(lines[at], library).Rows.FirstOrDefault();
        return row is { Kind: ServicePlanReader.Song } || HymnNumber().IsMatch(lines[at]);
    }

    private static string Tidy(string text) => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(text.ToLowerInvariant());

    /// <summary>A library song filed as a hymn (a "Hymns" folder, or "Hymn"/"GHB" in its name).</summary>
    public static bool LooksLikeHymn(Presentation? song) =>
        song is not null && (HymnNumber().IsMatch(song.Name) || (song.Folder?.Contains("hymn", StringComparison.OrdinalIgnoreCase) ?? false));

    /// <summary>
    /// The library's hymns by number: a song named "GHB 12", "Hymn 12 – …", or "12. …" in a
    /// folder of hymns. A number two songs share is left out, so the wrong hymn is never picked.
    /// </summary>
    public static Dictionary<int, Presentation> HymnNumbers(IEnumerable<Presentation> library)
    {
        var byNumber = new Dictionary<int, List<Presentation>>();
        foreach (var song in library)
        {
            int? number = HymnNumber().Match(song.Name) is { Success: true } named ? int.Parse(named.Groups[1].Value, CultureInfo.InvariantCulture)
                : (song.Folder?.Contains("hymn", StringComparison.OrdinalIgnoreCase) ?? false) && LeadingNumber().Match(song.Name) is { Success: true } lead
                    ? int.Parse(lead.Groups[1].Value, CultureInfo.InvariantCulture) : null;
            if (number is { } n) (byNumber.TryGetValue(n, out var list) ? list : byNumber[n] = []).Add(song);
        }
        return byNumber.Where(p => p.Value.Count == 1).ToDictionary(p => p.Key, p => p.Value[0]);
    }

    private const string Honorifics = @"Bro|Brother|Sis|Sister|Pastor|Pst|Rev|Revd|Reverend|Dr|Evang|Evangelist|Deacon|Deaconess|Dcn|Dcns|Elder|Mr|Mrs|Ms|Miss|Prophet|Prophetess|Apostle|Bishop|Mummy|Daddy|Baba|Mama|Iya|Prof|Chief|Minister|Min|Lady|Sir";

    [GeneratedRegex(@"(?:\s+(?:led\s+by|by|with)\s+|\s*[-–—,:(]\s*)(?<who>(?:" + Honorifics + @")\.?\s+\p{Lu}[\p{L}'’.\-]*(?:\s+\p{Lu}[\p{L}'’.\-]*){0,3})\s*\)?\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex PersonAtEnd();

    [GeneratedRegex(@"\b(?:C\.?A\.?C\.?\s*)?(?:GHB|Hymn|Hymnal)\s*(?:No\.?|#)?\s*(\d{1,4})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HymnNumber();

    [GeneratedRegex(@"^(\d{1,4})\s*[.:)\-–—]?\s+\S", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingNumber();

    [GeneratedRegex(@"^(\d{1,2})[:.](\d{2})\s*(?:([ap])\.?m\b\.?)?\s*[-–—:]?\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StartTime();

    [GeneratedRegex(@"^\s*(?:[-*•·]|\d{1,2}[.)])\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Bullet();

    [GeneratedRegex(@"[\s(\-–—,]*\b(\d{1,3})\s*(?:min(?:ute)?s?|')\b\.?\)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Length();

    [GeneratedRegex(@"^([^:–—]{2,40}?)\s*(?::|\s[-–—]\s)\s*(.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex LabelSplit();

    [GeneratedRegex(@"^(song|hymn|worship song|praise song|closing song|opening song|orin)\s*[:\-–—]\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SongLabel();

    [GeneratedRegex(@"^([\p{L} ]{2,30}?)\s*[:\-–—]\s*(.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex NameLine();

    [GeneratedRegex(@"^\W*praises?\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PraiseLabel();

    [GeneratedRegex(@"^\W*(?:opening\s+|closing\s+)?prayers?\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PrayerLabel();
}
