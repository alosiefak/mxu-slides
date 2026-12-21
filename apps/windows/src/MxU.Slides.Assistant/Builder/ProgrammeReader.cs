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
    /// <summary>The lines kept private (prayer requests), exactly as written: nothing from them is ever sent or shown.</summary>
    public IReadOnlyList<string> Withheld { get; init; } = [];

    /// <summary>The programme with those lines replaced by a placeholder: the only text Design with AI may send.</summary>
    public string SafeText { get; init; } = "";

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
        var raw = text.ReplaceLineEndings("\n").Split('\n').Select(Cells).ToList();
        var lines = raw.Select(l => l.Trim()).ToList();
        // A line that is just "Praise" or "Prayer:" is that part of the service here, not the heading
        // of a list of praise reports or prayer requests to keep private.
        var probe = lines.Select(l => PraiseLabel().IsMatch(l) ? "Praise and worship:" : PrayerLabel().IsMatch(l) ? "Prayer time:" : l).ToList();
        var stripped = PrayerPrivacy.Strip(probe, i => EndsPrayerList(raw[i], lines[i]));
        // "10:20 Prayer for the Church and Nation" is a moment of the service, not someone's private request.
        var withheld = stripped.Withheld.Where(i => !IsServicePrayer(raw[i], lines[i])).ToHashSet();
        var safe = new PrayerPrivacy.Result([.. probe.Select((l, i) => withheld.Contains(i) ? PrayerPrivacy.Placeholder : l)], [.. withheld.Order()]);
        var whole = ServicePlanReader.ReadPlainly(string.Join("\n", lines.Where((_, i) => !withheld.Contains(i))), []);
        var named = whole.Name != "Order of service" ? whole.Name : null;
        string? date = whole.Date;
        var hymns = HymnNumbers(library);

        var read = new List<ProgrammeLine>();
        string? section = null;
        Moment? sectionMoment = null;
        int? sectionStart = null;
        int? lastStart = null;
        var seen = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            if (withheld.Contains(i) || lines[i].Length == 0) continue;
            var line = lines[i];
            seen++;
            if (seen == 1 && named is not null && line == named) continue;
            // The title and date lines at the top ("Sunday 27th December 2026", "Ètò Ìsìn - 03/01/2027").
            if (seen <= 3 && StartTime().IsMatch(line) is false && DateOf(line) is { } dated)
            {
                date ??= dated.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                if (Moments.Classify(DateText().Replace(line, "")) is Moment.Other) { named ??= Tidy(DateText().Replace(line, "").Trim(' ', '-', '–', '—', ',', ':')) is { Length: > 0 } t ? t : null; continue; }
            }
            // A Word table's header row ("Time | Item | Led by").
            if (ColumnNames(line)) continue;

            var rest = line;
            int? startsAt = null;
            if (StartTime().Match(rest) is { Success: true } time)
            {
                startsAt = ClockOf(int.Parse(time.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(time.Groups[2].Value, CultureInfo.InvariantCulture), time.Groups[3].Value, lastStart);
                lastStart = startsAt;
                rest = rest[time.Length..].Trim();
            }
            var listed = raw[i].Length > raw[i].TrimStart().Length || Bullet().IsMatch(line);
            rest = Bullet().Replace(rest, "");
            int? minutes = null;
            if (Length().Match(rest) is { Success: true } length)
            {
                minutes = int.Parse(length.Groups[1].Value, CultureInfo.InvariantCulture);
                rest = rest.Remove(length.Index, length.Length).Trim(' ', '-', '–', '—', ',', '(', ')');
            }
            // The passage first, so "– Pastor Ojo, John 1:1-14" still finds the preacher.
            var reference = ScriptureReference.Matches(rest).Select(m => PassageReference.Parse(m.Text)).FirstOrDefault(r => r is not null);
            var referenceText = ScriptureReference.Matches(rest).FirstOrDefault()?.Text;
            string? person = null;
            if (PersonAtEnd().Match(rest) is { Success: true } who)
            {
                person = who.Groups["who"].Value.Trim();
                rest = rest[..who.Index].Trim(' ', '-', '–', '—', ',', ':', '(');
            }
            else if (referenceText is not null && rest.Replace(referenceText, "", StringComparison.Ordinal).TrimEnd(' ', ',', ';', '-', '–', '—', '(', ')') is var without
                && PersonAtEnd().Match(without) is { Success: true } before)
            {
                person = before.Groups["who"].Value.Trim();
                rest = (without[..before.Index] + (Moments.Classify(without[..before.Index]) == Moment.Sermon ? "" : " " + referenceText)).Trim(' ', '-', '–', '—', ',', ':', '(');
            }
            else if (GroupAtEnd().Match(rest) is { Success: true } group && group.Index > 0
                && (Moments.Classify(rest[..group.Index]) is not Moment.Other || Labelled(rest[..group.Index])))
            {
                // "Special Number – Youth Choir", "Praise & Worship – Worship Team": a group leads it; it isn't a song.
                person = Tidy(group.Groups["who"].Value.Trim());
                rest = rest[..group.Index].Trim(' ', '-', '–', '—', ',', ':', '(');
            }
            if (rest.Length == 0) continue;

            // A header: capitals or a trailing colon, with a real list under it.
            var looksLikeHeader = (rest.EndsWith(':') || (rest.Length <= 40 && rest.Any(char.IsLetter) && rest == rest.ToUpperInvariant()))
                && minutes is null && startsAt is null && person is null && !listed;
            var headerMoment = Moments.Classify(rest.TrimEnd(':'));
            // A sung moment with a list under it opens its own part too, with a time or in any case ("10:10 Praise & Worship").
            var sungParent = !listed && Moments.IsSung(headerMoment) && reference is null && !HymnNumber().IsMatch(rest) && IndentedListFollows(raw, lines, i);
            if ((looksLikeHeader && ListFollows(raw, lines, i, library)) || sungParent)
            {
                section = Tidy(rest.TrimEnd(':'));
                sectionMoment = headerMoment;
                sectionStart = startsAt;
                read.Add(new ProgrammeLine(read.Count + 1, sectionMoment ?? Moment.Other, section, line, IsHeader: true, Section: section, Person: person));
                // "SERMON" or "OFFERING:" over its parts is still the moment itself.
                if (headerMoment is not (Moment.Other or Moment.Praise or Moment.Worship or Moment.Hymn or Moment.SpecialItem))
                {
                    read.Add(new ProgrammeLine(read.Count + 1, headerMoment, section, line, Minutes: minutes, StartsAt: startsAt, Person: person, Section: section));
                    sectionStart = null;
                }
                continue;
            }
            if (looksLikeHeader) rest = Tidy(rest.TrimEnd(':'));

            var moment = Moments.Classify(rest);
            if (reference is not null && moment is Moment.Other) moment = Moment.Reading;
            // A header's list ends at a line that isn't in the list (not indented, no bullet) and is a moment of another kind.
            if (section is not null && !listed && moment != Moment.Other && sectionMoment is { } open
                && moment != open && !(Moments.IsSung(moment) && Moments.IsSung(open)))
            {
                section = null;
                sectionMoment = null;
            }
            // A timed line that isn't in the list ends a timed part ("10:30 Bible Reading" after the praise songs).
            if (section is not null && !listed && startsAt is not null && sectionStart is not null)
            {
                section = null;
                sectionMoment = null;
            }
            var detail = LabelAndDetail(rest, moment);
            if (moment == Moment.Sermon && detail is not null)
            {
                if (referenceText is not null) detail = detail.Replace(referenceText, "", StringComparison.Ordinal);
                detail = detail.Trim(' ', '-', '–', '—', ',', ';', ':', '"', '“', '”', '\'', '‘', '’', '(', ')');
                if (detail.Length == 0) detail = null;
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
                // "Candlelight: Silent Night": an unknown label, a known song after it.
                if (asSong is not { Kind: ServicePlanReader.Song, Song: not null } && moment == Moment.Other && LabelSplit().Match(rest) is { Success: true } labelled
                    && ServicePlanReader.ReadPlainly(labelled.Groups[2].Value, library).Rows.FirstOrDefault() is { Kind: ServicePlanReader.Song, Song: not null } afterLabel)
                {
                    asSong = afterLabel;
                    candidate = labelled.Groups[2].Value.Trim();
                }
                var sungSection = sectionMoment is { } s && Moments.IsSung(s);
                // A line that is only a moment's name ("Announcements", "Offering") is that moment, even
                // when the library has a presentation of that name.
                var mayBeSong = moment == Moment.Other || Moments.IsSung(moment) || detail is not null;
                if (mayBeSong && asSong is { Kind: ServicePlanReader.Song } found && (found.Song is not null || found.Ambiguous))
                {
                    song = found.Song;
                    ambiguous = found.Ambiguous;
                    songTitle = found.Song?.Name ?? found.Title;
                }
                else if (Labelled(rest) || (moment is Moment.Praise or Moment.Worship or Moment.Hymn && detail is not null) || (moment == Moment.Other && sungSection))
                {
                    songTitle = asSong is { Kind: ServicePlanReader.Song } labelled2 ? labelled2.Title : candidate;
                }
                if (songTitle is not null && !Moments.IsSung(moment))
                    moment = sectionMoment is { } sung && Moments.IsSung(sung) ? sung : LooksLikeHymn(song) || CarolLabel().IsMatch(rest) ? Moment.Hymn : Moment.Praise;
            }
            if (moment == Moment.Other && sectionMoment is { } inherited && songTitle is null) moment = inherited;
            // The first song under a timed part starts at its time.
            if (section is not null && startsAt is null && sectionStart is { } partStart && !read.Any(r => r.Section == section && !r.IsHeader))
                startsAt = partStart;

            read.Add(new ProgrammeLine(read.Count + 1, moment, rest.Replace('\t', ' '), lines[i], detail ?? songTitle, minutes, startsAt, person, reference, hymn, songTitle, song, ambiguous, section));
        }

        // A timed part's length is shared by the rows under it.
        foreach (var part in read.Where(r => r.IsHeader).ToList())
        {
            var under = read.Where(r => !r.IsHeader && r.Section == part.Section && r.Number > part.Number && r.Minutes is null).ToList();
            if (read.Any(r => !r.IsHeader && r.Raw == part.Raw) || under.Count == 0 || MinutesOfHeader(read, part) is not { } total) continue;
            foreach (var row in under) read[row.Number - 1] = row with { Minutes = Math.Max(1, total / under.Count) };
        }

        // Start times give lengths, as in the Assistant's reader: a line lasts until the next line with a time (over midnight too).
        for (var i = 0; i < read.Count; i++)
        {
            if (read[i].Minutes is not null || read[i].IsHeader || read[i].StartsAt is not { } from) continue;
            if (read.Skip(i + 1).FirstOrDefault(r => r.StartsAt is not null && !r.IsHeader)?.StartsAt is { } until)
            {
                if (until <= from) until += 24 * 60;
                if (until - from <= 180) read[i] = read[i] with { Minutes = until - from };
            }
        }
        var warning = safe.Warning;
        return new Programme(named, date, GiveNames(read, ReadNames(names)), warning) { Withheld = [.. withheld.Select(i => lines[i])], SafeText = string.Join("\n", safe.Lines) };
    }

    // The header's own length: written on it, or from its time to the next time after its rows.
    private static int? MinutesOfHeader(List<ProgrammeLine> read, ProgrammeLine part)
    {
        var header = part.Raw;
        var length = Length().Match(header);
        if (length.Success) return int.Parse(length.Groups[1].Value, CultureInfo.InvariantCulture);
        var first = read.FirstOrDefault(r => !r.IsHeader && r.Section == part.Section && r.Number > part.Number);
        if (first?.StartsAt is not { } from) return null;
        if (read.FirstOrDefault(r => r.Number > first.Number && !r.IsHeader && r.Section != part.Section && r.StartsAt is not null)?.StartsAt is not { } until) return null;
        if (until <= from) until += 24 * 60;
        return until - from <= 180 ? until - from : null;
    }

    /// <summary>
    /// A clock time read from the programme, in minutes after midnight. With am/pm it is as
    /// written. Without, 12 is noon, and a time that would go backwards from the line before is
    /// the afternoon or evening ("7:45" then "8:00" is 19:45 then 20:00); the first time of a
    /// programme at 1 to 6 o'clock is the afternoon (no church meets at 3 am).
    /// </summary>
    public static int ClockOf(int hour, int minute, string ampm, int? previous)
    {
        if (ampm.Length > 0) return (hour % 12 + (ampm.StartsWith('p') || ampm.StartsWith('P') ? 12 : 0)) * 60 + minute;
        var at = (hour % 24) * 60 + minute;
        if (previous is { } before)
        {
            if (at < before && hour < 12 && at + 12 * 60 >= before) return at + 12 * 60;
            return at;
        }
        return hour is >= 1 and <= 6 ? at + 12 * 60 : at;
    }

    /// <summary>A date written in the programme: "27 December 2026", "Sunday 27th December 2026", "27/12/2026", "03/01/2027" (day first, as in the UK).</summary>
    public static DateOnly? DateOf(string line)
    {
        var match = DateText().Match(line);
        if (!match.Success) return null;
        var text = Ordinal().Replace(match.Value, "$1").Replace(",", "", StringComparison.Ordinal).Trim();
        string[] formats = ["d/M/yyyy", "d/M/yy", "d-M-yyyy", "d-M-yy", "d.M.yyyy", "d MMMM yyyy", "d MMM yyyy", "MMMM d yyyy", "MMM d yyyy", "yyyy-MM-dd",
            "dddd d MMMM yyyy", "ddd d MMMM yyyy", "dddd d MMM yyyy"];
        return DateOnly.TryParseExact(Spaces().Replace(text, " "), formats, CultureInfo.GetCultureInfo("en-GB"), DateTimeStyles.AllowWhiteSpaces, out var day) ? day : null;
    }

    // A Word table pasted as text: "7:00 pm<TAB>Welcome<TAB>Elder Tunde" → "7:00 pm Welcome – Elder Tunde".
    private static string Cells(string line)
    {
        if (!line.Contains('\t', StringComparison.Ordinal) && !WideGap().IsMatch(line.Trim())) return line;
        var indent = line[..(line.Length - line.TrimStart().Length)];
        var cells = WideGap().Split(line.Replace('\t', '\u0001').Trim()).SelectMany(c => c.Split('\u0001')).Select(c => c.Trim()).Where(c => c.Length > 0).ToList();
        if (cells.Count <= 1) return indent + string.Join(" ", cells);
        var time = StartTime().IsMatch(cells[0]) && StartTime().Match(cells[0]).Length >= cells[0].Length - 1 ? cells[0] : null;
        var rest = time is null ? cells : cells.Skip(1).ToList();
        var text = rest.Count >= 2 ? $"{string.Join(" ", rest.Take(rest.Count - 1))} – {rest[^1]}" : string.Join(" ", rest);
        return indent + (time is null ? text : $"{time} {text}");
    }

    private static bool ColumnNames(string line)
    {
        var words = Moments.Plain(line).Split([' ', '–', '-', '|'], StringSplitOptions.RemoveEmptyEntries);
        string[] names = ["time", "item", "items", "led", "by", "leader", "leaders", "minister", "ministering", "programme", "program", "activity", "who", "what", "when", "duration", "order", "person", "responsible"];
        return words.Length >= 2 && words.All(w => names.Contains(w));
    }

    // A prayer list ends at a moment that isn't one of its items: not bulleted or indented, and with a time, or short ("Benediction").
    private static bool EndsPrayerList(string raw, string line)
    {
        if (raw.Length > raw.TrimStart().Length || Bullet().IsMatch(line)) return false;
        if (StartTime().IsMatch(line)) return true;
        if (Moments.Classify(line) is Moment.Prayer or Moment.Other) return false;
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length <= 3 && !line.Contains(',', StringComparison.Ordinal) && !line.Contains(" - ", StringComparison.Ordinal) && !line.Contains(" – ", StringComparison.Ordinal)
            && !Regex.IsMatch(line, @"\b(?:" + Honorifics + @")\b\.?", RegexOptions.CultureInvariant);
    }

    // A prayer that is a part of the service: it has a time, or prays for the church, the nation, the sick….
    private static bool IsServicePrayer(string raw, string line) =>
        raw.Length == raw.TrimStart().Length && !Bullet().IsMatch(line) && (StartTime().IsMatch(line) || ServicePrayer().IsMatch(line));

    // The list under a sung line is indented or bulleted (two lines or more, or one bullet).
    private static bool IndentedListFollows(List<string> raw, List<string> lines, int i)
    {
        var at = lines.FindIndex(i + 1, l => l.Length > 0);
        return at >= 0 && (raw[at].Length > raw[at].TrimStart().Length || Bullet().IsMatch(lines[at]));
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
        // Unmarked lines are a list only when two songs or hymns follow ("SERMON" then one hymn is two moments).
        var after = lines.FindIndex(at + 1, l => l.Length > 0);
        return after >= 0 && Songish(lines[at], library) && Songish(lines[after], library);
    }

    private static bool Songish(string line, IReadOnlyList<Presentation> library)
    {
        if (HymnNumber().IsMatch(line)) return true;
        var row = ServicePlanReader.ReadPlainly(line, library).Rows.FirstOrDefault();
        return row is { Kind: ServicePlanReader.Song, Song: not null };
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

    [GeneratedRegex(@"^(song|hymn|worship song|praise song|closing song|opening song|orin|carol|anthem|chorus)\s*[:\-–—]\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SongLabel();

    [GeneratedRegex(@"^([\p{L} ]{2,30}?)\s*[:\-–—]\s*(.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex NameLine();

    [GeneratedRegex(@"^\W*praises?\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PraiseLabel();

    [GeneratedRegex(@"^\W*(?:opening\s+|closing\s+)?prayers?\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PrayerLabel();

    [GeneratedRegex(@"^(?:carol|anthem)\s*[:\-–—]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CarolLabel();

    [GeneratedRegex(@"\s*[-–—,(]\s*(?<who>(?:the\s+)?(?:[\p{L}'’]+\s+){0,2}(?:choir|team|band|youth|children|school|fellowship|congregation|ushers|elders|singers|group|department|league|brigade|chorale|ensemble|everyone|all))\s*\)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GroupAtEnd();

    [GeneratedRegex(@"\bpray(?:ers?|ing)?\s+for\s+(?:the\s+|our\s+)?(?:church|nations?|sick|children|youth|leaders|world|famil(?:y|ies)|government|country|land|ministers|workers|mothers|fathers|women|men|service|week|year|new\s+year|pastors?|congregation|community|peace|city|town)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ServicePrayer();

    [GeneratedRegex(@"(?:(?:mon|tues|wednes|thurs|fri|satur|sun)day,?\s+)?(?:\b\d{1,2}[/.\-]\d{1,2}[/.\-]\d{2,4}\b|\b\d{4}-\d{2}-\d{2}\b|\b\d{1,2}(?:st|nd|rd|th)?\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*,?\s+\d{4}\b|\b(?:jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\s+\d{1,2}(?:st|nd|rd|th)?,?\s+\d{4}\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DateText();

    [GeneratedRegex(@"(\d{1,2})(?:st|nd|rd|th)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Ordinal();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\s{3,}", RegexOptions.CultureInvariant)]
    private static partial Regex WideGap();
}
