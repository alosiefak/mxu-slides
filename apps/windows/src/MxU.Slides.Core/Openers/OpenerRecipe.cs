using System.Text.Json.Serialization;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Motion;

namespace MxU.Slides.Core.Openers;

/// <summary>
/// The things "Make an opener…" makes. The first four are Phase 13's; the last four Phase 19's.
/// A kind is only ever kept in the recipe, a Windows extra (never in a shared document), so new
/// ones can be added; only add at the end, and never rename one (a recipe stores the name).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<OpenerKind>))]
public enum OpenerKind
{
    /// <summary>A sermon-series bumper: a title and subtitle that animate in and out (5–15 s).</summary>
    Bumper,

    /// <summary>A running countdown to the service (1–10 min), optionally ending on a Welcome card.</summary>
    Countdown,

    /// <summary>Photos and clips cut to a music track.</summary>
    Montage,

    /// <summary>Announcement cards, each held a few seconds, looping seamlessly.</summary>
    Announcements,

    /// <summary>A welcome: the church's name, "Welcome" and the service's title (6–20 s).</summary>
    Welcome,

    /// <summary>A giving card held while the offering is taken: a title, how to give, a QR code or logo. Loops seamlessly.</summary>
    Offering,

    /// <summary>The sermon's title, its series, the speaker and the scripture, with a camera move (6–20 s).</summary>
    SermonTitle,

    /// <summary>One event: a date chip, the time and place, and a picture (6–20 s).</summary>
    Event,
}

/// <summary>One card of an announcement loop.</summary>
/// <param name="NoDateChip">Phase 19: true when the volunteer turned off the date chip the card would get from a date in its words.</param>
public sealed record AnnouncementCard(string Title = "", string Body = "", string? Picture = null, bool NoDateChip = false);

/// <summary>
/// Everything that makes one opener: its kind, its look, the motion background behind it and the
/// words and files the volunteer filled in. Like a motion background's recipe
/// (Core/Motion/MotionRecipe.cs) it's kept in the library's Windows extras beside the video it
/// made (<see cref="ExtraKind"/>), so the window can open it again and change one thing: next
/// week's series title, say. The video itself is an ordinary media item; nothing here ever goes
/// into a shared document, so a Mac just sees a video.
/// <para>
/// Pictures, clips and music are named by their full path on this PC. A file that has since
/// moved is left out when the opener is made again.
/// </para>
/// </summary>
public sealed record OpenerRecipe
{
    /// <summary>The Windows-extras kind recipes are kept under, by media item id.</summary>
    public const string ExtraKind = "opener";

    /// <summary>The media library folder openers go in.</summary>
    public const string Folder = "Openers";

    public const int MaxCountdownSeconds = 600;

    /// <summary>The shortest and longest a welcome, sermon title or event card can be.</summary>
    public const double MinCardSeconds = 6, MaxCardSeconds = 20;

    /// <summary>The shortest and longest an offering loop can be.</summary>
    public const double MinOfferingSeconds = 8, MaxOfferingSeconds = 30;
    public const int MaxMontageSeconds = 600;

    public OpenerKind Kind { get; init; }

    /// <summary>The look's id (<see cref="OpenerLooks"/>).</summary>
    public string Look { get; init; } = OpenerLooks.All[0].Id;

    /// <summary>The motion background behind it: a style id from <see cref="MotionStyles"/>; null for the look's own.</summary>
    public string? Background { get; init; }

    /// <summary>The background's palette (a <see cref="MotionPalette"/> preset's name); null for the look's own.</summary>
    public string? Palette { get; init; }

    /// <summary>Bumper: the series title. Countdown: the line over the clock. Montage: the opening card's title (blank for none).</summary>
    public string Title { get; init; } = "";

    /// <summary>The smaller line under the title: a subtitle, the speaker, the church's name.</summary>
    public string Subtitle { get; init; } = "";

    /// <summary>Bumper: an optional picture or logo.</summary>
    public string? Picture { get; init; }

    /// <summary>
    /// How long, in seconds. Bumper: 5–15. Countdown: what it counts down from (the video is that
    /// long, plus the Welcome card). Montage: 0 for "as long as the music" (or four seconds a
    /// picture without music).
    /// </summary>
    public double Seconds { get; init; } = 8;

    /// <summary>Countdown: end on a Welcome card. Montage: the closing card's words (blank for none).</summary>
    public string EndTitle { get; init; } = "";

    /// <summary>Montage: the pictures and clips, in order.</summary>
    public IReadOnlyList<string> Shots { get; init; } = [];

    /// <summary>Montage: the music track; null for a silent montage cut evenly.</summary>
    public string? Music { get; init; }

    /// <summary>Announcement loop: the cards.</summary>
    public IReadOnlyList<AnnouncementCard> Cards { get; init; } = [];

    /// <summary>Announcement loop: how long each card is up, in whole seconds (3–30).</summary>
    public int CardSeconds { get; init; } = 8;

    // MARK: Phase 19's kinds

    /// <summary>Welcome: the church's name, over the title.</summary>
    public string Church { get; init; } = "";

    /// <summary>Sermon title: who is preaching.</summary>
    public string Speaker { get; init; } = "";

    /// <summary>Sermon title: the scripture ("Ephesians 2:8–9").</summary>
    public string Reference { get; init; } = "";

    /// <summary>Offering: how to give (bank details, text-to-give), one way a line. Event: a line about it.</summary>
    public string Details { get; init; } = "";

    /// <summary>Event: the day, for its date chip; null for no chip.</summary>
    public DateOnly? EventDate { get; init; }

    /// <summary>Event: the time ("6:30 pm").</summary>
    public string EventTime { get; init; } = "";

    /// <summary>Event: where ("Main hall").</summary>
    public string Place { get; init; } = "";

    /// <summary>How it starts and ends; null for the look's own (<see cref="OpenerLook.Transition"/>). Loops have none: they never start or end.</summary>
    public OpenerTransition? Transition { get; init; }

    /// <summary>The picture's height: 1080 (the default) or 2160. The width is 16:9.</summary>
    public int Height { get; init; } = 1080;

    public int FrameRate { get; init; } = 30;

    /// <summary>The name in the Media bin; null uses <see cref="SuggestedName"/>.</summary>
    public string? Name { get; init; }

    /// <summary>The recipe format's version, should it ever need to change.</summary>
    public int Version { get; init; } = 1;

    [JsonIgnore]
    public int Width => Height * 16 / 9;

    /// <summary>A starting recipe for <paramref name="kind"/>, with sample words to replace.</summary>
    public static OpenerRecipe For(OpenerKind kind) => kind switch
    {
        OpenerKind.Bumper => new() { Kind = kind, Title = "A New Beginning", Subtitle = "A sermon series in the book of Ruth", Seconds = 8 },
        OpenerKind.Countdown => new() { Kind = kind, Look = "bold", Title = "Service starts in", Seconds = 300, EndTitle = "Welcome" },
        OpenerKind.Montage => new() { Kind = kind, Look = "serif", Title = "", Seconds = 0 },
        OpenerKind.Welcome => new() { Kind = kind, Look = "cinematic", Title = "Welcome", Subtitle = "Sunday Service", Seconds = 10 },
        OpenerKind.Offering => new()
        {
            Kind = kind, Look = "serif", Title = "Tithes & Offering", Subtitle = "God loveth a cheerful giver · 2 Corinthians 9:7",
            Details = "Give at the welcome desk\nor by card at the back of the hall", Seconds = 12,
        },
        OpenerKind.SermonTitle => new() { Kind = kind, Look = "cinematic", Title = "Grace That Holds", Subtitle = "Rooted · Part 2", Speaker = "Guest speaker", Reference = "Ephesians 2:8", Seconds = 10 },
        OpenerKind.Event => new()
        {
            Kind = kind, Look = "vibrant", Title = "Carol Night", EventTime = "6:30 pm", Place = "Main hall", Details = "Carols, mince pies and a warm welcome for all the family.",
            Seconds = 10, // No date until one is typed: a sample date would go stale.
        },
        _ => new()
        {
            Kind = kind, Look = "broadcast",
            Cards =
            [
                new("Welcome", "We're so glad you're here. Service begins shortly."),
                new("Small Groups", "New groups start this month. Sign up at the welcome desk."),
            ],
        },
    };

    /// <summary>
    /// The recipe with everything in range, so a damaged or hand-edited one can't make a broken
    /// video: a known look; a known background and palette, or none (which stays none: "the
    /// look's own", so it still follows the look when the opener is opened again and its look
    /// changed); lengths within each kind's limits; 1080 or 2160; 30 or 60 frames a second.
    /// </summary>
    public OpenerRecipe Normalized()
    {
        var look = OpenerLooks.Find(Look) ?? OpenerLooks.All[0];
        var seconds = double.IsFinite(Seconds) ? Seconds : 0;
        return this with
        {
            Look = look.Id,
            Background = MotionStyles.Find(Background)?.Id,
            Palette = MotionPalette.Find(Palette)?.Name,
            Title = Title ?? "",
            Subtitle = Subtitle ?? "",
            EndTitle = EndTitle ?? "",
            Picture = string.IsNullOrWhiteSpace(Picture) ? null : Picture,
            Music = string.IsNullOrWhiteSpace(Music) ? null : Music,
            Church = Church ?? "",
            Speaker = Speaker ?? "",
            Reference = Reference ?? "",
            Details = Details ?? "",
            EventTime = EventTime ?? "",
            Place = Place ?? "",
            Transition = Transition is { } transition && Enum.IsDefined(transition) ? transition : null,
            Seconds = Kind switch
            {
                OpenerKind.Bumper => Math.Clamp(seconds, 5, 15),
                OpenerKind.Welcome or OpenerKind.SermonTitle or OpenerKind.Event => Math.Clamp(seconds <= 0 ? 10 : seconds, MinCardSeconds, MaxCardSeconds),
                // A loop must be a whole number of seconds, so its frames and its background's turns come round exactly.
                OpenerKind.Offering => Math.Clamp(Math.Round(seconds <= 0 ? 12 : seconds), MinOfferingSeconds, MaxOfferingSeconds),
                OpenerKind.Countdown => Math.Clamp(Math.Round(seconds), 10, MaxCountdownSeconds),
                OpenerKind.Montage => seconds <= 0 ? 0 : Math.Clamp(seconds, 5, MaxMontageSeconds),
                _ => 0,
            },
            Shots = Shots?.Where(s => !string.IsNullOrWhiteSpace(s)).ToList() ?? [],
            Cards = Cards?.Where(c => c is not null).Select(c => c with { Title = c.Title ?? "", Body = c.Body ?? "", Picture = string.IsNullOrWhiteSpace(c.Picture) ? null : c.Picture }).ToList() ?? [],
            CardSeconds = Math.Clamp(CardSeconds, 3, 30),
            Height = Height >= 2160 ? 2160 : 1080,
            FrameRate = FrameRate >= 60 ? 60 : 30,
            Name = string.IsNullOrWhiteSpace(Name) ? null : Name.Trim(),
        };
    }

    /// <summary>The name a new opener gets: "A New Beginning · Bumper", "Countdown 5:00", "Montage", "Announcements (3)", "Welcome · Sunday Service".</summary>
    public string SuggestedName() => Kind switch
    {
        OpenerKind.Bumper => string.IsNullOrWhiteSpace(Title) ? "Bumper" : $"{Title.Trim()} · Bumper",
        OpenerKind.Countdown => $"Countdown {OpenerPlan.CountdownText(Math.Clamp(Math.Round(Seconds), 10, MaxCountdownSeconds))}",
        OpenerKind.Montage => string.IsNullOrWhiteSpace(Title) ? "Montage" : $"{Title.Trim()} · Montage",
        OpenerKind.Welcome => string.IsNullOrWhiteSpace(Subtitle) ? "Welcome" : $"Welcome · {Subtitle.Trim()}",
        OpenerKind.Offering => "Offering",
        OpenerKind.SermonTitle => string.IsNullOrWhiteSpace(Title) ? "Sermon title" : $"{Title.Trim()} · Sermon",
        OpenerKind.Event => string.IsNullOrWhiteSpace(Title) ? "Event" : $"{Title.Trim()} · Event",
        _ => $"Announcements ({Math.Max(1, Cards.Count)})",
    };

    /// <summary>
    /// How the finished video is filed: an announcement loop is a looping background (the bin's
    /// "Loop" kind); the others are videos that play once.
    /// </summary>
    [JsonIgnore]
    public bool Loops => Kind is OpenerKind.Announcements or OpenerKind.Offering;

    /// <summary>How it starts and ends: the one chosen, or the look's own.</summary>
    [JsonIgnore]
    public OpenerTransition ResolvedTransition => Transition ?? (OpenerLooks.Find(Look) ?? OpenerLooks.All[0]).Transition;

    [JsonIgnore]
    public MediaClassification Classification => Loops ? MediaClassification.Background : MediaClassification.Foreground;

    /// <summary>
    /// The background and palette actually drawn: the ones chosen, or where none was, the look's
    /// own background (in the look's palette), or a chosen background in that background's own colours.
    /// </summary>
    public (string Style, string Palette) ResolvedBackground()
    {
        var look = OpenerLooks.Find(Look) ?? OpenerLooks.All[0];
        var style = MotionStyles.Find(Background);
        var palette = MotionPalette.Find(Palette)?.Name ?? (style is null ? look.Palette : style.DefaultPalette);
        return (style?.Id ?? look.Background, palette);
    }

    /// <summary>The motion background drawn behind it, as a recipe for <see cref="MotionRenderer"/>, looping every <paramref name="loopSeconds"/>.</summary>
    public MotionRecipe BackgroundRecipe(double loopSeconds = 20)
    {
        var normal = Normalized();
        var (style, paletteName) = ResolvedBackground();
        var palette = MotionPalette.Find(paletteName) ?? MotionPalette.Presets[0];
        return new MotionRecipe
        {
            Style = style, Palette = palette.Name, Colors = palette.Colors, Seconds = (int)Math.Round(loopSeconds),
            // A little calmer and dimmer than a background made for lyrics: here it sits behind big titles.
            Speed = 0.8, Intensity = 0.55, FrameRate = normal.FrameRate, Height = normal.Height,
        }.Normalized();
    }
}
