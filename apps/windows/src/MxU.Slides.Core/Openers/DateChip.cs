using System.Globalization;
using System.Text.RegularExpressions;

namespace MxU.Slides.Core.Openers;

/// <summary>
/// The little calendar block on an event card or an announcement: a small line on top
/// (<paramref name="Top"/>: "SAT"), a big one (<paramref name="Big"/>: "9"), and a small one
/// under it (<paramref name="Bottom"/>: "JAN"). Either small line may be empty.
/// </summary>
public sealed record DateChip(string Top, string Big, string Bottom)
{
    /// <summary>A chip for a known date: weekday, day, month.</summary>
    public static DateChip For(DateOnly date) => new(
        date.ToString("ddd", CultureInfo.InvariantCulture).ToUpperInvariant(),
        date.Day.ToString(CultureInfo.InvariantCulture),
        date.ToString("MMM", CultureInfo.InvariantCulture).ToUpperInvariant());

    private static readonly string[] Months = ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];
    private static readonly string[] Days = ["mon", "tue", "wed", "thu", "fri", "sat", "sun"];

    /// <summary>A word written as a name: "January" or "JANUARY", never "january" (so "10 may come" or "2 junior leaders" isn't a date).</summary>
    private static string Named(params string[] words) =>
        "(?:" + string.Join("|", words.Select(w => char.ToUpperInvariant(w[0]) + w[1..]).Concat(words.Select(w => w.ToUpperInvariant()))) + ")";

    /// <summary>Whole month names and their usual short forms only: "Mar" or "March", never "Mark" or "married".</summary>
    private static readonly string Month = Named("january", "jan", "february", "feb", "march", "mar", "april", "apr", "may", "june", "jun",
        "july", "jul", "august", "aug", "september", "sept", "sep", "october", "oct", "november", "nov", "december", "dec") + @"\.?";

    private static readonly string Weekday = Named("monday", "mon", "tuesday", "tues", "tue", "wednesday", "wed", "thursday", "thurs", "thur", "thu",
        "friday", "fri", "saturday", "sat", "sunday", "sun") + "s?";

    // The weekday counts only when it's written right before its date or time ("Saturday 9 January",
    // "Friday at 7 pm"), so "Sunday School ... Saturday 9 January" is a Saturday.
    private static readonly Regex DayMonth = new($@"(?:\b(?<weekday>{Weekday}),?\s+(?:the\s+)?)?\b(?<day>\d{{1,2}})(?:st|nd|rd|th)?\s+(?:of\s+)?(?<month>{Month})(?![\w])",
        RegexOptions.CultureInvariant);

    // "Mark 4:35" isn't a date, and nor is "March 4:35": a number followed by ":" or "." and a digit is a verse.
    private static readonly Regex MonthDay = new($@"(?:\b(?<weekday>{Weekday}),?\s+)?\b(?<month>{Month})\s+(?<day>\d{{1,2}})(?:st|nd|rd|th)?\b(?![:.]\d)",
        RegexOptions.CultureInvariant);

    private static readonly Regex Clock = new($@"\b(?<weekday>{Weekday})\s+(?:(?:at|from|evening|morning|afternoon|night|nights|evenings)\s+){{0,2}}(?<hour>\d{{1,2}})(?:[:.](?<minute>\d{{2}}))?\s*(?<half>am|pm|AM|PM)\b",
        RegexOptions.CultureInvariant);

    /// <summary>
    /// Finds a date in an announcement's words, for a chip chosen automatically: "Saturday 9
    /// January", "Jan 9th", "Friday at 7 pm". A day and month makes "SAT / 9 / JAN" (the weekday
    /// only if it's written just before them); a weekday and a time makes "FRI / 7 / PM". Months
    /// and days must be written as names ("March", "Mar", not "march" or "Mark"), and a chapter
    /// and verse is never a date. Null when there's no date worth a chip (a time on its own isn't one).
    /// </summary>
    public static DateChip? Find(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        foreach (var match in new[] { DayMonth.Match(text), MonthDay.Match(text) })
        {
            if (!match.Success || !int.TryParse(match.Groups["day"].Value, CultureInfo.InvariantCulture, out var number) || number is < 1 or > 31) continue;
            var month = Months.First(m => match.Groups["month"].Value.StartsWith(m, StringComparison.OrdinalIgnoreCase)).ToUpperInvariant();
            return new DateChip(DayOf(match), number.ToString(CultureInfo.InvariantCulture), month);
        }
        if (Clock.Match(text) is { Success: true } time && int.TryParse(time.Groups["hour"].Value, CultureInfo.InvariantCulture, out var hour) && hour is >= 1 and <= 12)
            return new DateChip(DayOf(time), time.Groups["hour"].Value + (time.Groups["minute"].Success && time.Groups["minute"].Value != "00" ? ":" + time.Groups["minute"].Value : ""),
                time.Groups["half"].Value.ToUpperInvariant());
        return null;
    }

    private static string DayOf(Match match) => match.Groups["weekday"] is { Success: true } weekday
        ? Days.First(d => weekday.Value.StartsWith(d, StringComparison.OrdinalIgnoreCase)).ToUpperInvariant()
        : "";

    /// <summary>
    /// A day typed the way people write it ("24 Dec", "Thursday 24th December 2026", "24/12/2026",
    /// "2026-12-24"), in <paramref name="culture"/> or in English. A day with no year is the next
    /// one to come (<paramref name="today"/> counts). Null when it isn't a day.
    /// </summary>
    public static DateOnly? ParseDay(string text, DateOnly today, CultureInfo? culture = null)
    {
        text = Regex.Replace(text.Trim(), @"(?<=\d)(st|nd|rd|th)\b", "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"^(mon|tue|wed|thu|fri|sat|sun)[a-z]*,?\s+", "", RegexOptions.IgnoreCase);
        if (text.Length == 0) return null;
        CultureInfo[] cultures = culture is null ? [CultureInfo.InvariantCulture] : [culture, CultureInfo.InvariantCulture];
        string[] withYear = ["d MMMM yyyy", "d MMM yyyy", "d/M/yyyy", "d/M/yy", "d-M-yyyy", "yyyy-M-d", "MMMM d yyyy", "MMM d yyyy", "MMMM d, yyyy", "MMM d, yyyy"];
        string[] noYear = ["d MMMM", "d MMM", "d/M", "MMMM d", "MMM d"];
        foreach (var c in cultures)
            if (DateTime.TryParseExact(text, withYear, c, DateTimeStyles.AllowWhiteSpaces, out var full)) return DateOnly.FromDateTime(full);
        foreach (var c in cultures)
            // Read against a leap year, so "29 Feb" is a day too.
            if (DateTime.TryParseExact(text + " 2000", [.. noYear.Select(f => f + " yyyy")], c, DateTimeStyles.AllowWhiteSpaces, out var day))
            {
                var (month, date) = (day.Month, day.Day);
                for (var year = today.Year; year <= today.Year + 8; year++)
                    if (date <= DateTime.DaysInMonth(year, month) && new DateOnly(year, month, date) >= today) return new DateOnly(year, month, date);
            }
        return null;
    }
}
