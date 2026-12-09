using System.Text;
using System.Text.RegularExpressions;
using MxU.Slides.Core.Model;

namespace MxU.Slides.Core.Library;

/// <summary>
/// How an imported video should play when nobody has said: as a looping background behind the
/// words, or once, in front, like a countdown or a mini-movie. (Windows only: the Mac imports
/// every video to play once in front. Churches import far more backgrounds than films, so the
/// Windows app keeps "looping background" as the starting point and picks out the rest.)
/// <list type="number">
/// <item>The <b>file's name</b> is read first, then its folder's, then the folder above. The
/// nearest one that says something decides. "Countdown", "mini-movie", "intro", "bumper",
/// "testimony" and the like mean play once. "Loop", "background" and "longplay" mean a
/// background. When a name says both, the background word is believed ("Announcement Loop",
/// "Film Grain Background"), except for a countdown: "Countdown Loop" plays once, because a
/// looping countdown would start again at zero.</item>
/// <item>If no name says anything, a video <b>you can hear</b> plays once. Backgrounds are made
/// silent, while films, countdowns and testimonies are meant to be heard. (A sound track that
/// is only silence doesn't count: the probe listens, see <see cref="MediaProbe.SoundIsHeard"/>.)</item>
/// <item>Otherwise it's a looping background, as before.</item>
/// </list>
/// Light filmed on black (light leaks, flares, film burns, sparkles, anything called an
/// "overlay") also gets <b>Screen</b> blending, so its black disappears and only its light shows.
/// Transitions, film burns and flares play once; overlays loop in front of the background, under
/// the words, and stay up from slide to slide until they are replaced or cleared
/// (<c>ShowState.SweepsOnSlideFire</c>). Grids, gradients and paper textures count as backgrounds.
/// The operator can always change it afterwards (right-click › Switch to Foreground / Loop).
/// </summary>
public static partial class MediaImportSorting
{
    /// <summary>
    /// What was decided, and a few words on why, for the import's notice ("a countdown").
    /// <see cref="Blend"/> is Screen for light filmed on black (a light leak, a flare, particles),
    /// which the app keeps in the item's Windows look (<see cref="MediaLook.Blend"/>).
    /// </summary>
    public sealed record Sorting(MediaClassification Classification, bool Loops, string? Reason, MediaLookBlend Blend = MediaLookBlend.Normal)
    {
        public bool PlaysOnce => !Loops;
    }

    public static readonly Sorting Background = new(MediaClassification.Background, true, null);

    /// <summary>
    /// Light filmed on black, meant to add its light to what's under it (Screen blend). Without a
    /// play-once word it loops in front of the background, under the words.
    /// </summary>
    private static readonly string[] LightWords =
    [
        "light leak", "light leaks", "lightleak", "lightleaks", "leak", "leaks", "overlay", "overlays",
        "sparkle", "sparkles", "glitter", "lens flare", "lens flares", "flare", "flares", "film burn", "film burns", "filmburn", "filmburns", "burn", "burns",
    ];

    /// <summary>Words, or runs of words, that mean "plays once", with the reason shown for each.</summary>
    private static readonly (string Words, string Reason)[] PlayOnceWords =
    [
        ("countdown", "a countdown"), ("count down", "a countdown"), ("countdowns", "a countdown"),
        ("minimovie", "a mini-movie"), ("mini movie", "a mini-movie"), ("minimovies", "a mini-movie"), ("mini movies", "a mini-movie"),
        ("movie", "a film"), ("movies", "a film"), ("film", "a film"), ("short film", "a film"), ("trailer", "a film"),
        ("intro", "an intro"), ("bumper", "an intro"), ("opener", "an intro"), ("sermon opener", "an intro"),
        ("illustration", "a film"), ("testimony", "a testimony"), ("testimonies", "a testimony"),
        ("announcement", "an announcement"), ("announcements", "an announcement"), ("promo", "an announcement"),
        ("transition", "a transition"), ("transitions", "a transition"), ("film burn", "a transition"), ("film burns", "a transition"), ("filmburn", "a transition"), ("filmburns", "a transition"),
        ("flare", "a transition"), ("flares", "a transition"),
    ];

    private static readonly string[] BackgroundWords =
    [
        "loop", "loops", "looped", "looping", "background", "backgrounds", "bg", "backdrop", "backdrops",
        "longplay", "long play", "motion background", "motion backgrounds",
        "grid", "gradient", "topographic", "topography", "texture", "textures", "paper", "fabric", "felt",
    ];

    /// <summary>
    /// The sorting for a video file. <paramref name="hasAudio"/> is whether the file can be heard,
    /// from a look inside it (null if nobody looked). Pictures aren't sorted here: they stay as they always were.
    /// </summary>
    public static Sorting ForVideo(string sourcePath, bool? hasAudio)
    {
        foreach (var name in NamesNearestFirst(sourcePath))
        {
            var words = Words(name);
            var light = Find(words, LightWords) is not null;
            var saysBackground = Find(words, BackgroundWords) is not null;
            var reason = Find(words, PlayOnceWords.Select(w => w.Words)) is { } found ? PlayOnceWords.First(w => w.Words == found).Reason : null;
            // "Countdown Loop" still plays once, but "Announcement Loop" and "Film Grain Background"
            // say loop or background, and are believed.
            if (reason is not null && (!saysBackground || reason == "a countdown"))
            {
                // Only a transition (a film burn, a flare) is light on black. A "Sparkle Countdown" is a full picture.
                var screens = light && reason == "a transition";
                return new Sorting(MediaClassification.Foreground, false, reason, screens ? MediaLookBlend.Screen : MediaLookBlend.Normal);
            }
            // "Snowfall overlay BG" is a background: a name that says so is believed before a light word.
            if (saysBackground) return Background;
            if (light) return new Sorting(MediaClassification.Foreground, true, "a light overlay", MediaLookBlend.Screen);
        }
        return hasAudio == true ? new Sorting(MediaClassification.Foreground, false, "it has sound") : Background;
    }

    /// <summary>The file's name (without its extension), its folder's and the folder above's.</summary>
    internal static IEnumerable<string> NamesNearestFirst(string sourcePath)
    {
        yield return Path.GetFileNameWithoutExtension(sourcePath);
        var folder = Path.GetDirectoryName(sourcePath);
        for (var level = 0; level < 2 && !string.IsNullOrEmpty(folder); level++)
        {
            var name = Path.GetFileName(folder);
            if (string.IsNullOrEmpty(name)) yield break; // a drive's root
            yield return name;
            folder = Path.GetDirectoryName(folder);
        }
    }

    /// <summary>
    /// A name as single spaced, lower-case words: "MW_ChristmasGlow-Countdown(HD)" becomes
    /// "mw christmas glow countdown hd". Joined-up capitals are split ("MiniMovie" → "mini movie").
    /// </summary>
    internal static string Words(string name)
    {
        var split = CamelBoundary().Replace(name, " ");
        var text = new StringBuilder(split.Length);
        foreach (var c in split) text.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        return " " + string.Join(' ', text.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)) + " ";
    }

    /// <summary>The first of <paramref name="candidates"/> found as whole words, longest first so "mini movie" beats "movie".</summary>
    private static string? Find(string words, IEnumerable<string> candidates) =>
        candidates.OrderByDescending(c => c.Length).FirstOrDefault(c => words.Contains($" {c} ", StringComparison.Ordinal));

    [GeneratedRegex("(?<=[a-z])(?=[A-Z])|(?<=[A-Za-z])(?=[0-9])|(?<=[0-9])(?=[A-Za-z])")]
    private static partial Regex CamelBoundary();
}
