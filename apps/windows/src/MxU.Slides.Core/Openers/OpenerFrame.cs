namespace MxU.Slides.Core.Openers;

/// <summary>What a line of words is, which decides its font and size in a look.</summary>
public enum OpenerRole
{
    /// <summary>A small line above the title ("Service starts in").</summary>
    Kicker,
    Title,
    Subtitle,

    /// <summary>A paragraph (an announcement's details).</summary>
    Body,

    /// <summary>The countdown's clock: big figures, each in a cell of the same width so they don't jiggle.</summary>
    Digits,

    /// <summary>A title made bigger still: the one word a welcome is about ("Welcome"), Phase 19. It moves and shines as a title.</summary>
    Hero,

    /// <summary>A date chip's big figure ("9"), Phase 19.</summary>
    Badge,

    /// <summary>A date chip's small capitals ("SAT", "JAN").</summary>
    BadgeLabel,
}

/// <summary>How a card's words and picture share the screen (Phase 19).</summary>
public enum OpenerLayout
{
    /// <summary>The words in the middle (or on the left), a picture above or beside them (Phase 13).</summary>
    Stack,

    /// <summary>A photo fills one half, edge to edge, beside a colour stripe; the words have the other half. A logo falls back to <see cref="Stack"/>.</summary>
    Split,

    /// <summary>A giving card: the words on the left, the picture (a QR code or logo) on a white tile on the right, never cropped.</summary>
    Giving,
}

/// <summary>
/// One line of words at one moment: what it says and how far through its move it is.
/// <paramref name="Rise"/> and <paramref name="Slide"/> are offsets down and right, as fractions
/// of the picture's height; <paramref name="Scale"/> is about the line's own centre.
/// </summary>
/// <para>
/// <paramref name="Motion"/> (Phase 19), when there is one, moves the line piece by piece
/// (<see cref="KineticText"/>) and then stands in for the opacity, rise, slide and scale, which
/// stay as a summary of the line as a whole.
/// </para>
public sealed record OpenerLine(OpenerRole Role, string Text, double Opacity = 1, double Rise = 0, double Slide = 0, double Scale = 1, TextMotion? Motion = null);

/// <summary>
/// A block of words (and perhaps a picture) at one moment. <paramref name="Accent"/> is how far
/// the look's rule or bar has drawn in (0–1). <paramref name="PictureBeside"/> puts the picture in
/// a panel on the right with the words on the left (an announcement's photo); otherwise it sits
/// above the words (a bumper's logo).
/// <para>
/// Phase 19 adds: <paramref name="Layout"/>; a <paramref name="Chip"/> (a date) above the words;
/// <paramref name="Sweep"/>, where a soft light crossing the title has got to (0 its left edge,
/// 1 its right; outside 0–1 none shows); and <paramref name="Glow"/>, how much the title glows (0–1).
/// </para>
/// </summary>
public sealed record OpenerCard(IReadOnlyList<OpenerLine> Lines, string? Picture = null, double PictureOpacity = 0, double Accent = 0, bool PictureBeside = false,
    OpenerLayout Layout = OpenerLayout.Stack, DateChip? Chip = null, double Sweep = -1, double Glow = 0);

/// <summary>
/// A montage picture or clip at one moment. <paramref name="Zoom"/> is 1 when it just fills the
/// screen; <paramref name="PanX"/> and <paramref name="PanY"/> (−1 to 1) say where in the spare
/// room the zoom leaves the view sits. <paramref name="ClipSeconds"/> is how far into a video
/// clip this moment is.
/// </summary>
public sealed record OpenerShot(string Path, double Opacity, double Zoom, double PanX, double PanY, double ClipSeconds);

/// <summary>
/// Everything in one frame of an opener, worked out from the plan and the time alone
/// (<see cref="OpenerPlan.FrameAt"/>). It's a description, not pixels: the painter
/// (MxU.Slides.MotionTemplates/Openers/OpenerPainter.cs) draws it, and tests can check it
/// without drawing anything. Drawn bottom to top: the motion background at
/// <paramref name="BackgroundPhase"/> (when <paramref name="ShowBackground"/>), the shots, the
/// cards, then black at <paramref name="Black"/> opacity (the fades at each end).
/// <para>
/// Phase 19 adds, all optional so a Phase 13 frame means what it did: the <paramref name="Camera"/>
/// (null: still); <paramref name="Particles"/> drawn over the background; <paramref name="Scrim"/>,
/// a darkening over the pictures so words read on a photo; <paramref name="Letterbox"/>, how far
/// the cinema bars have come in (0–1); and <paramref name="Flash"/>, soft white light on top (0–1).
/// </para>
/// <para>Phase 25 adds the look's set piece, <paramref name="Stage"/> (null for a look without one).</para>
/// </summary>
public sealed record OpenerFrame(double BackgroundPhase, bool ShowBackground, IReadOnlyList<OpenerShot> Shots, IReadOnlyList<OpenerCard> Cards, double Black,
    OpenerCamera? Camera = null, IReadOnlyList<Particle>? Particles = null, double Scrim = 0, double Letterbox = 0, double Flash = 0, OpenerStage? Stage = null);
