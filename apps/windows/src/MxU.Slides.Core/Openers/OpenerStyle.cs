using System.Text.Json.Serialization;

namespace MxU.Slides.Core.Openers;

/// <summary>A shape a look draws alongside its words.</summary>
public enum AccentShape
{
    /// <summary>Only the look's own rule or bar (Phase 13).</summary>
    None,

    /// <summary>A colour plate wipes in behind the small lines, like a broadcast tag.</summary>
    Block,

    /// <summary>A thin frame draws itself round the words, corner to corner.</summary>
    Frame,

    /// <summary>Big colourful gradient shapes sweep in from the edges and float.</summary>
    Blobs,

    /// <summary>Thin rules draw out either side of the small line above the title.</summary>
    Wings,
}

/// <summary>How an opener starts and ends (inside its own video: not a slide transition, so nothing new reaches a shared document).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<OpenerTransition>))]
public enum OpenerTransition
{
    /// <summary>Fades up from black and back down (Phase 13's way, and every old recipe's).</summary>
    Fade,

    /// <summary>A burst of soft white light opens it and closes it.</summary>
    Flash,

    /// <summary>The camera glides in from a little too close, and out again past the words.</summary>
    Push,
}

/// <summary>
/// A look's motion (Phase 19): the kinetic type, the camera, the light and the extras that make
/// it feel produced rather than typed. It sits beside the look's fonts (<see cref="OpenerLook"/>)
/// and is pure data; the plan turns it into each frame's description and the painter draws that.
/// </summary>
public sealed record OpenerStyle
{
    /// <summary>How the title arrives, and by what pieces.</summary>
    public TextAnimator Title { get; init; } = TextAnimator.None;

    public TextUnit TitleUnit { get; init; } = TextUnit.Word;

    /// <summary>How the smaller lines arrive.</summary>
    public TextAnimator Text { get; init; } = TextAnimator.None;

    public TextUnit TextUnit { get; init; } = TextUnit.Line;

    public ParticleKind Particles { get; init; } = ParticleKind.None;

    /// <summary>A slow push in over a video that plays once: how much bigger the words are by the end (0.04 is 4 %).</summary>
    public double Push { get; init; }

    /// <summary>A gentle hand-held drift of the whole picture, as a fraction of its height (it comes round with the background).</summary>
    public double Drift { get; init; }

    /// <summary>A soft light sweeps across the title once it's in, with a glint at its end.</summary>
    public bool Sweep { get; init; }

    /// <summary>A soft glow round the title's letters (0–1).</summary>
    public double Bloom { get; init; }

    /// <summary>Black cinema bars top and bottom.</summary>
    public bool Letterbox { get; init; }

    /// <summary>A fine film grain over everything.</summary>
    public bool Grain { get; init; }

    public AccentShape Shape { get; init; } = AccentShape.None;

    // MARK: Phase 25's title collection

    /// <summary>The set piece the painter builds round the words (<see cref="TitleScene"/>).</summary>
    public TitleScene Scene { get; init; } = TitleScene.None;

    /// <summary>How much later than usual the words start, in seconds, so a set piece can make its entrance first (the doors open, the stars gather).</summary>
    public double Delay { get; init; }

    /// <summary>What colour the words are.</summary>
    public TitleInk Ink { get; init; } = TitleInk.White;

    public static readonly OpenerStyle Plain = new();
}
