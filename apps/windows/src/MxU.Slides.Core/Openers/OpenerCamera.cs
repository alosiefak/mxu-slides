namespace MxU.Slides.Core.Openers;

/// <summary>
/// The camera on a frame (Phase 19): how far it has pushed in (<paramref name="Zoom"/>, 1 for
/// none) and drifted (<paramref name="X"/>, <paramref name="Y"/>, fractions of the picture's
/// height). The painter moves its three layers by different amounts (<see cref="Layer"/>), the
/// way a real camera move shows depth: the far background least, the words most.
/// </summary>
public sealed record OpenerCamera(double Zoom, double X, double Y)
{
    public static readonly OpenerCamera Still = new(1, 0, 0);

    /// <summary>How deep each layer is: 1 moves fully with the camera, 0 stays put.</summary>
    public const double BackgroundDepth = 0.35, PictureDepth = 0.65, WordsDepth = 1;

    /// <summary>The camera as a layer <paramref name="depth"/> deep sees it.</summary>
    public OpenerCamera Layer(double depth) => new(1 + (Zoom - 1) * depth, X * depth, Y * depth);

    public bool IsStill => Zoom == 1 && X == 0 && Y == 0;

    /// <summary>
    /// The camera <paramref name="seconds"/> into a video <paramref name="length"/> long: a
    /// steady push (<paramref name="push"/>, reached at the end), plus a drift that goes round once
    /// per turn of the background (<paramref name="phase"/>), so a loop's camera comes back too.
    /// </summary>
    public static OpenerCamera At(double seconds, double length, double phase, double push, double drift)
    {
        var along = length > 0 ? Easing.Clamp01(seconds / length) : 0;
        var turn = 2 * Math.PI * phase;
        // A figure-of-eight, slow and small: the eye reads it as a camera held, not a picture sliding.
        return new OpenerCamera(1 + push * along, drift * Math.Sin(turn), drift * 0.6 * Math.Sin(2 * turn));
    }
}
