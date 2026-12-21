namespace MxU.Slides.Core.Openers;

/// <summary>
/// The set piece a Phase 25 look builds round its words: the glass panel, the light leak, the
/// ring of light, the doors… Each is drawn by the painter (OpenerRenderer.Scenes.cs) from an
/// <see cref="OpenerStage"/>, so like everything else it's a pure function of time. Windows-only,
/// and kept only in code (a recipe stores its look's id, never this), so values can be added; only
/// add at the end.
/// </summary>
public enum TitleScene
{
    /// <summary>No set piece: a Phase 13 or 19 look.</summary>
    None,

    /// <summary>A frosted glass panel slides in and blurs what's behind it; the words sit crisp on it.</summary>
    Glass,

    /// <summary>Warm film light washes across the picture, uncovering the words as it passes.</summary>
    LightLeak,

    /// <summary>The words lock into a tight, justified block, each row a different weight.</summary>
    Stack,

    /// <summary>The title is written as an outline stroke, then filled; a flourish signs underneath.</summary>
    Ink,

    /// <summary>Soft ribbons of colour sway slowly behind the words.</summary>
    Aurora,

    /// <summary>A ring of light draws itself round the title, then breathes.</summary>
    Halo,

    /// <summary>A magazine page: a huge initial, fine rules and small capitals, set off-centre.</summary>
    Editorial,

    /// <summary>Two tall dark slabs part like doors to reveal the words, and stay as pillars.</summary>
    Monolith,

    /// <summary>Points of light gather on the title's outline, join up, and the title appears.</summary>
    Constellation,

    /// <summary>Layers of cut paper slide up with soft shadows; the words sit on a paper card.</summary>
    Paper,

    /// <summary>A single bright line traces the letters, then the tube lights up and hums.</summary>
    Neon,

    /// <summary>Gold-foil capitals in an ornamental frame, a sheen sweeping across.</summary>
    Royal,

    /// <summary>Light bursts and confetti, timed to the title landing.</summary>
    Celebration,

    /// <summary>Indigo lines in the spirit of Adire cloth draw themselves across the picture.</summary>
    Heritage,

    /// <summary>A single warm light glows and breathes beneath the words: quiet, for prayer and remembrance.</summary>
    Vigil,
}

/// <summary>What colour a look's words are set in (Phase 25). The kicker stays in the palette's highlight.</summary>
public enum TitleInk
{
    /// <summary>White words with a soft shadow (every look before Phase 25).</summary>
    White,

    /// <summary>Words in a deep version of the palette, for light paper.</summary>
    Deep,

    /// <summary>A gold-foil title (the small lines stay white).</summary>
    Gold,
}

/// <summary>The shelf a look sits on in "Make an opener…" (Phase 25).</summary>
public enum LookGroup
{
    Everyday,
    Worship,
    Word,
    Celebrations,
    Seasons,
    Youth,
    Solemn,
}

/// <summary>
/// A look's set piece at one moment (Phase 25): which one, how far it has come in
/// (<paramref name="In"/>, 0–1, no easing yet) and gone out (<paramref name="Out"/>), the seconds
/// since the video began (<paramref name="Seconds"/>: bursts and travel are timed from it) and the
/// background's <paramref name="Phase"/> (0–1: anything that keeps moving while the words are up
/// follows it, so a loop comes round without a seam). <paramref name="Landed"/> is the seconds
/// since the title fully arrived (negative before), for things timed to it, like confetti.
/// In a loop <paramref name="In"/> is 1, <paramref name="Out"/> 0 and <paramref name="Landed"/>
/// very large: the piece is simply there.
/// </summary>
public sealed record OpenerStage(TitleScene Scene, double In, double Out, double Seconds, double Phase, double Landed)
{
    /// <summary>True in a loop: nothing arrives or leaves, only the phase moves.</summary>
    public bool Held => Landed >= 1e6;
}
