namespace MxU.Slides.Core.Openers;

/// <summary>How a line of words arrives, piece by piece (Phase 19's kinetic type).</summary>
public enum TextAnimator
{
    /// <summary>No piece-by-piece motion: the line moves as one, in its look's old way.</summary>
    None,

    /// <summary>Each piece rises into place on a spring, overshooting a touch.</summary>
    Rise,

    /// <summary>Each piece settles from much too big, like a title slammed onto the screen.</summary>
    Settle,

    /// <summary>Each piece comes into focus: blurred and a little large, then sharp.</summary>
    Blur,

    /// <summary>Each piece slides in from the left while a mask wipes it into view.</summary>
    Slide,

    /// <summary>The letters start bunched together and spread out to their places (a "tracking expand").</summary>
    Track,

    /// <summary>Each piece pops up from nothing with a bounce: bright, for announcements and youth.</summary>
    Pop,

    /// <summary>A soft-edged wipe uncovers the line from left to right; nothing moves.</summary>
    Wipe,

    /// <summary>Phase 25: light uncovers the line from left to right through a wide, feathered edge, the letters sharpening as it passes.</summary>
    Reveal,

    /// <summary>Phase 25: a thin line traces each letter's outline, then the letters fill in. <see cref="UnitState.Reveal"/> is how far the tracing has got.</summary>
    Trace,

    /// <summary>Phase 25: each piece shoots in from alternate sides inside its own slot and locks, like a shutter.</summary>
    Shutter,
}

/// <summary>What counts as one piece of a line.</summary>
public enum TextUnit
{
    Line,
    Word,
    Letter,
}

/// <summary>
/// The piece-by-piece motion of one line at one moment: which animator, by what pieces, and how
/// far through arriving (<paramref name="Enter"/>) and leaving (<paramref name="Exit"/>) the line
/// as a whole is, each 0 to 1 with no easing yet. The painter asks <see cref="KineticText.State"/>
/// where each piece is.
/// </summary>
public sealed record TextMotion(TextAnimator Animator, TextUnit Unit, double Enter, double Exit);

/// <summary>
/// Where one piece (a word or letter) of a line is at one moment. <paramref name="X"/>,
/// <paramref name="Y"/> and <paramref name="Blur"/> are in ems of the line's own letter size, so
/// the motion looks the same on a title and a footnote. <paramref name="Scale"/> is about the
/// piece's own centre. <paramref name="Reveal"/> is how much of the piece, from its left, is
/// uncovered (1: all of it).
/// </summary>
public readonly record struct UnitState(double Opacity, double X, double Y, double Scale, double Blur, double Reveal)
{
    public static readonly UnitState Rest = new(1, 0, 0, 1, 0, 1);

    public static readonly UnitState Hidden = new(0, 0, 0, 1, 0, 1);
}

/// <summary>
/// Kinetic text (Phase 19): words and letters that arrive one after another, each with its own
/// spring, blur or wipe. It's a pure function, like everything in the plan: the same moment
/// always gives the same pieces in the same places, so a slow PC makes the same video and the
/// tests can check a frame without drawing it.
/// </summary>
public static class KineticText
{
    /// <summary>
    /// How far apart the pieces start, as a fraction of the line's own move: letters ripple
    /// quickly, words more slowly. A long line squeezes its gaps so it never takes more than
    /// twice as long as a short one.
    /// </summary>
    public static double Stagger(TextUnit unit, int count)
    {
        if (count <= 1 || unit == TextUnit.Line) return 0;
        var preferred = unit == TextUnit.Letter ? 0.07 : 0.18;
        return Math.Min(preferred, 1.0 / (count - 1));
    }

    /// <summary>
    /// Where piece <paramref name="index"/> of <paramref name="count"/> is.
    /// <paramref name="fromCentre"/> is how far the piece's middle is from the middle of its
    /// line, in ems (the tracking expand moves each letter out from there).
    /// </summary>
    public static UnitState State(TextMotion motion, int index, int count, double fromCentre = 0)
    {
        count = Math.Max(1, count);
        index = Math.Clamp(index, 0, count - 1);
        var stagger = Stagger(motion.Unit, count);
        var span = 1 + stagger * (count - 1);
        var p = Easing.Clamp01(Easing.Clamp01(motion.Enter) * span - stagger * index);
        // They leave together, a little quicker and with half the ripple.
        var q = Easing.Clamp01(Easing.Clamp01(motion.Exit) * (1 + stagger / 2 * (count - 1)) - stagger / 2 * index);
        if (p <= 0 || q >= 1) return UnitState.Hidden;

        double opacity, x = 0, y = 0, scale = 1, blur = 0, reveal = 1;
        switch (motion.Animator)
        {
            case TextAnimator.Rise:
                opacity = Easing.Smooth(p * 2.2);
                y = (1 - Easing.Spring(p, 0.62)) * 0.55;
                break;
            case TextAnimator.Settle:
                opacity = Easing.Clamp01(p * 3);
                scale = 1 + (1 - Easing.Spring(p, 0.5)) * 0.7;
                blur = (1 - Easing.OutCubic(p)) * 0.1;
                break;
            case TextAnimator.Blur:
                opacity = Easing.OutCubic(p);
                scale = 1 + 0.08 * (1 - Easing.OutCubic(p));
                blur = (1 - Easing.OutCubic(p)) * 0.22;
                break;
            case TextAnimator.Slide:
                opacity = Easing.Clamp01(p * 4);
                x = -(1 - Easing.Spring(p, 0.72)) * 0.9;
                reveal = Easing.OutCubic(p * 1.15);
                break;
            case TextAnimator.Track:
                opacity = Easing.OutCubic(p);
                x = -fromCentre * 0.22 * (1 - Easing.OutExpo(p));
                blur = (1 - Easing.OutCubic(p)) * 0.12;
                break;
            case TextAnimator.Pop:
                opacity = Easing.Clamp01(p * 4);
                scale = Math.Max(0.01, Easing.Spring(p, 0.45));
                y = (1 - p) * (1 - p) * 0.35;
                break;
            case TextAnimator.Wipe:
                opacity = 1;
                reveal = Easing.Smooth(p);
                break;
            case TextAnimator.Reveal:
                opacity = 1;
                reveal = Easing.Bezier(p, 0.45, 0, 0.2, 1);
                blur = (1 - Easing.OutCubic(p)) * 0.04;
                break;
            case TextAnimator.Trace:
                // The first 60 % traces the outlines; the fill comes up over the last half, overlapping a little.
                reveal = Easing.Bezier(Easing.Clamp01(p / 0.6), 0.4, 0, 0.3, 1);
                opacity = Easing.Smooth((p - 0.5) / 0.5);
                break;
            case TextAnimator.Shutter:
                opacity = Easing.Clamp01(p * 6);
                x = (index % 2 == 0 ? -1 : 1) * (1 - Easing.OutExpo(p)) * 1.4;
                break;
            default:
                opacity = Easing.OutCubic(p);
                break;
        }

        if (q > 0)
        {
            var gone = Easing.InCubic(q);
            opacity *= 1 - gone;
            switch (motion.Animator)
            {
                case TextAnimator.Rise or TextAnimator.Pop:
                    y -= gone * 0.4;
                    break;
                case TextAnimator.Settle:
                    scale *= 1 + 0.1 * gone;
                    break;
                case TextAnimator.Blur or TextAnimator.Track:
                    blur += gone * 0.2;
                    break;
                case TextAnimator.Slide:
                    x += gone * 0.5;
                    break;
                case TextAnimator.Shutter:
                    x += (index % 2 == 0 ? 1 : -1) * gone * 0.8;
                    break;
                case TextAnimator.Reveal:
                    blur += gone * 0.12;
                    break;
            }
        }
        return new UnitState(Easing.Clamp01(opacity), x, y, scale, blur, Easing.Clamp01(reveal));
    }
}
