using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Scene;

namespace MxU.Slides.Core.Outputs;

// Phase 23, the stream output: one screen marked as the stream (the wizard sets that up), whose
// picture follows the stream rules (StreamOutput.cs), and the church screens, which leave out what
// is meant for the stream only. The app works out a StreamPlan each time it draws the outputs and
// hands it here; nothing of it is saved (the setup itself is in this PC's settings.json). With no
// plan, every screen draws exactly as before Phase 23.
public sealed partial class OutputConfiguration
{
    private (Guid Screen, StreamPlan Plan)? stream;

    /// <summary>The stream screen while a plan is in force.</summary>
    public Guid? StreamScreenId => stream?.Screen;

    /// <summary>The plan in force (null: no stream set up).</summary>
    public StreamPlan? CurrentStreamPlan => stream?.Plan;

    /// <summary>
    /// The plan for this moment, or none. Called by the app while it draws, so it doesn't raise
    /// <c>StateChanged</c> (that would ask the app to draw again).
    /// </summary>
    public void SetStreamPlan(Guid? screenId, StreamPlan? plan) =>
        stream = screenId is { } id && plan is not null && Screen(id) is not null ? (id, plan) : null;

    /// <summary>The look the stream rules give a screen now (a lower- or side-third design), or null.</summary>
    public string? StreamLookKey(Guid screenId) =>
        stream is { } s && (SliceInfo(screenId)?.ScreenId ?? screenId) == s.Screen ? s.Plan.Stream.Look?.Key : null;

    /// <summary>The stream rules' looks, for <see cref="ActiveLooks"/>: the app builds a scene for each.</summary>
    private void AddStreamLook(Dictionary<string, SlideThemeLook> looks)
    {
        if (stream?.Plan.Stream.Look is { } look) looks[look.Key] = look;
    }

    /// <summary>What a feed does under the plan: the stream's treatment, the church's (every other audience screen), or nothing.</summary>
    private ScreenTreatment? StreamTreatment(OutputFeed feed, out bool isStream)
    {
        isStream = false;
        if (stream is not { } s || feed is not { Kind: OutputFeedKind.Program, ScreenId: { } id }) return null;
        isStream = id == s.Screen;
        return isStream ? s.Plan.Stream : Role(id) == ScreenRole.Audience ? s.Plan.Church : null;
    }

    /// <summary>The stream screen's picture: as its treatment says, over its key colour.</summary>
    private AnimatedScene StreamProgram(OutputFeed feed, AnimatedScene scene, Func<string, AnimatedScene?>? looks, ScreenTreatment treatment, KeyFeedMode mode)
    {
        // A stream screen someone set back to Off in the Screens window keys over blue all the same.
        if (mode == KeyFeedMode.Off) mode = KeyFeedMode.Blue;
        var fill = KeyFeeds.Fill(mode)!.Value;
        if (treatment.Clean)
        {
            var clean = KeyFeeds.Apply(Program(feed, scene, looks), mode);
            foreach (var layer in clean.Layers) layer.IsHidden = true;
            return clean;
        }
        if (treatment.FullScreen || treatment.Corner)
        {
            // Full screen: everything as the church sees it, backgrounds and media opaque. A slide
            // whose words stand on nothing (a theme's background colour is never painted) stands on black.
            var whole = StreamTreatments.Filter(Program(feed, scene, looks), treatment);
            if (!treatment.Corner) return whole;
            whole.Background = fill;
            StreamTreatments.PlaceInCorner(whole);
            return whole;
        }
        var keyed = StreamTreatments.Filter(KeyFeeds.Apply(Program(feed, KeyFeeds.Apply(scene, mode), looks), mode), treatment);
        // A chroma key (blue or green) turns anything part-way between the key colour and the
        // graphics into tinted mush over the camera, so the words stand on solid panels instead.
        // Over black (a luma key) keeps the designs' own soft bands.
        return mode is KeyFeedMode.Blue or KeyFeedMode.Green ? StreamTreatments.Solidify(keyed) : keyed;
    }
}

/// <summary>Applies a <see cref="ScreenTreatment"/> to a scene. Each returns a copy: the same scene object is what the other screens show.</summary>
public static class StreamTreatments
{
    /// <summary>How big the corner picture is: a third of the screen's width.</summary>
    public const double CornerShare = 1.0 / 3;

    /// <summary>Hides what the treatment hides: the Slide layer, media layers, and items by id prefix.</summary>
    public static AnimatedScene Filter(AnimatedScene scene, ScreenTreatment treatment)
    {
        var copy = scene.Copy();
        foreach (var layer in copy.Layers)
        {
            if (treatment.HideSlide && layer.Kind == LayerKind.Slide) layer.IsHidden = true;
            if (layer.Kind is { } kind && treatment.HiddenLayers.Contains(kind)) layer.IsHidden = true;
            if (treatment.HiddenPrefixes.Count > 0)
                layer.Items.RemoveAll(item => treatment.HiddenPrefixes.Any(prefix => item.Id.StartsWith(prefix, StringComparison.Ordinal)));
        }
        return copy;
    }

    /// <summary>The corner the picture is drawn into: bottom right, with a small margin.</summary>
    public static SceneRect CornerFrame(SceneSize canvas)
    {
        var width = canvas.Width * CornerShare;
        var height = width * canvas.Height / canvas.Width;
        var margin = canvas.Height * 0.04;
        return new SceneRect(canvas.Width - margin - width, canvas.Height - margin - height, width, height);
    }

    /// <summary>
    /// Draws every layer but the overlays and alerts small in the corner (the Screen Map's placing,
    /// <see cref="PlacedLayer"/>, does the drawing), so a countdown sits in a box over the camera.
    /// </summary>
    public static void PlaceInCorner(AnimatedScene scene)
    {
        var placed = new PlacedLayer(scene.CanvasSize, [new PlacedLayer.Frame(CornerFrame(scene.CanvasSize))]);
        foreach (var layer in scene.Layers.Where(l => l.Kind is not (LayerKind.Overlays or LayerKind.Alerts)))
            layer.Placed = placed;
        // The box needs a floor of its own, or a countdown's words would stand straight on the key colour.
        scene[LayerKind.VideoInput].Items.Insert(0, new RenderItem
        {
            Id = "stream-corner-floor", Frame = new SceneRect(scene.CanvasSize),
            Content = new ItemContent.Shape(new ShapeStyle(SceneShapeKind.Rect, new SceneFill.Solid(SceneColor.Black))),
        });
    }

    /// <summary>The colour of the solid panel the stream's words stand on over a chroma key: near-black, fully opaque.</summary>
    public static readonly SceneColor PanelColor = new(14 / 255.0, 14 / 255.0, 18 / 255.0);

    /// <summary>The id every stream panel starts with.</summary>
    public const string PanelPrefix = "stream-panel-";

    /// <summary>
    /// Over a chroma key, every pixel must be either the pure key colour or solid graphics: a
    /// part-transparent band fading into the key colour becomes half-keyed, tinted mush over the
    /// camera. So on the Slide, Overlays and Alerts layers: the big soft bands a design puts
    /// behind its words (part-transparent shapes as wide as the screen, or nearly half its height)
    /// go, and each group of things close together gets one solid near-black panel under it,
    /// padded so text edges, shadows and glows land on the panel, never on the key colour. The
    /// panel's edges are on whole pixels and its corners square, so even its own edge doesn't blend.
    /// The church logo keeps its own look (it sits alone in its corner).
    /// </summary>
    public static AnimatedScene Solidify(AnimatedScene scene)
    {
        var copy = scene.Copy();
        var n = 0;
        foreach (var layer in copy.Layers.Where(l => !l.IsHidden && Panelled(l.Kind)))
            SolidifyItems(layer.Items, item => item.Render, item => item, layer.Id, scene.CanvasSize, ref n);
        return copy;
    }

    /// <summary>As <see cref="Solidify(AnimatedScene)"/>, for a still (the wizard's samples); changes the scene given.</summary>
    public static RenderScene Solidify(RenderScene scene)
    {
        var n = 0;
        foreach (var layer in scene.Layers.Where(l => Panelled(l.Kind)))
            SolidifyItems(layer.Items, item => item, item => item, layer.Id, scene.CanvasSize, ref n);
        return scene;
    }

    private static bool Panelled(LayerKind? kind) => kind is LayerKind.Slide or LayerKind.Overlays or LayerKind.Alerts;

    private static void SolidifyItems<T>(List<T> items, Func<T, RenderItem> render, Func<RenderItem, T> wrap, string layerId, SceneSize canvas, ref int n)
    {
        var pad = Math.Round(canvas.Height * 28 / 1080);
        items.RemoveAll(item => IsSoftBand(render(item), canvas));
        var groups = new List<(SceneRect Rect, int First)>();
        for (var i = 0; i < items.Count; i++)
        {
            var item = render(items[i]);
            if (item.Id.StartsWith(StreamPlanner.LogoPrefix, StringComparison.Ordinal) || !Draws(item)) continue;
            groups.Add((Grow(item.Frame, pad), i));
        }
        // Things close together share one panel (a lyric and its reference, a strap's name and title).
        MergeAll(groups);
        // Under each group, in the order its first item was drawn, highest first so the indices hold.
        foreach (var (rect, first) in groups.OrderByDescending(g => g.First))
        {
            var snapped = Snap(rect, canvas);
            if (snapped.Width < 1 || snapped.Height < 1) continue;
            items.Insert(first, wrap(new RenderItem
            {
                Id = $"{PanelPrefix}{layerId}-{n++}", Frame = snapped,
                Content = new ItemContent.Shape(new ShapeStyle(SceneShapeKind.Rect, new SceneFill.Solid(PanelColor))),
            }));
        }
    }

    /// <summary>Groups that have grown into each other become one.</summary>
    private static void MergeAll(List<(SceneRect Rect, int First)> groups)
    {
        for (var a = 0; a < groups.Count; a++)
            for (var b = a + 1; b < groups.Count; b++)
            {
                if (!Touches(groups[a].Rect, groups[b].Rect)) continue;
                groups[a] = (Union(groups[a].Rect, groups[b].Rect), Math.Min(groups[a].First, groups[b].First));
                groups.RemoveAt(b);
                b = a;
            }
    }

    /// <summary>A design's soft band: a shape that isn't solid all over, as wide as the screen or nearly half as high.</summary>
    public static bool IsSoftBand(RenderItem item, SceneSize canvas) =>
        item.Content is ItemContent.Shape shape && !IsSolid(item, shape.Style.Fill)
        && (item.Frame.Width >= canvas.Width * 0.6 || item.Frame.Height >= canvas.Height * 0.4);

    private static bool IsSolid(RenderItem item, SceneFill fill) => item.Opacity >= 1 && item.BlurRadius <= 0 && fill switch
    {
        SceneFill.Solid solid => solid.Color.Alpha >= 1,
        SceneFill.LinearGradient gradient => gradient.Stops.All(stop => stop.Color.Alpha >= 1),
        SceneFill.Media => true,
        _ => false,
    };

    /// <summary>Whether an item puts anything on the screen (an empty text box doesn't).</summary>
    private static bool Draws(RenderItem item) => item.Opacity > 0 && item.Frame.Width > 0 && item.Frame.Height > 0 && item.Content switch
    {
        ItemContent.Text text => !string.IsNullOrWhiteSpace(text.Styled.String),
        ItemContent.Shape shape => shape.Style.Fill is not SceneFill.NoFill || shape.Style.Stroke is not null,
        _ => true,
    };

    private static SceneRect Grow(SceneRect r, double by) => new(r.X - by, r.Y - by, r.Width + by * 2, r.Height + by * 2);

    private static bool Touches(SceneRect a, SceneRect b) =>
        a.X <= b.X + b.Width && b.X <= a.X + a.Width && a.Y <= b.Y + b.Height && b.Y <= a.Y + a.Height;

    private static SceneRect Union(SceneRect a, SceneRect b)
    {
        double x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
        return new SceneRect(x, y, Math.Max(a.X + a.Width, b.X + b.Width) - x, Math.Max(a.Y + a.Height, b.Y + b.Height) - y);
    }

    /// <summary>On whole pixels (outwards), inside the canvas.</summary>
    private static SceneRect Snap(SceneRect r, SceneSize canvas)
    {
        double x0 = Math.Max(0, Math.Floor(r.X)), y0 = Math.Max(0, Math.Floor(r.Y));
        double x1 = Math.Min(canvas.Width, Math.Ceiling(r.X + r.Width)), y1 = Math.Min(canvas.Height, Math.Ceiling(r.Y + r.Height));
        return new SceneRect(x0, y0, x1 - x0, y1 - y0);
    }

    /// <summary>The church's picture: the treatment's hiding, and words alone over black for Plain.</summary>
    public static AnimatedScene Church(AnimatedScene scene, ScreenTreatment treatment)
    {
        var shown = Filter(scene, treatment);
        return treatment.Plain ? KeyFeeds.Apply(shown, KeyFeedMode.Black) : shown;
    }
}
