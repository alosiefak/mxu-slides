using MxU.Slides.Core.Sermon;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;

namespace MxU.Slides.Core.Outputs;

// Phase 23, the stream output (Windows only; the Mac has no twin). One screen goes down one cable
// into an ATEM input. It shows the words over a key colour, and the ATEM's chroma keyer lays them
// over the camera. Full-screen items (announcements, videos) have no key colour in them, so they
// cover the camera by themselves. What the stream shows for each kind of thing depends on simple
// rules with good defaults ("songs as a lower third"), which a volunteer changes by tapping a
// picture card. Everything here is pure: the app hands in what is live, and gets back what each
// screen should do. All of it is saved in this PC's settings.json, never in a shared document.

/// <summary>What kind of thing is live, as far as the stream cares.</summary>
public enum StreamKind { Song, Scripture, Words, Announcement, Video, Photo, Countdown, Quiet }

/// <summary>How the stream shows one kind of thing.</summary>
public enum StreamShape
{
    /// <summary>The words low down over the camera.</summary>
    LowerThird,

    /// <summary>The words at the side over the camera.</summary>
    SideThird,

    /// <summary>Exactly what the church screens show, covering the camera.</summary>
    FullScreen,

    /// <summary>The whole picture made small in the bottom corner, over the camera.</summary>
    Corner,

    /// <summary>Nothing from this item: the camera is clean.</summary>
    CameraOnly,
}

/// <summary>How the church screens (the hall TV) show one kind of thing.</summary>
public enum ChurchShape
{
    /// <summary>As designed: today's behaviour.</summary>
    AsDesigned,

    /// <summary>The words alone on black, without the background.</summary>
    Plain,

    /// <summary>Not on the church screens at all (the background stays).</summary>
    Hidden,
}

/// <summary>Where an item goes: Both (the default, as today), only the church screens, or only the stream.</summary>
public enum StreamAudience { Both, Church, Stream }

/// <summary>
/// The stream's setup on this PC (settings.json): the screen that goes to the ATEM, its style, the
/// rules a volunteer changed from the defaults, the three switches on the Stream strip, and the
/// optional ATEM link. Its key colour is the screen's own key feed (OutputConfiguration.KeyFeed).
/// </summary>
public sealed class StreamSetup
{
    /// <summary>The screen marked as the Stream output (a screen id); null until the wizard has run.</summary>
    public Guid? ScreenId { get; set; }

    /// <summary>The look the stream's lower and side thirds come from (a theme id: Covenant, Anthem…).</summary>
    public string? StyleThemeId { get; set; }

    /// <summary>Only the rules changed from <see cref="StreamRules.Defaults"/>.</summary>
    public Dictionary<StreamKind, StreamShape> Rules { get; set; } = [];

    /// <summary>Only the church rules changed from As designed.</summary>
    public Dictionary<StreamKind, ChurchShape> ChurchRules { get; set; } = [];

    /// <summary>The Stream strip's "Stream graphics": off, the stream shows the camera clean.</summary>
    public bool GraphicsOn { get; set; } = true;

    /// <summary>Let the app put the ATEM's upstream key on and off air ("ATEM follows"). Off unless chosen.</summary>
    public bool AtemFollows { get; set; }

    /// <summary>The ATEM (a Production device id) the app switches.</summary>
    public string? AtemDeviceId { get; set; }

    /// <summary>The ATEM input the laptop's cable goes into (1–4 on an ATEM Mini Pro).</summary>
    public int AtemInput { get; set; } = 2;

    /// <summary>The upstream keyer (1 on an ATEM Mini).</summary>
    public int AtemKeyer { get; set; } = 1;

    public StreamShape Shape(StreamKind content) => StreamRules.Allowed(content, Rules.TryGetValue(content, out var shape) ? shape : StreamRules.Default(content));

    public ChurchShape Church(StreamKind content) => ChurchRules.GetValueOrDefault(content, ChurchShape.AsDesigned);

    /// <summary>Changes one rule; going back to the default leaves no entry.</summary>
    public void SetShape(StreamKind content, StreamShape shape)
    {
        shape = StreamRules.Allowed(content, shape);
        if (shape == StreamRules.Default(content)) Rules.Remove(content);
        else Rules[content] = shape;
    }

    public void SetChurch(StreamKind content, ChurchShape shape)
    {
        if (shape == ChurchShape.AsDesigned) ChurchRules.Remove(content);
        else ChurchRules[content] = shape;
    }
}

/// <summary>The rules: the defaults, the shapes each kind may take, and the words for them.</summary>
public static class StreamRules
{
    public static readonly IReadOnlyList<StreamKind> Contents = Enum.GetValues<StreamKind>();

    /// <summary>
    /// The defaults a church with one camera wants: words low or at the side so the preacher stays
    /// in view, announcements and videos full screen, a small countdown, and a clean camera for prayer.
    /// </summary>
    public static StreamShape Default(StreamKind content) => content switch
    {
        StreamKind.Song => StreamShape.LowerThird,
        StreamKind.Scripture => StreamShape.SideThird,
        StreamKind.Words => StreamShape.LowerThird,
        StreamKind.Countdown => StreamShape.Corner,
        StreamKind.Quiet => StreamShape.CameraOnly,
        _ => StreamShape.FullScreen,
    };

    /// <summary>
    /// The shapes a kind may take. A video or a photo has no words to lay over the camera, so it is
    /// full screen or not at all (a keyed video would be cut full of holes wherever it is blue).
    /// </summary>
    public static IReadOnlyList<StreamShape> Choices(StreamKind content) => content switch
    {
        StreamKind.Video or StreamKind.Photo => [StreamShape.FullScreen, StreamShape.CameraOnly],
        StreamKind.Countdown => [StreamShape.Corner, StreamShape.FullScreen, StreamShape.CameraOnly],
        StreamKind.Quiet => [StreamShape.CameraOnly, StreamShape.FullScreen],
        _ => [StreamShape.LowerThird, StreamShape.SideThird, StreamShape.FullScreen, StreamShape.CameraOnly],
    };

    /// <summary>The shape, or the default when that kind can't take it.</summary>
    public static StreamShape Allowed(StreamKind content, StreamShape shape) => Choices(content).Contains(shape) ? shape : Default(content);

    public static string Name(this StreamKind content) => content switch
    {
        StreamKind.Song => "Songs",
        StreamKind.Scripture => "Bible readings",
        StreamKind.Words => "Names, sermon points and quotes",
        StreamKind.Announcement => "Announcements",
        StreamKind.Video => "Videos",
        StreamKind.Photo => "Photos",
        StreamKind.Countdown => "Countdown",
        _ => "Prayer and blank slides",
    };

    public static string Name(this StreamShape shape) => shape switch
    {
        StreamShape.LowerThird => "At the bottom",
        StreamShape.SideThird => "On the side",
        StreamShape.FullScreen => "Full screen",
        StreamShape.Corner => "Small, in the corner",
        _ => "Camera only",
    };

    public static string Name(this ChurchShape shape) => shape switch
    {
        ChurchShape.Plain => "Words only (plain)",
        ChurchShape.Hidden => "Not on the church screens",
        _ => "As designed",
    };

    public static string Name(this StreamAudience audience) => audience switch
    {
        StreamAudience.Church => "Church",
        StreamAudience.Stream => "Stream",
        _ => "Both",
    };

    /// <summary>The chip's next state: Both → Church → Stream → Both.</summary>
    public static StreamAudience Next(this StreamAudience audience) => audience switch
    {
        StreamAudience.Both => StreamAudience.Church,
        StreamAudience.Church => StreamAudience.Stream,
        _ => StreamAudience.Both,
    };

    /// <summary>The saved word ("church", "stream"); Both is no entry at all.</summary>
    public static string? Raw(this StreamAudience audience) => audience switch
    {
        StreamAudience.Church => "church",
        StreamAudience.Stream => "stream",
        _ => null,
    };

    public static StreamAudience ParseAudience(string? raw) => raw switch
    {
        "church" => StreamAudience.Church,
        "stream" => StreamAudience.Stream,
        _ => StreamAudience.Both,
    };

    // MARK: What a live slide is

    /// <summary>
    /// What kind of thing a slide is, from what it holds: a song's slide is a song; a box linked to a
    /// timer makes a countdown; a "Verse" box (how every Bible passage is made) is scripture; a slide
    /// named for prayer, or with no words and no picture, is quiet; a name, a point, a title or a quote
    /// card is words; anything else in a deck is an announcement, which the stream shows full screen,
    /// exactly as the church sees it (the safe choice for a slide we can't place).
    /// </summary>
    public static StreamKind Classify(Slide slide, Presentation? presentation)
    {
        if (presentation?.PresentationKind == PresentationKind.Song) return StreamKind.Song;
        var texts = slide.Objects.Where(o => o.ObjectKind == SlideObjectKind.Text).ToList();
        if (texts.Any(o => o.TextLink is { Source: TextSourceKind.Timer or TextSourceKind.VideoCountdown })) return StreamKind.Countdown;
        if (texts.Any(o => Is(o.Name, "Verse")) || (slide.ThemeSlideName ?? "").StartsWith("Verse", StringComparison.OrdinalIgnoreCase))
            return StreamKind.Scripture;
        var names = $"{slide.Name} {slide.ThemeSlideName}".ToLowerInvariant();
        if (names.Contains("prayer", StringComparison.Ordinal) || names.Contains("pray ", StringComparison.Ordinal)) return StreamKind.Quiet;
        var hasWords = texts.Any(o => SlideSceneBuilder.HasWords(o.Text) || o.TextLink is not null);
        var hasPicture = slide.Objects.Any(o => o.ObjectKind == SlideObjectKind.Media) || slide.Background is not null;
        if (!hasWords && !hasPicture) return StreamKind.Quiet;
        if (texts.Any(o => Is(o.Name, "Statement") || Is(o.Name, "Name") || Is(o.Name, "Point"))
            || new[] { "point", "quote", "name", "sermon", "title" }.Any(word => names.Contains(word, StringComparison.Ordinal)))
            return StreamKind.Words;
        if (names.Contains("lyric", StringComparison.Ordinal) || texts.Any(o => Is(o.Name, "Lyrics"))) return StreamKind.Song;
        return StreamKind.Announcement;
    }

    /// <summary>
    /// A sermon point or quote made with the Phase 22 Quote look as a lower third (Make Slides, Follow
    /// the sermon): its plate sits across the bottom of the screen, so it is already a lower third.
    /// </summary>
    public static bool IsQuoteLowerThird(Slide? slide) =>
        slide is not null && slide.Name?.StartsWith(QuoteCards.DesignName + ":", StringComparison.Ordinal) == true
        && slide.Objects.Any(o => o.Name == QuoteCards.PlateName && o.Y >= 540);

    private static bool Is(string? name, string wanted) => string.Equals(name?.Trim(), wanted, StringComparison.OrdinalIgnoreCase);

    // MARK: Which design a shape uses

    /// <summary>
    /// The style's design for a lower or side third of this kind: found by its id in a starter look
    /// ("covenant.lyricsLower"), else by its name ("Lyrics (Lower Third)"), else the first design in
    /// its folder. A name strap uses the look's Name + Title plate. Null for other shapes, or a style
    /// with no such design (the stream then shows the slide as designed, still keyed).
    /// </summary>
    public static Slide? Design(Theme? style, StreamKind content, StreamShape shape, Slide? live = null)
    {
        if (style?.Slides is not { Count: > 0 } designs || shape is not (StreamShape.LowerThird or StreamShape.SideThird)) return null;
        var lower = shape == StreamShape.LowerThird;
        var named = live?.Objects.Any(o => Is(o.Name, "Name")) == true;
        (string Id, string Name) wanted = (content, lower) switch
        {
            (StreamKind.Song, true) => ("lyricsLower", "Lyrics (Lower Third)"),
            (StreamKind.Song, false) => ("lyricsSide", "Lyrics (Side Third)"),
            (StreamKind.Scripture, true) => ("verseLower", "Verse + Reference (Lower Third)"),
            (StreamKind.Scripture, false) => ("verseSide", "Verse + Reference (Side Third)"),
            (StreamKind.Words, true) when named => ("name", "Name + Title"),
            (StreamKind.Words, true) => ("pointLower", "Point (Lower Third)"),
            (StreamKind.Words, false) => ("pointSide", "Point (Side Third)"),
            (_, true) => ("lowerDefault", "Lower Third"),
            _ => ("sideDefault", "Side Third"),
        };
        var folder = lower ? "Lower Thirds" : "Side Thirds";
        return designs.FirstOrDefault(d => d.Id.EndsWith("." + wanted.Id, StringComparison.Ordinal))
            ?? designs.FirstOrDefault(d => string.Equals(d.Name, wanted.Name, StringComparison.OrdinalIgnoreCase))
            ?? designs.FirstOrDefault(d => string.Equals(d.Folder, folder, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether a theme can be a stream style: it has a lower-third design for lyrics.</summary>
    public static bool CanStyle(Theme theme) => Design(theme, StreamKind.Song, StreamShape.LowerThird) is not null;
}

/// <summary>The picture cards a volunteer taps: each one sets the rule for songs (the thing that changes most).</summary>
/// <param name="Atem">The ATEM key setting the card expects. All the cards use the same keyer.</param>
public sealed record StreamCard(string Id, string Title, string Detail, StreamShape? Stream, ChurchShape? Church, string Atem)
{
    public static readonly IReadOnlyList<StreamCard> ForStream =
    [
        new("lyrics-bottom", "Lyrics at the bottom", "The words sit low, over the camera.", StreamShape.LowerThird, null, "ATEM: key 1 on air"),
        new("lyrics-side", "Lyrics on the side", "The words sit at the side, so the singers stay in view.", StreamShape.SideThird, null, "ATEM: key 1 on air"),
        new("words-full", "Words full screen", "The stream shows what the church screens show. No camera.", StreamShape.FullScreen, null, "ATEM: key 1 on air (nothing is keyed out)"),
        new("camera-only", "Camera only", "No words on the stream. The camera is clean.", StreamShape.CameraOnly, null, "ATEM: key 1 off air"),
    ];

    public static readonly IReadOnlyList<StreamCard> ForChurch =
    [
        new("church-full", "Full lyrics with background", "The church screens show songs as designed.", null, ChurchShape.AsDesigned, "No change on the ATEM"),
        new("church-plain", "Lyrics only (plain)", "White words on black, without the moving background.", null, ChurchShape.Plain, "No change on the ATEM"),
        new("church-hide", "Hide from church", "Songs stay off the church screens; the background stays up.", null, ChurchShape.Hidden, "No change on the ATEM"),
    ];

    /// <summary>The cards that match the setup now (one for the stream, one for the church).</summary>
    public static (StreamCard Stream, StreamCard Church) Current(StreamSetup setup) =>
        (ForStream.FirstOrDefault(c => c.Stream == setup.Shape(StreamKind.Song)) ?? ForStream[0],
         ForChurch.First(c => c.Church == setup.Church(StreamKind.Song)));

    /// <summary>Taps a card: it changes the songs' rule until another card is tapped.</summary>
    public void Apply(StreamSetup setup)
    {
        if (Stream is { } stream) setup.SetShape(StreamKind.Song, stream);
        if (Church is { } church) setup.SetChurch(StreamKind.Song, church);
    }
}

/// <summary>What is live now, as the stream rules need it. The app fills this in from the show.</summary>
public sealed record StreamNow
{
    /// <summary>The live slide's kind, or null with no slide up.</summary>
    public StreamKind? Slide { get; init; }

    /// <summary>The slide itself, so a name strap can find its plate.</summary>
    public Slide? LiveSlide { get; init; }

    public StreamAudience SlideAudience { get; init; }

    /// <summary>A video or photo fired by itself on a foreground media layer (not a slide's background).</summary>
    public StreamKind? Media { get; init; }

    public LayerKind? MediaLayer { get; init; }
    public StreamAudience MediaAudience { get; init; }

    /// <summary>Every overlay that is up, with where it goes.</summary>
    public IReadOnlyList<(string Id, StreamAudience Audience)> Overlays { get; init; } = [];

    /// <summary>The corner logo is up.</summary>
    public bool LogoUp { get; init; }
}

/// <summary>What one screen (or every church screen) does to the program now.</summary>
public sealed record ScreenTreatment
{
    public static readonly ScreenTreatment AsToday = new();

    /// <summary>The stream: the look its slide goes through (a lower- or side-third design); null for as designed.</summary>
    public SlideThemeLook? Look { get; init; }

    /// <summary>The stream: everything passes through opaque, backgrounds and media included.</summary>
    public bool FullScreen { get; init; }

    /// <summary>The stream: the whole picture made small in the bottom-right corner, over the key colour.</summary>
    public bool Corner { get; init; }

    /// <summary>The stream: nothing at all, just the key colour (Stream graphics off).</summary>
    public bool Clean { get; init; }

    /// <summary>The Slide layer is hidden on this screen.</summary>
    public bool HideSlide { get; init; }

    /// <summary>The church: the words over black, without backgrounds (a key feed over black, in effect).</summary>
    public bool Plain { get; init; }

    /// <summary>Items whose ids start with one of these are taken out (overlays, the corner logo).</summary>
    public IReadOnlyList<string> HiddenPrefixes { get; init; } = [];

    /// <summary>Media layers hidden on this screen (media meant for the other screens).</summary>
    public IReadOnlyList<LayerKind> HiddenLayers { get; init; } = [];
}

/// <summary>The stream's and the church's treatments at one moment, and what the ATEM should do.</summary>
/// <param name="Content">What the stream is showing a rule for (null when nothing is live for it).</param>
/// <param name="ShowsSomething">The stream draws something over the camera: the ATEM's key belongs on air.</param>
public sealed record StreamPlan(ScreenTreatment Stream, ScreenTreatment Church, StreamKind? Content, StreamShape Shape, bool ShowsSomething);

/// <summary>Works out the plan from what is live and the rules.</summary>
public static class StreamPlanner
{
    /// <summary>The id prefix of the corner logo's pieces (MainViewModel.CornerLogo names each "corner-logo-N").</summary>
    public const string LogoPrefix = "overlay-corner-logo-";

    public static string OverlayPrefix(string overlayId) => $"overlay-{overlayId}-";

    public static StreamPlan Plan(StreamNow now, StreamSetup setup, Theme? style)
    {
        // What the stream has a rule for: media fired by itself sits over the slide, so it wins.
        var media = now.Media is { } m && now.MediaAudience != StreamAudience.Church ? m : (StreamKind?)null;
        var slide = now.Slide is { } s && now.SlideAudience != StreamAudience.Church ? s : (StreamKind?)null;
        var content = media ?? slide;
        var shape = content is { } c ? setup.Shape(c) : StreamShape.CameraOnly;

        var streamHides = now.Overlays.Where(o => o.Audience == StreamAudience.Church).Select(o => OverlayPrefix(o.Id)).ToList();
        var streamOverlays = now.Overlays.Count(o => o.Audience != StreamAudience.Church);
        // A Phase 22 Quote card made as a lower third is already a lower third: it goes on the stream as made.
        var quoteLower = shape == StreamShape.LowerThird && StreamRules.IsQuoteLowerThird(now.LiveSlide);
        var look = shape is StreamShape.LowerThird or StreamShape.SideThird && media is null && slide is { } kind && !quoteLower
            && StreamRules.Design(style, kind, shape, now.LiveSlide) is { } design && style is not null
            ? new SlideThemeLook(style.Id, null, design.Id)
            : null;
        var streamLayers = new List<LayerKind>();
        if (now.MediaLayer is { } layer && now.MediaAudience == StreamAudience.Church) streamLayers.Add(layer);
        var stream = new ScreenTreatment
        {
            Look = look,
            FullScreen = shape == StreamShape.FullScreen,
            Corner = shape == StreamShape.Corner,
            Clean = !setup.GraphicsOn,
            // The slide is hidden for a church-only slide, for Camera only, and under a church-only video.
            HideSlide = now.Slide is not null && (now.SlideAudience == StreamAudience.Church || shape == StreamShape.CameraOnly),
            HiddenPrefixes = streamHides,
            HiddenLayers = streamLayers,
        };
        var showsSomething = setup.GraphicsOn && (shape != StreamShape.CameraOnly || streamOverlays > 0 || now.LogoUp);

        var churchRule = now.Slide is { } live ? setup.Church(live) : ChurchShape.AsDesigned;
        var churchHides = now.Overlays.Where(o => o.Audience == StreamAudience.Stream).Select(o => OverlayPrefix(o.Id)).Append(LogoPrefix).ToList();
        var churchLayers = new List<LayerKind>();
        if (now.MediaLayer is { } own && now.MediaAudience == StreamAudience.Stream) churchLayers.Add(own);
        var church = new ScreenTreatment
        {
            HideSlide = now.Slide is not null && (now.SlideAudience == StreamAudience.Stream || churchRule == ChurchShape.Hidden),
            Plain = now.Slide is not null && churchRule == ChurchShape.Plain,
            HiddenPrefixes = churchHides,
            HiddenLayers = churchLayers,
        };
        return new StreamPlan(stream, church, content, shape, showsSomething);
    }
}

/// <summary>
/// Whether the ATEM's upstream key should be on air, and when to say so. A command is sent only when
/// the wanted state changes (or the switcher says otherwise), so a busy service sends a handful, not
/// one per slide. It never switches cameras: only the one keyer.
/// </summary>
public sealed class StreamKeyFollow
{
    private bool? sent;

    /// <summary>What was last asked for (null before the first).</summary>
    public bool? Sent => sent;

    /// <summary>
    /// The command to send now (true: on air, false: off air), or null for none. <paramref name="onAir"/>
    /// is what the switcher last reported, when known: if someone pressed the key on the ATEM's own
    /// panel, the app puts it back only when its own wish changes, so a person at the desk always wins.
    /// </summary>
    public bool? Next(bool wanted, bool? onAir = null)
    {
        if (sent == wanted) return null;
        sent = wanted;
        return onAir == wanted ? null : wanted;
    }

    /// <summary>Forgets what was sent (the switcher reconnected, or following was switched on again).</summary>
    public void Reset() => sent = null;
}
