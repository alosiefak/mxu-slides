using System.Globalization;
using System.Text.Json.Serialization;

namespace MxU.Slides.Core.Countdown;

/// <summary>Where a countdown film is against its deadline.</summary>
public enum CountdownPhase
{
    /// <summary>Too early: the film hasn't begun.</summary>
    Waiting,

    /// <summary>The film is running down to zero.</summary>
    Playing,

    /// <summary>Zero has come and the film's ending is playing (2027).</summary>
    AfterZero,

    /// <summary>The film is over; its last frame stays up.</summary>
    Finished,
}

/// <summary>
/// One reading of the clock. <see cref="SecondsLeft"/> is never negative; <see cref="SinceZero"/> takes over at zero.
/// <see cref="Position"/> is where the film should be, and <see cref="UntilStart"/> how long until it begins.
/// </summary>
public readonly record struct CountdownMoment(CountdownPhase Phase, double SecondsLeft, double SinceZero, double Position, double UntilStart);

/// <summary>
/// A film that must reach zero at an exact time: which film, when zero is (a wall time in a named
/// time zone, so summer time and a PC set to another zone can't shift it), and how far into the
/// film its own zero comes. Kept in this PC's settings, never in a shared document. Windows only.
/// </summary>
public sealed record CountdownPlan(string? MediaId = null, DateTime? LandsOn = null, double ZeroAt = CountdownPlan.DefaultZeroAt, bool Armed = false, string Zone = CountdownPlan.London)
{
    public const string London = "Europe/London";
    public const double DefaultZeroAt = 300;

    /// <summary>The wall time zero comes at; midnight at the start of 2027 until it's changed.</summary>
    [JsonIgnore]
    public DateTime Lands => LandsOn ?? new DateTime(2027, 1, 1, 0, 0, 0);

    /// <summary>Zero as a moment. A wall time the clocks skip in spring counts from the hour they jump to.</summary>
    [JsonIgnore]
    public DateTimeOffset Deadline
    {
        get
        {
            var zone = ZoneInfo;
            var wall = DateTime.SpecifyKind(Lands, DateTimeKind.Unspecified);
            if (zone.IsInvalidTime(wall)) wall = wall.AddHours(1);
            return new DateTimeOffset(wall, zone.GetUtcOffset(wall));
        }
    }

    [JsonIgnore]
    public TimeZoneInfo ZoneInfo => TimeZoneInfo.TryFindSystemTimeZoneById(Zone, out var found) ? found : TimeZoneInfo.Local;

    /// <summary>Zero is the first moment of a year, so the year is what's revealed.</summary>
    [JsonIgnore]
    public bool IsNewYear => Lands is { Month: 1, Day: 1 } && Lands.TimeOfDay == TimeSpan.Zero;

    /// <summary>Where the film should be at <paramref name="now"/>.</summary>
    public CountdownMoment At(DateTimeOffset now, double? filmLength) => At((Deadline - now).TotalSeconds, ZeroAt, filmLength);

    /// <summary>The same from the seconds left (below zero once it has passed).</summary>
    public static CountdownMoment At(double left, double zeroAt, double? filmLength)
    {
        var length = filmLength is { } known && known > 0 ? known : zeroAt + 20;
        var position = zeroAt - left;
        var phase = position < 0 ? CountdownPhase.Waiting
            : left > 0 && position < length ? CountdownPhase.Playing
            : position < length ? CountdownPhase.AfterZero
            : CountdownPhase.Finished;
        // A film shorter than its own zero has run out early: the time still has to be counted.
        if (phase == CountdownPhase.Finished && left > 0) phase = CountdownPhase.Playing;
        return new CountdownMoment(phase, Math.Max(0, left), Math.Max(0, -left), Math.Clamp(position, 0, length), Math.Max(0, -position));
    }
}

/// <summary>The words the countdown shows when the app draws it itself.</summary>
public static class CountdownText
{
    /// <summary>"4:13", "0:11", then a bare "10" to "1". Zero shows as "0:00".</summary>
    public static string Clock(double secondsLeft)
    {
        var whole = (int)Math.Ceiling(Math.Max(0, secondsLeft) - 1e-6);
        if (whole is > 0 and <= 10) return whole.ToString(CultureInfo.InvariantCulture);
        return whole >= 3600
            ? string.Create(CultureInfo.InvariantCulture, $"{whole / 3600}:{whole / 60 % 60:00}:{whole % 60:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{whole / 60}:{whole % 60:00}");
    }

    /// <summary>A wait in words: "3 days 4 hours", "2 hours 5 minutes", "4 minutes 10 seconds".</summary>
    public static string Wait(double seconds)
    {
        var whole = (long)Math.Ceiling(Math.Max(0, seconds) - 1e-6);
        static string Of(long n, string unit) => $"{n} {unit}{(n == 1 ? "" : "s")}";
        var (first, second) = whole switch
        {
            >= 86400 => (Of(whole / 86400, "day"), whole / 3600 % 24 is > 0 and var h ? Of(h, "hour") : null),
            >= 3600 => (Of(whole / 3600, "hour"), whole / 60 % 60 is > 0 and var m ? Of(m, "minute") : null),
            >= 60 => (Of(whole / 60, "minute"), whole % 60 is > 0 and var s ? Of(s, "second") : null),
            _ => (Of(whole, "second"), null),
        };
        return second is null ? first : $"{first} {second}";
    }

    /// <summary>A wall time as a volunteer reads it: "11:55:00 PM".</summary>
    public static string Wall(DateTimeOffset at, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(at, zone).ToString("h:mm:ss tt", CultureInfo.InvariantCulture);
}
