using System.Globalization;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Motion;
using MxU.Slides.Core.Openers;

namespace MxU.Slides.Assistant.Builder;

/// <summary>
/// One choice the builder made, or could make: a key that says what it is and a label for people.
/// Keys are short strings so a drop-down, a test and the AI can all name the same thing:
/// <list type="bullet">
/// <item>content: <c>song:&lt;id&gt;</c> (a library song), <c>new:&lt;n&gt;</c> (a song made from given lyrics),
/// <c>missing</c> (lyrics needed), <c>plain</c> (a plain row), <c>reading</c>, <c>notes</c> (slides from the
/// sermon notes), <c>card</c> (a title card), <c>announcements</c>, <c>none</c>;</item>
/// <item>backgrounds: <c>motion:&lt;path in the motion library&gt;</c>, <c>made:&lt;mood&gt;</c> (a generated
/// motion background), <c>keep</c> (keep the one up), <c>none</c>;</item>
/// <item>motion: <c>motion:&lt;path&gt;</c> (a countdown or mini-movie file), <c>opener</c> (an opener made
/// here, <see cref="OpenerChoices"/>), <c>none</c>.</item>
/// </list>
/// </summary>
public sealed record Pick(string Key, string Label)
{
    public static readonly Pick None = new("none", "None");
    public static readonly Pick Keep = new("keep", "Keep the one up");
    public static readonly Pick Missing = new("missing", "Needs lyrics");
    public static readonly Pick Plain = new("plain", "Leave as a plain row");

    /// <summary>"song" for "song:abc".</summary>
    public string Kind => Key.IndexOf(':') is var at and >= 0 ? Key[..at] : Key;

    /// <summary>"abc" for "song:abc"; null for a key with no value.</summary>
    public string? Value => Key.IndexOf(':') is var at and >= 0 ? Key[(at + 1)..] : null;

    public override string ToString() => Label;
}

/// <summary>A person's name strap: their name and the words under it.</summary>
public sealed record NameStrap(string Name, string Role);

/// <summary>
/// One row of the designed service: the moment, when it happens, and each choice with the real
/// alternatives the person can pick instead. The cue notes say what the operator does and what
/// the room sees.
/// </summary>
public sealed record DesignRow
{
    public required int Number { get; init; }
    public required Moment Moment { get; init; }
    public required string Title { get; init; }

    /// <summary>When it starts: "10:05".</summary>
    public string Clock { get; init; } = "";
    public int Minutes { get; init; }

    /// <summary>The programme line it came from; null for rows the builder added (walk-in, countdown, opener, walk-out).</summary>
    public ProgrammeLine? Line { get; init; }

    /// <summary>A section header to put before this row, when a new part of the service starts here.</summary>
    public string? Section { get; init; }

    public Pick Content { get; init; } = Pick.None;
    public IReadOnlyList<Pick> ContentChoices { get; init; } = [];
    public Pick Background { get; init; } = Pick.Keep;
    public IReadOnlyList<Pick> BackgroundChoices { get; init; } = [];

    /// <summary>A light overlay laid over the background with Screen (celebration moments), or null.</summary>
    public Pick? Overlay { get; init; }
    public Pick Motion { get; init; } = Pick.None;
    public IReadOnlyList<Pick> MotionChoices { get; init; } = [];

    /// <summary>The opener made for this row when <see cref="Motion"/> is <c>opener</c>.</summary>
    public OpenerRecipe? Opener { get; init; }

    public NameStrap? Strap { get; init; }

    /// <summary>"Dissolve 1 s", or a stronger one at a section change.</summary>
    public string Transition { get; init; } = "Dissolve 1 s";

    /// <summary>What the room sees.</summary>
    public string RoomSees { get; init; } = "";

    /// <summary>What the operator does: the exact click or key.</summary>
    public string YouDo { get; init; } = "";

    /// <summary>What fills the screen while nothing else is happening.</summary>
    public string Filler { get; init; } = "";

    /// <summary>The cue note: a sentence for the operator, kept with the service row.</summary>
    public string Cue { get; init; } = "";

    /// <summary>True when a person (or the assistant) wrote the cue note: the builder then never writes over it.</summary>
    public bool CueEdited { get; init; }

    /// <summary>A message ready for the stage screen ("Band: soft pad"), or null.</summary>
    public string? StageMessage { get; init; }

    /// <summary>True when the builder added the row itself (it isn't a line of the programme).</summary>
    public bool Added => Line is null;

    /// <summary>The words this moment needs are missing (a song not in the library).</summary>
    public bool NeedsLyrics => Content.Key == Pick.Missing.Key;
}

/// <summary>A warning from the four rules (<see cref="FourRules"/>), on a row or on the whole service.</summary>
public sealed record RuleWarning(string Rule, int? Row, string Text);

/// <summary>The whole design: what <see cref="ServiceDesigner.Design"/> makes and the review window shows.</summary>
public sealed record ServiceDesign(
    string Name, DateOnly Date, TimeOnly Start, ServiceStyle Style, IReadOnlyList<DesignRow> Rows, IReadOnlyList<string> Notes)
{
    public IReadOnlyList<RuleWarning> Warnings { get; init; } = [];

    /// <summary>The rows that need lyrics before the service can be built well.</summary>
    public IEnumerable<DesignRow> Missing => Rows.Where(r => r.NeedsLyrics);

    /// <summary>"27 Dec 2026".</summary>
    public string DateText => Date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>The service's name in the library: "Sunday Service · 27 Dec 2026".</summary>
    public string ServiceName => $"{Name} · {DateText}";
}

/// <summary>The person's choices before designing (the builder window's first page).</summary>
public sealed record BuilderChoices
{
    public DateOnly Date { get; init; }
    public TimeOnly Start { get; init; } = new(10, 0);
    public int DoorsOpenMinutes { get; init; } = 30;
    public ServiceStyle Style { get; init; } = ServiceStyle.Sunday;

    /// <summary>A name for the service; null uses the style's ("Carol Service").</summary>
    public string? Title { get; init; }

    /// <summary>Songs from a lyrics file or pasted in, that the library doesn't have.</summary>
    public IReadOnlyList<LyricsSong> NewSongs { get; init; } = [];

    /// <summary>The preacher's notes, as text; null when none were given.</summary>
    public string? SermonNotes { get; init; }

    /// <summary>Announcements, one per paragraph (the first line of each is its title).</summary>
    public IReadOnlyList<AnnouncementCard> Announcements { get; init; } = [];

    /// <summary>The translation readings are shown in, and a second one beside it (null for one).</summary>
    public string FirstTranslation { get; init; } = "kjv";
    public string? SecondTranslation { get; init; }

    /// <summary>True when the motion library has no folder set (the builder says so).</summary>
    public bool NoMotionFolder { get; init; }
}

/// <summary>What the library holds, as the designer needs it: songs, and media made by the builder earlier.</summary>
public sealed record LibrarySnapshot(IReadOnlyList<Presentation> Songs)
{
    public static readonly LibrarySnapshot Empty = new([]);
}

/// <summary>The generated motion background for each mood, when the motion library has none to fit.</summary>
public static class MadeBackgrounds
{
    /// <summary>
    /// The recipe for <paramref name="mood"/> in <paramref name="style"/>: a style and a palette from
    /// the app's own generator (section 47), in the season's colours. Always the same for the same
    /// mood and style, so a later build finds the one made before and reuses it.
    /// </summary>
    public static MotionRecipe For(Mood mood, ServiceStyle style)
    {
        var (motion, palette, speed, intensity) = mood switch
        {
            Mood.Bright => ("aurora", "Northern Lights", 1.2, 0.7),
            Mood.Calm => ("smoke", "Midnight", 0.6, 0.5),
            Mood.Deep => ("gradient-flow", "Midnight", 0.5, 0.45),
            Mood.Warm => ("bokeh", "Golden Hour", 0.8, 0.6),
            _ => ("light-rays", "Golden Hour", 0.9, 0.7),
        };
        palette = (style, mood) switch
        {
            (ServiceStyle.Carol, Mood.Calm or Mood.Deep) => "Advent",
            (ServiceStyle.Carol, _) => "Christmas",
            (ServiceStyle.Easter, Mood.Calm) => "Dawn",
            (ServiceStyle.Easter, Mood.Deep) => "Royal",
            (ServiceStyle.Easter, _) => "Easter",
            (ServiceStyle.Thanksgiving, Mood.Calm) => "Evergreen",
            (ServiceStyle.Thanksgiving, Mood.Deep) => "Ocean",
            (ServiceStyle.Thanksgiving, Mood.Warm) => "Ember",
            (ServiceStyle.Thanksgiving, _) => "Golden Hour",
            (ServiceStyle.Special, Mood.Celebration) => "Royal",
            _ => palette,
        };
        var colours = MotionPalette.Find(palette)?.Colors ?? MotionPalette.Presets[0].Colors;
        return new MotionRecipe
        {
            Style = motion, Palette = palette, Colors = colours, Speed = speed, Intensity = intensity, Seconds = 20,
            Name = $"Service builder · {mood} ({palette})",
        }.Normalized();
    }

    public static string Label(Mood mood, ServiceStyle style)
    {
        var recipe = For(mood, style);
        return $"Made: {MotionStyles.Find(recipe.Style)?.Name ?? recipe.Style}, {recipe.Palette}";
    }
}
