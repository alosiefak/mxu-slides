using System.Text.Json.Serialization;
using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Json;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;

namespace MxU.Slides.Core.Branding;

/// <summary>Which corner of the screen the logo sits in.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<LogoCorner>))]
public enum LogoCorner { TopRight, TopLeft, BottomRight, BottomLeft }

/// <summary>How a logo arrives and leaves.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<LogoMotion>))]
public enum LogoMotion
{
    /// <summary>Turns in like a coin, edge-on to face-on, and shrinks away.</summary>
    Spin,

    /// <summary>Grows in from small with a little overshoot, and shrinks away.</summary>
    Zoom,

    /// <summary>Slides in from the nearest side of the screen and back out.</summary>
    Slide,

    /// <summary>Fades in and out, nothing else.</summary>
    Fade,
}

/// <summary>What sits behind the logo so it reads over any picture.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<LogoPlate>))]
public enum LogoPlate
{
    /// <summary>Nothing: right for a logo with a see-through background.</summary>
    None,

    /// <summary>A white rounded card: right for a logo drawn on white.</summary>
    White,

    /// <summary>A dark see-through card: right for a light logo over bright video.</summary>
    Glass,
}

/// <summary>
/// The corner logo's settings (Windows only; the Mac has no twin). <see cref="Logos"/> are the ids
/// of pictures in the media library, shown one after another. <see cref="Size"/> is the logo's
/// height as a share of the screen's height, <see cref="Margin"/> its gap from the corner (a share
/// of the screen's height too), and <see cref="Seconds"/> how long each one stays.
/// </summary>
public sealed record CornerLogoSettings(
    bool On = false,
    IReadOnlyList<string>? Logos = null,
    LogoCorner Corner = LogoCorner.TopRight,
    double Size = CornerLogoSettings.DefaultSize,
    double Margin = CornerLogoSettings.DefaultMargin,
    double Seconds = CornerLogoSettings.DefaultSeconds,
    LogoMotion Motion = LogoMotion.Spin,
    LogoPlate Plate = LogoPlate.None,
    double Opacity = 1)
{
    public const double DefaultSize = 0.13;
    public const double MinimumSize = 0.05;
    public const double MaximumSize = 0.4;
    public const double DefaultMargin = 0.035;
    public const double DefaultSeconds = 12;
    public const double MinimumSeconds = 4;
    public const double MaximumSeconds = 600;

    public static readonly CornerLogoSettings Default = new();

    /// <summary>The logos' media ids, never null.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Ids => Logos ?? [];

    /// <summary>True when the two say the same thing (a record's own == would compare the two lists by identity, not by what is in them).</summary>
    public bool Matches(CornerLogoSettings other) => this with { Logos = null } == other with { Logos = null } && Ids.SequenceEqual(other.Ids);

    /// <summary>The same settings with every number kept in range and no logo listed twice.</summary>
    public CornerLogoSettings Tidied() => this with
    {
        Logos = Ids.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList(),
        Size = Kept(Size, MinimumSize, MaximumSize, DefaultSize),
        Margin = Kept(Margin, 0, 0.2, DefaultMargin),
        Seconds = Kept(Seconds, MinimumSeconds, MaximumSeconds, DefaultSeconds),
        Opacity = Kept(Opacity, 0.2, 1, 1),
    };

    private static double Kept(double value, double low, double high, double fallback) =>
        double.IsFinite(value) ? Math.Round(Math.Clamp(value, low, high), 3) : fallback;
}

/// <summary>
/// Builds the corner logo: a small picture in a corner of the screen that arrives with a flourish,
/// breathes gently while it stays, and leaves before the next one arrives. It is built as an
/// ordinary <see cref="Overlay"/> held only in memory, so the overlay engine animates it and every
/// output draws it, a key feed for a video switcher included. Nothing here is saved to the library.
/// </summary>
public static class CornerLogos
{
    /// <summary>The Windows extras folder the settings are kept in, and the one file's name.</summary>
    public const string ExtrasKind = "corner-logo";
    public const string ExtrasOwner = "settings";

    public const double EnterSeconds = 0.9;
    public const double ExitSeconds = 0.5;

    /// <summary>How long one breath (a slow swell and back) takes, and the rest between breaths.</summary>
    public const double BreathSeconds = 2.4;
    public const double RestSeconds = 1.6;

    /// <summary>The next logo's place in the list, going round; 0 when the list is empty.</summary>
    public static int Next(int index, int count) => count <= 0 ? 0 : (Math.Max(index, -1) + 1) % count;

    /// <summary>
    /// Where the logo goes on a canvas: <see cref="CornerLogoSettings.Size"/> tall, as wide as the
    /// picture's shape makes it (never more than a third of the canvas), tucked into its corner.
    /// </summary>
    public static SceneRect Frame(CornerLogoSettings settings, double aspect, SceneSize canvas)
    {
        var shape = double.IsFinite(aspect) && aspect > 0.05 ? aspect : 1;
        var height = canvas.Height * settings.Size;
        var width = height * shape;
        var widest = canvas.Width / 3;
        if (width > widest)
        {
            width = widest;
            height = width / shape;
        }
        // A card reaches a little past the picture, so the picture moves in by that much and the card keeps the gap.
        var margin = canvas.Height * settings.Margin + PlatePadding(settings, height);
        var x = settings.Corner is LogoCorner.TopLeft or LogoCorner.BottomLeft ? margin : canvas.Width - margin - width;
        var y = settings.Corner is LogoCorner.TopLeft or LogoCorner.TopRight ? margin : canvas.Height - margin - height;
        return new SceneRect(Math.Round(x, 1), Math.Round(y, 1), Math.Round(width, 1), Math.Round(height, 1));
    }

    /// <summary>How far a card reaches past the picture on every side (nothing without a card).</summary>
    public static double PlatePadding(CornerLogoSettings settings, double pictureHeight) =>
        settings.Plate == LogoPlate.None ? 0 : Math.Round(pictureHeight * 0.12, 1);

    /// <summary>The picture's width over its height, or 1 when the library doesn't know its size.</summary>
    public static double AspectOf(MediaItem logo) =>
        logo is { PixelWidth: > 0, PixelHeight: > 0 } ? (double)logo.PixelWidth.Value / logo.PixelHeight.Value : 1;

    /// <summary>
    /// One logo as an overlay for <paramref name="canvas"/>. <paramref name="id"/> must be new each
    /// time a logo goes up: the one leaving and the one arriving are both on the screen for a moment.
    /// </summary>
    public static Overlay Overlay(CornerLogoSettings settings, MediaItem logo, SceneSize canvas, string id)
    {
        settings = settings.Tidied();
        var frame = Frame(settings, AspectOf(logo), canvas);
        var objects = new List<SlideObject>();
        if (settings.Plate != LogoPlate.None)
        {
            var pad = PlatePadding(settings, frame.Height);
            objects.Add(new SlideObject
            {
                Id = "plate", Name = "Logo card", ObjectKind = SlideObjectKind.Shape, ShapeKind = ShapeKind.RoundedRectangle,
                CornerRadius = Math.Round(frame.Height * 0.16, 1),
                X = frame.X - pad, Y = frame.Y - pad, Width = frame.Width + 2 * pad, Height = frame.Height + 2 * pad,
                Opacity = settings.Opacity,
                Fill = new ObjectFill { FillKind = FillKind.Solid, ColorHex = settings.Plate == LogoPlate.White ? "#FFFFFFF2" : "#0B1020A6" },
                Shadow = new ObjectShadow { ColorHex = "#00000066", BlurRadius = Math.Round(frame.Height * 0.12, 1), OffsetX = 0, OffsetY = Math.Round(frame.Height * 0.03, 1) },
            });
        }
        objects.Add(new SlideObject
        {
            Id = "logo", Name = logo.Name, ObjectKind = SlideObjectKind.Media, MediaId = logo.Id, MediaScaleMode = MediaScaleMode.Fit,
            X = frame.X, Y = frame.Y, Width = frame.Width, Height = frame.Height, Opacity = settings.Opacity, Loops = true,
        });

        // The same moves on the card and the picture, so they travel as one piece.
        var order = new List<string>();
        var breaths = Breaths(settings.Seconds);
        for (var index = 0; index < objects.Count; index++)
        {
            var o = objects[index];
            var first = index == 0;
            var steps = new List<AnimationStep> { Enter(settings, o) };
            for (var breath = 0; breath < breaths; breath++)
            {
                steps.Add(new AnimationStep
                {
                    Id = $"{o.Id}-breath-{breath}", Kind = AnimationKind.Emphasis, Animation = StepAnimation.Pulse,
                    Trigger = first ? AnimationTrigger.AfterPrevious : AnimationTrigger.WithPrevious,
                    DelaySeconds = first ? RestSeconds : 0, DurationSeconds = BreathSeconds, Ramp = AnimationRamp.None, Amount = 1.07,
                });
            }
            steps.Add(Exit(settings, o, first));
            o.AnimationSteps = steps;
        }
        // Play order: both arrive together, then each breath on both, then both leave.
        var perObject = objects.Select(o => o.AnimationSteps!).ToList();
        for (var step = 0; step < perObject[0].Count; step++)
            order.AddRange(perObject.Select(steps => steps[step].Id));

        return new Overlay { Id = id, Name = "Corner logo", Objects = objects, AnimationOrder = order, Layer = LayerKind.Overlays.Raw() };
    }

    /// <summary>How many breaths fit while a logo stays (none in a very short stay; at most thirty).</summary>
    public static int Breaths(double seconds) =>
        Math.Clamp((int)Math.Floor((seconds - EnterSeconds - ExitSeconds) / (BreathSeconds + RestSeconds)), 0, 30);

    private static AnimationStep Enter(CornerLogoSettings settings, SlideObject o)
    {
        var step = new AnimationStep
        {
            Id = $"{o.Id}-in", Kind = AnimationKind.In, Trigger = AnimationTrigger.WithPrevious,
            DurationSeconds = EnterSeconds, Ramp = AnimationRamp.Out, WithFade = true, Animation = StepAnimation.Scale,
        };
        switch (settings.Motion)
        {
            case LogoMotion.Spin:
                // A custom start: edge-on, a little small and tipped; the engine turns it to face us.
                var start = MxuJson.Clone(o);
                start.AnimationSteps = null;
                start.Swing = 88;
                start.RotationDegrees = -25;
                Shrink(start, 0.55);
                step.FromObject = start;
                break;
            case LogoMotion.Zoom:
                step.FromScale = 0.3;
                break;
            case LogoMotion.Slide:
                step.Animation = StepAnimation.Move;
                step.Edge = SideOf(settings.Corner);
                break;
            default:
                step.Animation = StepAnimation.Fade;
                step.WithFade = null;
                break;
        }
        return step;
    }

    private static AnimationStep Exit(CornerLogoSettings settings, SlideObject o, bool first)
    {
        var step = new AnimationStep
        {
            Id = $"{o.Id}-out", Kind = AnimationKind.Out, Trigger = first ? AnimationTrigger.OnDismiss : AnimationTrigger.WithPrevious,
            DurationSeconds = ExitSeconds, Ramp = AnimationRamp.In, WithFade = true, Animation = StepAnimation.Scale, FromScale = 0.4,
        };
        switch (settings.Motion)
        {
            case LogoMotion.Slide:
                step.Animation = StepAnimation.Move;
                step.Edge = SideOf(settings.Corner);
                step.FromScale = null;
                break;
            case LogoMotion.Fade:
                step.Animation = StepAnimation.Fade;
                step.WithFade = null;
                step.FromScale = null;
                break;
        }
        return step;
    }

    private static AnimationEdge SideOf(LogoCorner corner) =>
        corner is LogoCorner.TopLeft or LogoCorner.BottomLeft ? AnimationEdge.Left : AnimationEdge.Right;

    /// <summary>Makes an object smaller about its own centre.</summary>
    private static void Shrink(SlideObject o, double factor)
    {
        double w = o.Width ?? 0, h = o.Height ?? 0;
        o.X = (o.X ?? 0) + w * (1 - factor) / 2;
        o.Y = (o.Y ?? 0) + h * (1 - factor) / 2;
        o.Width = w * factor;
        o.Height = h * factor;
    }
}
