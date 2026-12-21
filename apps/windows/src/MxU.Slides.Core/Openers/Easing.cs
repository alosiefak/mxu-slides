namespace MxU.Slides.Core.Openers;

/// <summary>
/// The curves that make motion feel physical (Phase 19). Each takes how far through a move we
/// are (0 to 1) and says how far along the thing has got (0 to 1, perhaps a little past 1 for
/// an overshoot). All are pure functions, so the plan stays a pure function of time and the
/// tests can check a curve without drawing anything.
/// </summary>
public static class Easing
{
    public static double Clamp01(double x) => double.IsNaN(x) ? 0 : Math.Clamp(x, 0, 1);

    /// <summary>Fast start, gentle stop (a cubic): the default for things arriving.</summary>
    public static double OutCubic(double x)
    {
        x = Clamp01(x);
        return 1 - (1 - x) * (1 - x) * (1 - x);
    }

    /// <summary>Gentle start, fast finish: for things leaving.</summary>
    public static double InCubic(double x)
    {
        x = Clamp01(x);
        return x * x * x;
    }

    /// <summary>Gentle at both ends (smoothstep).</summary>
    public static double Smooth(double x)
    {
        x = Clamp01(x);
        return x * x * (3 - 2 * x);
    }

    /// <summary>Very fast start, very long settle (an exponential): titles in trailers move like this.</summary>
    public static double OutExpo(double x)
    {
        x = Clamp01(x);
        return x >= 1 ? 1 : 1 - Math.Pow(2, -10 * x);
    }

    /// <summary>
    /// A spring let go at 0 and settled at 1: it rushes towards its rest, goes a little past it,
    /// and comes back, as real things do. <paramref name="damping"/> is how quickly the bounce
    /// dies: 1 doesn't overshoot at all, 0.6 overshoots by about a tenth, 0.45 by about a fifth.
    /// <para>
    /// It's the textbook damped spring, x(t) = 1 − e^(−ζωt)(cos ω'(t) + ζω/ω' sin ω'(t)), with its
    /// stiffness chosen so the wobble has died to about 1 % by the end; the last of it is blended
    /// away so the spring is exactly at rest at 1 (a frame must never land a hair off its place).
    /// </para>
    /// </summary>
    public static double Spring(double x, double damping = 0.6)
    {
        x = Clamp01(x);
        var zeta = Math.Clamp(damping, 0.2, 1.0);
        var omega = 4.6 / zeta;
        return Raw(x) + (1 - Raw(1)) * x * x * x * x;

        double Raw(double t)
        {
            if (zeta >= 0.999) return 1 - Math.Exp(-omega * t) * (1 + omega * t);
            var damped = omega * Math.Sqrt(1 - zeta * zeta);
            return 1 - Math.Exp(-zeta * omega * t) * (Math.Cos(damped * t) + zeta * omega / damped * Math.Sin(damped * t));
        }
    }

    /// <summary>
    /// A CSS-style cubic-bezier curve, the "easing" designers pick in After Effects or Figma:
    /// the curve runs from (0, 0) to (1, 1) with control points (<paramref name="x1"/>,
    /// <paramref name="y1"/>) and (<paramref name="x2"/>, <paramref name="y2"/>). A y outside
    /// 0–1 overshoots. The x of a bezier isn't the time, so the time is found first (a few
    /// Newton steps, with halving as a safety net), then its y.
    /// </summary>
    public static double Bezier(double x, double x1, double y1, double x2, double y2)
    {
        x = Clamp01(x);
        if (x is 0 or 1) return x;
        x1 = Clamp01(x1);
        x2 = Clamp01(x2);
        double Curve(double t, double a, double b) => ((1 - 3 * b + 3 * a) * t + (3 * b - 6 * a)) * t * t + 3 * a * t;
        double Slope(double t, double a, double b) => 3 * (1 - 3 * b + 3 * a) * t * t + 2 * (3 * b - 6 * a) * t + 3 * a;
        var guess = x;
        for (var i = 0; i < 8; i++)
        {
            var error = Curve(guess, x1, x2) - x;
            if (Math.Abs(error) < 1e-7) return Curve(guess, y1, y2);
            var slope = Slope(guess, x1, x2);
            if (Math.Abs(slope) < 1e-6) break;
            guess -= error / slope;
        }
        double low = 0, high = 1;
        guess = x;
        for (var i = 0; i < 40; i++)
        {
            var at = Curve(guess, x1, x2);
            if (Math.Abs(at - x) < 1e-7) break;
            if (at < x) low = guess;
            else high = guess;
            guess = (low + high) / 2;
        }
        return Curve(guess, y1, y2);
    }

    /// <summary>The "back out" curve (0.34, 1.56, 0.64, 1): shoots a little past and settles. Pops of colour use it.</summary>
    public static double BackOut(double x) => Bezier(x, 0.34, 1.56, 0.64, 1);
}
