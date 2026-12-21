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
        return StreamTreatments.Filter(KeyFeeds.Apply(Program(feed, KeyFeeds.Apply(scene, mode), looks), mode), treatment);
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

    /// <summary>The church's picture: the treatment's hiding, and words alone over black for Plain.</summary>
    public static AnimatedScene Church(AnimatedScene scene, ScreenTreatment treatment)
    {
        var shown = Filter(scene, treatment);
        return treatment.Plain ? KeyFeeds.Apply(shown, KeyFeedMode.Black) : shown;
    }
}
