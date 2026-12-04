using MxU.Slides.Core.Model;

namespace MxU.Slides.Core.Scene;

/// <summary>
/// Which live overlays a new one would land on top of. Several overlays at once is a feature
/// (a LIVE bug in a corner plus a name along the bottom), but two that share the same part of
/// the screen just show through each other. So an overlay going up takes down the live ones it
/// collides with, and leaves the rest alone.
/// <para>
/// "Collide" is decided from what each overlay really draws: the boxes of its visible objects,
/// never the whole canvas. An overlay is a full-canvas document, so comparing canvases would
/// make every pair collide.
/// </para>
/// <para>
/// A picture is the one thing whose box says too much. A motion template's overlay is a single
/// picture the size of the whole canvas, clear everywhere except the strap it draws, so by its box
/// it collided with everything and took a LIVE tag in the far corner down with it (seen on the
/// church TV, 2026-12-04). The app can therefore say which part of a picture really has something
/// in it (<see cref="DrawnPart"/>), and only that part counts.
/// </para>
/// Windows-only: the Mac stacks them. Nothing is written to a document, so the Mac never sees it.
/// </summary>
public static class OverlayCollisions
{
    /// <summary>
    /// How far two boxes may run into each other and still count as apart, as a share of the
    /// canvas's shorter side (about 16 px on a 1080 canvas): a hairline or a soft edge brushing
    /// a neighbour is not a collision.
    /// </summary>
    public const double Sliver = 0.015;

    /// <summary>
    /// The part of a picture that isn't see-through: <paramref name="Box"/> in shares (0 to 1) of the
    /// picture, and the picture's shape, <paramref name="Aspect"/> = width ÷ height.
    /// </summary>
    public readonly record struct DrawnPart(SceneSourceRect Box, double Aspect);

    /// <summary>
    /// The boxes of everything <paramref name="overlay"/> draws: no hidden or fully see-through
    /// objects, no empty text boxes, no mattes (a matte is only the edge another object is cut
    /// by), and an object clipped to a matte counts only where the matte lets it show.
    /// With <paramref name="drawnPart"/>, a picture counts only where it isn't see-through.
    /// </summary>
    /// <param name="drawnPart">For a picture object, the part of its picture that has something in it; null when unknown (its whole box counts).</param>
    public static List<SceneRect> VisibleRects(Overlay overlay, SceneSize? canvas = null, Func<SlideObject, DrawnPart?>? drawnPart = null)
    {
        var size = canvas ?? SceneSize.Hd;
        var wiring = SlideSceneBuilder.MaskWiring(overlay.Objects);
        var byId = new Dictionary<string, SlideObject>();
        foreach (var o in overlay.Objects) byId[o.Id] = o;
        var rects = new List<SceneRect>();
        foreach (var o in overlay.Objects)
        {
            if (o.Hidden == true || (o.Opacity ?? 1) <= 0.01 || wiring.Mattes.Contains(o.Id) || !Draws(o)) continue;
            var rect = Bounds(o, size);
            if (drawnPart is not null && o.ObjectKind == SlideObjectKind.Media && (o.RotationDegrees ?? 0) % 360 == 0 && drawnPart(o) is { } part)
                rect = Drawn(SlideSceneBuilder.Frame(o, null, size), part, o.MediaScaleMode);
            // Clipped inside a matte: only the part within the matte shows. (Cut *out* by one, it keeps its own box.)
            if (wiring.MaskedBy.TryGetValue(o.Id, out var mask) && !mask.Out && byId.TryGetValue(mask.Matte, out var matte))
                rect = Intersection(rect, Bounds(matte, size));
            rect = Intersection(rect, new SceneRect(size)); // what hangs off the canvas isn't seen
            if (rect.Width > 0 && rect.Height > 0) rects.Add(rect);
        }
        return rects;
    }

    /// <summary>How see-through a pixel may be and still count as drawn: under a tenth is the faint far edge of a glow or a shadow.</summary>
    public const byte DrawnAlpha = 26;

    /// <summary>
    /// The box around the pixels of a picture that aren't see-through, from its pixels as four bytes
    /// each with alpha last (BGRA or RGBA), row after row. A picture with nothing in it gives an empty box.
    /// </summary>
    public static DrawnPart DrawnPartOf(ReadOnlySpan<byte> pixels, int width, int height)
    {
        var aspect = height > 0 ? (double)width / height : 0;
        if (width <= 0 || height <= 0 || pixels.Length < width * height * 4) return new DrawnPart(new SceneSourceRect(0, 0, 1, 1), aspect);
        var (left, top, right, bottom) = (width, height, -1, -1);
        for (var y = 0; y < height; y++)
        {
            var row = pixels.Slice(y * width * 4, width * 4);
            for (var x = 0; x < width; x++)
            {
                if (row[x * 4 + 3] < DrawnAlpha) continue;
                if (x < left) left = x;
                if (x > right) right = x;
                if (y < top) top = y;
                bottom = y;
            }
        }
        if (right < 0) return new DrawnPart(new SceneSourceRect(0, 0, 0, 0), aspect);
        return new DrawnPart(new SceneSourceRect((double)left / width, (double)top / height, (double)(right - left + 1) / width, (double)(bottom - top + 1) / height), aspect);
    }

    /// <summary>True when the two overlays draw over the same part of the screen by more than a sliver.</summary>
    public static bool Collide(Overlay a, Overlay b, SceneSize? canvas = null, Func<SlideObject, DrawnPart?>? drawnPart = null)
    {
        var size = canvas ?? SceneSize.Hd;
        return Collide(VisibleRects(a, size, drawnPart), VisibleRects(b, size, drawnPart), size);
    }

    /// <summary>
    /// The ids of the overlays in <paramref name="live"/> that <paramref name="incoming"/> would
    /// cover or be covered by. Never the incoming overlay itself (putting it up again replays it).
    /// </summary>
    public static List<string> CollidingWith(Overlay incoming, IEnumerable<Overlay> live, SceneSize? canvas = null,
        Func<SlideObject, DrawnPart?>? drawnPart = null)
    {
        var size = canvas ?? SceneSize.Hd;
        var mine = VisibleRects(incoming, size, drawnPart);
        var hits = new List<string>();
        if (mine.Count == 0) return hits;
        foreach (var other in live)
            if (other.Id != incoming.Id && Collide(mine, VisibleRects(other, size, drawnPart), size))
                hits.Add(other.Id);
        return hits;
    }

    private static bool Collide(List<SceneRect> a, List<SceneRect> b, SceneSize canvas)
    {
        var sliver = Math.Min(canvas.Width, canvas.Height) * Sliver;
        foreach (var ra in a)
            foreach (var rb in b)
            {
                var both = Intersection(ra, rb);
                if (both.Width > sliver && both.Height > sliver) return true;
            }
        return false;
    }

    /// <summary>Does this object put anything on screen? An empty text box with no fill doesn't; nor does a shape with neither fill nor outline.</summary>
    private static bool Draws(SlideObject o)
    {
        var filled = o.Fill is { } fill && fill.FillKind != FillKind.None;
        var outlined = o.Stroke is { Width: > 0 };
        return o.ObjectKind switch
        {
            SlideObjectKind.Text => filled || outlined || !string.IsNullOrWhiteSpace(o.Text) || o.TextLink is not null,
            SlideObjectKind.Shape => filled || outlined || !string.IsNullOrWhiteSpace(o.Text),
            _ => true, // a picture, a video or a camera fills its box
        };
    }

    /// <summary>
    /// Where the drawn part of a picture lands on the canvas: the picture is placed in the object's
    /// box the way the renderer places it (fitted whole, filling and cropped, or stretched), and the
    /// part is taken from that. Scale and Blur fills the box with a blurred copy, so the whole box counts.
    /// </summary>
    internal static SceneRect Drawn(SceneRect frame, DrawnPart part, MediaScaleMode? mode)
    {
        if (mode == MediaScaleMode.ScaleAndBlur || frame.Width <= 0 || frame.Height <= 0) return frame;
        var (w, h) = (frame.Width, frame.Height);
        if (mode != MediaScaleMode.Stretch && part.Aspect > 0)
        {
            // Fit: as big as goes in the box. Fill (the default): as small as covers it.
            var wide = frame.Height * part.Aspect;
            w = mode == MediaScaleMode.Fit ? Math.Min(frame.Width, wide) : Math.Max(frame.Width, wide);
            h = w / part.Aspect;
        }
        var (x, y) = (frame.X + (frame.Width - w) / 2, frame.Y + (frame.Height - h) / 2);
        var box = part.Box;
        return Intersection(new SceneRect(x + box.X * w, y + box.Y * h, box.Width * w, box.Height * h), frame);
    }

    /// <summary>An object's box on the canvas; turned, the upright box that holds it.</summary>
    private static SceneRect Bounds(SlideObject o, SceneSize canvas)
    {
        var frame = SlideSceneBuilder.Frame(o, null, canvas);
        var degrees = o.RotationDegrees ?? 0;
        if (degrees % 180 == 0) return frame;
        var radians = degrees * Math.PI / 180;
        var (cos, sin) = (Math.Abs(Math.Cos(radians)), Math.Abs(Math.Sin(radians)));
        var (w, h) = (frame.Width * cos + frame.Height * sin, frame.Width * sin + frame.Height * cos);
        return new SceneRect(frame.X + (frame.Width - w) / 2, frame.Y + (frame.Height - h) / 2, w, h);
    }

    private static SceneRect Intersection(SceneRect a, SceneRect b)
    {
        var (x, y) = (Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        return new SceneRect(x, y, Math.Max(0, Math.Min(a.Right, b.Right) - x), Math.Max(0, Math.Min(a.Bottom, b.Bottom) - y));
    }
}
