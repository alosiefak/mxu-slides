using MxU.Slides.Core.Model;

namespace MxU.Slides.Core.Scene;

/// <summary>
/// What a video fired straight from the Media bin (or a service's media row) does when it ends.
/// <para>
/// A video that plays once sits on the Foreground Videos layer, above the background. Left alone it
/// stops on its last frame, and an opener's last frame is black: it then hides the background the
/// operator puts up next, until someone thinks to clear Foreground Videos (seen on the church TV,
/// 2026-12-04). So such a video fades away over its last second instead, the "fade to clear" ending
/// a video slide can already be given (Animation/MediaLooks.cs), and what is under it shows again.
/// </para>
/// Windows-only, and only for the cue that goes live: nothing is written to the media item or to
/// any document, so a Mac sharing the library sees no difference. A video slide keeps the ending
/// chosen for it in the slide editor.
/// </summary>
public static class FiredVideoEnding
{
    /// <summary>
    /// <paramref name="cue"/> (as <see cref="MediaCueRouting.Dropped"/> made it for <paramref name="item"/>),
    /// given the fade-to-clear ending when it is a video that plays once on Foreground Videos and has
    /// no ending of its own. A looping video never ends, and pictures and background loops are untouched.
    /// </summary>
    public static CueMedia Applied(CueMedia cue, MediaItem item)
    {
        if (item.MediaKind == MediaKind.Video && cue.Layer == CueMediaLayer.Videos && cue.Loops == false && cue.EndFade is null)
            cue.EndFade = MediaEndFade.Clear;
        return cue;
    }
}
