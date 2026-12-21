namespace MxU.Slides.Core.Openers;

/// <summary>The kinds of floating light a look can scatter over its background.</summary>
public enum ParticleKind
{
    None,

    /// <summary>Big soft out-of-focus discs drifting slowly, as from a lens.</summary>
    Bokeh,

    /// <summary>Small warm sparks rising and flickering.</summary>
    Embers,

    /// <summary>White flakes falling and swaying.</summary>
    Snow,

    /// <summary>Tiny faint motes floating in the light.</summary>
    Dust,
}

/// <summary>
/// One particle at one moment. <paramref name="X"/> and <paramref name="Y"/> are fractions of
/// the picture's width and height (its middle); <paramref name="Radius"/> is a fraction of the
/// height; <paramref name="Colour"/> picks one of the palette's colours (0 deepest to 3 the
/// highlight; −1 white).
/// </summary>
public readonly record struct Particle(double X, double Y, double Radius, double Opacity, int Colour);

/// <summary>
/// A field of particles (Phase 19): bokeh, embers, snow or dust. It's <b>deterministic</b>:
/// every particle is made from a seeded random sequence, and where it is depends only on the
/// background's phase (0 to 1, once round its loop). So frame N is always the same, and because
/// each particle makes a whole number of trips per turn, the field comes round exactly with the
/// background: a loop stays seamless.
/// </summary>
public static class ParticleField
{
    /// <summary>How many of each kind: enough to feel full, few enough to cost almost nothing.</summary>
    public static int CountOf(ParticleKind kind) => kind switch
    {
        ParticleKind.Bokeh => 26,
        ParticleKind.Embers => 70,
        ParticleKind.Snow => 110,
        ParticleKind.Dust => 60,
        _ => 0,
    };

    /// <summary>
    /// The field of <paramref name="kind"/> at <paramref name="phase"/> (0–1), made from <paramref name="seed"/>.
    /// <paramref name="turnSeconds"/> is how long one turn of the phase lasts: a short loop's turn is short, so its
    /// particles travel less (bokeh sways in place, embers rise once, flicker slowly) and keep the look's calm speed.
    /// </summary>
    public static IReadOnlyList<Particle> At(ParticleKind kind, double phase, int seed = 7, double turnSeconds = 20)
    {
        var short_ = turnSeconds < 12;
        var count = CountOf(kind);
        if (count == 0) return [];
        phase -= Math.Floor(phase);
        var turn = 2 * Math.PI * phase;
        var random = new SplitMix((ulong)seed * 0x9E3779B97F4A7C15UL + (ulong)kind);
        var field = new Particle[count];
        for (var i = 0; i < count; i++)
        {
            // Every particle takes the same number of draws, so changing one kind's maths never moves another's.
            var (a, b, c, d, e, f) = (random.Next(), random.Next(), random.Next(), random.Next(), random.Next(), random.Next());
            field[i] = kind switch
            {
                // A disc is up to a tenth of the height across, so it travels from fully off one side to fully off the other: never popping at an edge.
                ParticleKind.Bokeh => new Particle(
                    short_ ? 0.02 + 0.96 * a + 0.04 * Math.Sin(turn + b * 6.3) : Wrap(a + (b < 0.5 ? 1 : -1) * phase) * 1.24 - 0.12,
                    0.1 + 0.8 * c + 0.05 * Math.Sin(turn * 2 + e * 6.3),
                    0.03 + 0.07 * d * d,
                    (0.10 + 0.22 * e) * (0.75 + 0.25 * Math.Sin(turn * 3 + f * 6.3)),
                    f < 0.4 ? 3 : f < 0.8 ? 2 : -1),
                ParticleKind.Embers => new Particle(
                    a + 0.02 * Math.Sin(turn * (2 + (int)(c * 3)) + d * 6.3),
                    Wrap(1.05 - b - (short_ ? 1 : 1 + (int)(c * 3)) * phase) * 1.1 - 0.05,
                    0.0025 + 0.004 * d,
                    (0.35 + 0.65 * e) * (0.55 + 0.45 * Math.Sin(turn * (short_ ? 2 + (int)(f * 2) : 5 + (int)(f * 4)) + a * 6.3)),
                    f < 0.7 ? 3 : 2),
                ParticleKind.Snow => new Particle(
                    a + 0.03 * Math.Sin(turn * (1 + (int)(c * 3)) + d * 6.3),
                    Wrap(b + (short_ ? 1 : 1 + (int)(c * 2)) * phase) * 1.1 - 0.05,
                    0.002 + 0.005 * d * d,
                    0.35 + 0.45 * e,
                    -1),
                _ => new Particle(
                    // A sway, not a wrap: a mote near an edge drifts a little way off and back, never flicking across.
                    a + 0.04 * Math.Sin(turn + c * 6.3),
                    b + 0.04 * Math.Cos(turn + d * 6.3),
                    0.0012 + 0.0022 * e,
                    (0.15 + 0.35 * f) * (0.6 + 0.4 * Math.Sin(turn * 2 + e * 6.3)),
                    -1),
            };
        }
        return field;
    }

    private static double Wrap(double x) => x - Math.Floor(x);

    /// <summary>
    /// A tiny random-number maker (SplitMix64) of our own, so the particles are the same on every
    /// PC and in every version of .NET (System.Random's sequence isn't promised to stay the same).
    /// </summary>
    private struct SplitMix(ulong state)
    {
        public double Next()
        {
            state += 0x9E3779B97F4A7C15UL;
            var z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return (z >> 11) * (1.0 / (1UL << 53));
        }
    }
}
