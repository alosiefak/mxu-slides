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

    private static readonly Regex DayMonth = new(@"\b(\d{1,2})(?:st|nd|rd|th)?\s+(?:of\s+)?(jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex MonthDay = new(@"\b(jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\.?\s+(\d{1,2})(?:st|nd|rd|th)?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Weekday = new(@"\b(mon|tue|tues|wed|thu|thur|thurs|fri|sat|sun)(?:day|nesday|sday|urday|rsday)?s?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Clock = new(@"\b(\d{1,2})(?:[:.](\d{2}))?\s*(am|pm)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Finds a date in an announcement's words, for a chip chosen automatically: "Saturday 9
    /// January", "Jan 9th", "Friday at 7 pm". A day and month makes "SAT / 9 / JAN" (the weekday
    /// only if it's written); a weekday and a time makes "FRI / 7 / PM". Null when there's no date
    /// worth a chip (a time on its own isn't one).
    /// </summary>
    public static DateChip? Find(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var weekday = Weekday.Match(text);
        var top = weekday.Success ? Days.First(d => weekday.Groups[1].Value.StartsWith(d, StringComparison.OrdinalIgnoreCase)).ToUpperInvariant() : "";
        string? day = null, month = null;
        if (DayMonth.Match(text) is { Success: true } dm) (day, month) = (dm.Groups[1].Value, dm.Groups[2].Value);
        else if (MonthDay.Match(text) is { Success: true } md) (day, month) = (md.Groups[2].Value, md.Groups[1].Value);
        if (day is not null && month is not null && int.TryParse(day, CultureInfo.InvariantCulture, out var number) && number is >= 1 and <= 31)
        {
            var name = Months.First(m => month.StartsWith(m, StringComparison.OrdinalIgnoreCase)).ToUpperInvariant();
            return new DateChip(top, number.ToString(CultureInfo.InvariantCulture), name);
        }
        if (top.Length > 0 && Clock.Match(text) is { Success: true } time)
            return new DateChip(top, time.Groups[1].Value + (time.Groups[2].Success && time.Groups[2].Value != "00" ? ":" + time.Groups[2].Value : ""),
                time.Groups[3].Value.ToUpperInvariant());
        return null;
    }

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
