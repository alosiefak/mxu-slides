namespace MxU.Slides.Windows.Infrastructure;

// Phase 22, Follow the sermon: this PC's choices. Nothing here is in the library, so a Mac sees nothing new.
public sealed partial class AppSettings
{
    /// <summary>
    /// Experimental: a point heard with a strong match goes to the screens by itself (never two
    /// within 20 seconds, never over a video, song or scripture). Off unless switched on.
    /// </summary>
    public bool FollowAutoShow { get; set; }

    /// <summary>Point cards made by Follow the sermon as a lower third (for the switcher's key feed) rather than full screen.</summary>
    public bool QuoteLowerThird { get; set; }

    /// <summary>Point cards with no motion.</summary>
    public bool QuoteStill { get; set; }

    /// <summary>The preacher's name for the small line beneath a point card ("Pastor Ade Bello"); null = none.</summary>
    public string? SermonPreacher { get; set; }

    /// <summary>Make Slides makes points and quotes as Quote cards (off: the theme's own designs, as before).</summary>
    public bool MakeSlidesQuoteLook { get; set; }
}
