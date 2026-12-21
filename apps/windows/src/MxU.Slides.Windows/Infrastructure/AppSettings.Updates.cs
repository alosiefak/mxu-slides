namespace MxU.Slides.Windows.Infrastructure;

// Phase 21, updates from inside the app: this PC's own choices (settings.json), never the library's.
public sealed partial class AppSettings
{
    /// <summary>Look for a new version 30 seconds after starting and every 6 hours (it only ever shows the bar).</summary>
    public bool UpdateCheckAutomatically { get; set; } = true;

    /// <summary>
    /// Another releases list to check instead of the fork's on GitHub (a test's fake feed); null
    /// for GitHub. The MXU_SLIDES_UPDATE_FEED variable wins over it (Core/Updates/ReleaseFeed.cs, UpdateSource).
    /// </summary>
    public string? UpdateFeed { get; set; }
}
