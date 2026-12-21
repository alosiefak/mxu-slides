namespace MxU.Slides.Assistant.Following;

/// <summary>What is on the screens at the moment a point is heard, as far as auto-show cares.</summary>
public enum LiveNow { Nothing, Slides, Video, Song, Scripture }

/// <summary>
/// Phase 22, <b>Auto-show when sure</b> (experimental, off unless switched on). Even when it is on,
/// a heard point goes to the screens by itself only when every guard agrees:
/// <list type="bullet">
/// <item>the match is strong (the point's own words, not just "point two");</item>
/// <item>nothing was auto-shown in the last 20 seconds;</item>
/// <item>no video, song or scripture is on the screens: the point waits in Next up and the operator decides.</item>
/// </list>
/// Pure: the app supplies the time and what is live.
/// </summary>
public static class AutoShow
{
    /// <summary>The least time between two points shown by themselves.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(20);

    /// <summary>Whether to show the point now, and if not, why (for the log and the strip), or null when auto-show is off.</summary>
    public static (bool Show, string? Why) Decide(bool switchedOn, PointHeard heard, DateTimeOffset now, DateTimeOffset? lastShownByItself, LiveNow live)
    {
        if (!switchedOn) return (false, null);
        if (!heard.Strong) return (false, "not sure enough to show it by itself");
        if (lastShownByItself is { } last && now - last < Gap) return (false, "a point was shown by itself less than 20 seconds ago");
        return live switch
        {
            LiveNow.Video => (false, "a video is on the screens"),
            LiveNow.Song => (false, "a song is on the screens"),
            LiveNow.Scripture => (false, "scripture is on the screens"),
            _ => (true, null),
        };
    }
}
