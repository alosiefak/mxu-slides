using MxU.Slides.Core.Flowing;

namespace MxU.Slides.Windows.Infrastructure;

// Phase 29: flowing lyrics (Core/Flowing). Per PC: the Mac shows the same songs as ordinary slides.
public sealed partial class AppSettings
{
    /// <summary>How songs are shown on the church screens; null = as slides, the way they were designed.</summary>
    public LyricsFlowSettings? LyricsFlow { get; set; }

    /// <summary>Songs that are shown their own way, by presentation id.</summary>
    public Dictionary<string, LyricsStyle> LyricsFlowSongs { get; set; } = [];
}
