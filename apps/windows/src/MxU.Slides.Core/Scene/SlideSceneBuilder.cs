using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;

namespace MxU.Slides.Core.Scene;

/// <summary>
/// Turns a slide, its theme and its presentation into a <see cref="RenderScene"/>.
/// Port of SlideScene/SlideSceneBuilder.swift; animation, paging and masks are
/// not rendered yet, but the composition rules (theme placeholders, design
/// decor, backgrounds carried through arrangements) are the same.
/// </summary>
public static partial class SlideSceneBuilder
{
    public static readonly SceneSize CanvasSize = SceneSize.Hd;

    public static SceneSize CanvasSizeFor(Presentation? presentation) =>
        presentation is { CanvasWidth: > 0 and var w, CanvasHeight: > 0 and var h }
            ? new SceneSize(w, h)
            : CanvasSize;

    public static readonly (string Label, int Width, int Height)[] CanvasPresets =
    [
        ("1080p (1920×1080)", 1920, 1080),
        ("4K UHD (3840×2160)", 3840, 2160),
        ("720p (1280×720)", 1280, 720),
        ("4:3 (1024×768)", 1024, 768),
        ("4:3 (1440×1080)", 1440, 1080),
        ("16:10 (1920×1200)", 1920, 1200),
        ("Vertical (1080×1920)", 1080, 1920),
        ("Square (1080×1080)", 1080, 1080),
    ];

    public static SceneRect DefaultFrame(SlideObjectKind kind, SceneSize? canvas = null)
    {
        var c = canvas ?? CanvasSize;
        return kind == SlideObjectKind.Text
            ? new SceneRect(c.Width * 0.1, c.Height * 0.1, c.Width * 0.8, c.Height * 0.8)
            : new SceneRect(c);
    }

    // MARK: Arrangements

    // Read by the show clock's thread (timelines) as well as the UI thread.
    private static volatile bool emptyRepeatsOnceSetting;

    /// <summary>
    /// "Show a repeated chord-only section once" (the Mac's present.emptyRepeatsOnce, off unless
    /// turned on): the same section played twice in a row with only chords, or nothing, on it
    /// shows once. Every arrangement read below follows it unless told otherwise, as the Mac's
    /// default arguments do. The app sets it from its settings.
    /// </summary>
    public static bool EmptyRepeatsOnce
    {
        get => emptyRepeatsOnceSetting;
        set => emptyRepeatsOnceSetting = value;
    }

    public static List<Slide> ArrangedSlides(Presentation presentation, string? arrangementId = null, bool? emptyRepeatsOnce = null)
    {
        if (string.IsNullOrEmpty(arrangementId)
            || presentation.Arrangements?.FirstOrDefault(a => a.Id == arrangementId) is not { SectionIds.Count: > 0 } arrangement)
            return presentation.Slides;
        return PlayedBlocks(arrangement.SectionIds, presentation, emptyRepeatsOnce).SelectMany(block => block).ToList();
    }

    public static List<List<Slide>> PlayedBlocks(IReadOnlyList<string> sectionIds, Presentation presentation, bool? emptyRepeatsOnce = null)
    {
        var once = emptyRepeatsOnce ?? EmptyRepeatsOnce;
        string? previous = null;
        var blocks = new List<List<Slide>>();
        foreach (var sectionId in sectionIds)
        {
            var slides = presentation.Slides.Where(s => s.SectionId == sectionId).ToList();
            var repeatsEmpty = once && sectionId == previous && slides.All(ShowsNothing);
            previous = sectionId;
            blocks.Add(repeatsEmpty ? [] : slides);
        }
        return blocks;
    }

    public static bool ShowsNothing(Slide slide) =>
        slide.Background is null && slide.BackgroundFill is null
        && (slide.Actions ?? []).Count == 0 && slide.AutoAdvance is null
        && slide.Objects.All(o => o.ObjectKind == SlideObjectKind.Text && string.IsNullOrWhiteSpace(o.Text));

    public static List<int> ArrangementBlockStarts(Presentation presentation, string? arrangementId = null, bool? emptyRepeatsOnce = null)
    {
        var starts = new List<int>();
        if (!string.IsNullOrEmpty(arrangementId)
            && presentation.Arrangements?.FirstOrDefault(a => a.Id == arrangementId) is { SectionIds.Count: > 0 } arrangement)
        {
            var index = 0;
            foreach (var block in PlayedBlocks(arrangement.SectionIds, presentation, emptyRepeatsOnce))
            {
                starts.Add(index);
                index += block.Count;
            }
            return starts;
        }
        var sections = presentation.Sections ?? [];
        string? lastId = null;
        for (var i = 0; i < presentation.Slides.Count; i++)
        {
            var slide = presentation.Slides[i];
            if (slide.SectionId != lastId && slide.SectionId is { } id && sections.Any(s => s.Id == id))
                starts.Add(i);
            lastId = slide.SectionId;
        }
        return starts;
    }

    // MARK: Backgrounds

    public enum BackgroundSourceKind { Slide, Section, Song }

    public readonly record struct BackgroundSource(CueMedia Media, BackgroundSourceKind Kind, string? DeclaredBy);

    public static BackgroundSource? BackgroundSourceFor(Slide slide, Presentation? presentation, string? arrangementId = null)
    {
        if (slide.Background is { MediaId.Length: > 0 } own) return new(own, BackgroundSourceKind.Slide, slide.Id);
        if (presentation is null) return null;
        var sequence = ArrangedSlides(presentation, arrangementId);
        var index = sequence.FindIndex(s => s.Id == slide.Id);
        if (index >= 0)
        {
            for (var i = index - 1; i >= 0; i--)
            {
                var prior = sequence[i];
                if (prior.Background is not { MediaId.Length: > 0 } declared) continue;
                if (LayerKindOf(declared.Layer) == LayerKind.Videos) continue;
                if (declared.Mode == CueMediaMode.UntilReplaced) return new(declared, BackgroundSourceKind.Slide, prior.Id);
                break;
            }
        }
        if (!string.IsNullOrEmpty(slide.SectionId)
            && presentation.Sections?.FirstOrDefault(s => s.Id == slide.SectionId) is { Background: { MediaId.Length: > 0 } sectionBackground })
            return new(sectionBackground, BackgroundSourceKind.Section, slide.SectionId);
        if (presentation.Background is { MediaId.Length: > 0 } song) return new(song, BackgroundSourceKind.Song, null);
        return null;
    }

    public static CueMedia? EffectiveBackground(Slide slide, Presentation? presentation, string? arrangementId = null) =>
        BackgroundSourceFor(slide, presentation, arrangementId)?.Media;

    public static LayerKind LayerKindOf(CueMediaLayer? layer) => layer switch
    {
        CueMediaLayer.StillGraphics => LayerKind.StillGraphics,
        CueMediaLayer.Videos => LayerKind.Videos,
        _ => LayerKind.LoopingVideos,
    };

    // MARK: Themes

    public static Slide? ThemeSlide(Slide slide, Theme? theme)
    {
        if (theme?.Slides is not { Count: > 0 } slides) return null;
        if (!string.IsNullOrEmpty(slide.ThemeSlideName)
            && slides.FirstOrDefault(s => string.Equals(s.Name, slide.ThemeSlideName, StringComparison.OrdinalIgnoreCase)) is { } match)
            return match;
        return slides[0];
    }

    public static SlideObject? Placeholder(Slide themeSlide) =>
        themeSlide.Objects.FirstOrDefault(o => o.ObjectKind == SlideObjectKind.Text);

    public static Dictionary<string, SlideObject> PlaceholderAssignments(IReadOnlyList<SlideObject> objects, Slide? template)
    {
        var assignments = new Dictionary<string, SlideObject>();
        if (template is null) return assignments;
        var placeholders = template.Objects.Where(o => o.ObjectKind == SlideObjectKind.Text).ToList();
        if (placeholders.Count == 0) return assignments;
        var textObjects = objects.Where(o => o.ObjectKind == SlideObjectKind.Text).ToList();
        var claimed = new HashSet<string>();
        foreach (var o in textObjects)
        {
            var match = placeholders.FirstOrDefault(p => string.Equals(p.Name, o.Name, StringComparison.OrdinalIgnoreCase));
            if (match is null) continue;
            assignments[o.Id] = match;
            claimed.Add(match.Id);
        }
        var remaining = new Queue<SlideObject>(placeholders.Where(p => !claimed.Contains(p.Id)));
        foreach (var o in textObjects.Where(o => !assignments.ContainsKey(o.Id)))
            assignments[o.Id] = remaining.Count == 0 ? placeholders[0] : remaining.Dequeue();
        return assignments;
    }

    public static bool HasThemeOverrides(Slide slide) =>
        slide.Objects.Any(o => o.ObjectKind == SlideObjectKind.Text
            && (o.TextStyle is not null || o.X is not null || o.Y is not null || o.Width is not null || o.Height is not null));

    public static void ResetThemeOverrides(Slide slide)
    {
        foreach (var o in slide.Objects.Where(o => o.ObjectKind == SlideObjectKind.Text))
        {
            o.TextStyle = null;
            o.X = o.Y = o.Width = o.Height = null;
        }
    }

    public readonly record struct ComposedEntry(SlideObject Object, bool FromTheme)
    {
        public string Id => FromTheme ? $"theme-{Object.Id}" : Object.Id;
    }

    public static List<ComposedEntry> ComposedStack(IReadOnlyList<SlideObject> objects, Slide? template)
    {
        if (template is null) return objects.Select(o => new ComposedEntry(o, false)).ToList();
        var placeholders = PlaceholderAssignments(objects, template);
        // The slide's photos fill the design's photo spots in reading order: each takes its
        // spot's place in the stack and its look (PhotoSpots.FilledWith).
        var photos = new Dictionary<string, SlideObject>(StringComparer.Ordinal);
        foreach (var (spot, photo) in template.PhotoSpotsOf().Zip(objects.Where(o => o.IsPhotoSpot())))
            photos.TryAdd(spot.Id, photo);
        var stack = new List<ComposedEntry>();
        var bound = new HashSet<string>();
        foreach (var templateObject in template.Objects)
        {
            if (templateObject.IsPhotoSpot())
            {
                if (photos.TryGetValue(templateObject.Id, out var photo))
                {
                    bound.Add(photo.Id);
                    stack.Add(new ComposedEntry(templateObject.FilledWith(photo), false));
                }
            }
            else if (templateObject.ObjectKind == SlideObjectKind.Text)
            {
                var boundAny = false;
                foreach (var o in objects.Where(o => placeholders.TryGetValue(o.Id, out var p) && p.Id == templateObject.Id))
                {
                    bound.Add(o.Id);
                    boundAny = true;
                    stack.Add(new ComposedEntry(o, false));
                }
                if (!boundAny && templateObject.TextLink is not null) stack.Add(new ComposedEntry(templateObject, true));
            }
            else
            {
                stack.Add(new ComposedEntry(templateObject, true));
            }
        }
        stack.AddRange(objects.Where(o => !bound.Contains(o.Id)).Select(o => new ComposedEntry(o, false)));
        return stack;
    }

    // MARK: Scenes

    public static RenderScene Scene(
        Slide slide,
        Theme? theme,
        Presentation? presentation = null,
        string? arrangementId = null,
        bool showThemeDecor = true,
        SceneSize? canvasSize = null,
        IReadOnlyDictionary<LayerKind, string>? carriedMedia = null,
        Animation.TextPager? pager = null)
    {
        var canvas = canvasSize ?? CanvasSizeFor(presentation);
        var scene = new RenderScene(canvas);
        if (theme is not null && ColorHex.Color(theme.BackgroundColorHex) is { } themeBackground)
            scene.Background = themeBackground;

        var background = EffectiveBackground(slide, presentation, arrangementId);
        if (background is not null)
            scene.AddItem(MediaItem($"{slide.Id}-cue-background", background, canvas), LayerKindOf(background.Layer));

        if (carriedMedia is not null)
        {
            foreach (var layer in LayerKinds.All)
            {
                if (!carriedMedia.TryGetValue(layer, out var mediaId)) continue;
                if (background is not null && LayerKindOf(background.Layer) == layer && background.MediaId == mediaId) continue;
                scene.AddItem(new RenderItem
                {
                    Id = $"{slide.Id}-carried-{layer.Raw()}",
                    Frame = new SceneRect(canvas),
                    Content = new ItemContent.Media(mediaId, SceneMediaScaleMode.Fill),
                }, layer);
            }
        }

        if ((slide.BackgroundFill ?? presentation?.BackgroundFill) is { } fill
            && BackdropItem(fill, canvas, $"{slide.Id}-backdrop") is { } backdrop)
            scene.AddItem(backdrop, LayerKind.Slide);

        var template = ThemeSlide(slide, theme);
        IReadOnlyList<SlideObject> objects = slide.Objects;
        // With a pager (thumbnails), text that pages on click shows its first page, as the output first does.
        if (pager is not null)
        {
            var donated = Animation.PlaceholderAnimations.Compose(objects, template, slide.AnimationOrder);
            objects = Animation.Paging.Paged(donated.Objects, template, theme, donated.Order, canvas, pager).Objects;
        }
        AddSlideObjects(scene, objects, theme, template, canvas, showThemeDecor);
        return scene;
    }

    /// <summary>
    /// The slide's text objects whose words don't fit their box, so the output cuts them off: the
    /// slide grid marks such slides with a warning. Text that shows all its words its own way (on a
    /// path, a ticker, a block scroll) never counts, and nor does the design's own text. A shape's text
    /// counts as the shape. Port of SlideSceneBuilder.clippedTextObjectIDs; <paramref name="overflows"/>
    /// is the renderer's measure (TextRasterizer.overflows on the Mac, TextLayout.OverflowsFrame here).
    /// <para>
    /// Windows: a box with no words in it (<see cref="HasWords"/>) never counts either. The warning
    /// says words are cut off, and a glyph has none. The starter Quote design's big opening quote
    /// mark is a 300-point glyph in a box 280 high: the font's line is taller than the box, so it
    /// measures as "doesn't fit", and Make Slides copies that box onto every Quote slide. The Mac's
    /// function has no rule for this (it measures the mark the same way).
    /// </para>
    /// </summary>
    /// <param name="scene">The slide's scene, as <see cref="Scene"/> builds it (with a pager, text that pages shows its first page, which fits).</param>
    public static List<string> ClippedTextObjectIds(Slide slide, RenderScene scene, Func<StyledText, SceneSize, bool> overflows)
    {
        var objectIds = slide.Objects.Select(o => o.Id).ToHashSet();
        var clipped = new List<string>();
        foreach (var item in scene[LayerKind.Slide].Items)
        {
            if (item.Content is not ItemContent.Text { Styled: var styled }
                || styled.PathData is not null || styled.TickerSpeed != 0 || styled.Scroll is not null)
                continue;
            var baseId = item.Id.EndsWith("::text", StringComparison.Ordinal) ? item.Id[..^"::text".Length] : item.Id;
            if (!objectIds.Contains(baseId) || clipped.Contains(baseId) || !HasWords(styled.String)) continue;
            if (overflows(styled, new SceneSize(item.Frame.Width, item.Frame.Height))) clipped.Add(baseId);
        }
        return clipped;
    }

    /// <summary>
    /// True when the text has something to read: a letter or a digit. A big quote mark, a row of
    /// dots or an ornament has none; it's decoration (Make Slides keeps such a box as the design has it).
    /// </summary>
    public static bool HasWords(string text) => text.Any(char.IsLetterOrDigit);

    /// <summary>Adds a slide's own objects, composed with its theme design, to the slide layer.</summary>
    public static void AddSlideObjects(
        RenderScene scene, IReadOnlyList<SlideObject> objects, Theme? theme, Slide? template,
        SceneSize canvas, bool showThemeDecor = true, Func<SlideObject, SlideObject>? resolveTemplateObject = null)
    {
        var placeholders = PlaceholderAssignments(objects, template);
        var stack = ComposedStack(objects, template);
        var wiring = MaskWiring(stack.Select(e => e.Object).ToList());
        foreach (var entry in stack)
        {
            var masked = wiring.MaskedBy.GetValueOrDefault(entry.Object.Id);
            var matte = wiring.Mattes.Contains(entry.Object.Id) ? entry.Object.Id : null;
            if (entry.FromTheme)
            {
                if (!showThemeDecor) continue;
                var templateObject = resolveTemplateObject?.Invoke(entry.Object) ?? entry.Object;
                foreach (var item in RenderItems(templateObject, theme, null, canvas, entry.Id, masked, matte))
                    scene.AddItem(item, LayerKind.Slide);
            }
            else
            {
                foreach (var item in RenderItems(entry.Object, theme, placeholders.GetValueOrDefault(entry.Object.Id), canvas, null, masked, matte))
                    scene.AddItem(item, LayerKind.Slide);
            }
        }
    }

    /// <summary>Adds free-standing objects (an overlay, a stage layout) to a layer, with masks wired up.</summary>
    public static void AddObjects(RenderScene scene, IReadOnlyList<SlideObject> objects, LayerKind layer, SceneSize canvas, string idPrefix)
    {
        var wiring = MaskWiring(objects);
        foreach (var o in objects)
        {
            var masked = wiring.MaskedBy.GetValueOrDefault(o.Id);
            var matte = wiring.Mattes.Contains(o.Id) ? o.Id : null;
            foreach (var item in RenderItems(o, null, null, canvas, $"{idPrefix}{o.Id}", masked, matte))
                scene.AddItem(item, layer);
        }
    }

    public readonly record struct Mask(string Matte, bool Out);

    /// <summary>Which objects are clipped by which matte, and which objects are mattes. Port of maskWiring(for:).</summary>
    public static (Dictionary<string, Mask> MaskedBy, HashSet<string> Mattes) MaskWiring(IReadOnlyList<SlideObject> objects)
    {
        var ids = objects.Select(o => o.Id).ToHashSet();
        var maskedBy = new Dictionary<string, Mask>();
        var mattes = new HashSet<string>();
        foreach (var o in objects)
        {
            if (string.IsNullOrEmpty(o.MaskObjectId) || o.MaskObjectId == o.Id || !ids.Contains(o.MaskObjectId)) continue;
            maskedBy[o.Id] = new Mask(o.MaskObjectId, o.MaskMode == MaskMode.Out);
            mattes.Add(o.MaskObjectId);
        }
        return (maskedBy, mattes);
    }

    public static RenderItem MediaItem(string id, CueMedia media, SceneSize canvas) => new()
    {
        Id = id,
        Frame = new SceneRect(canvas),
        // A picture or video slide's own scale (Scale and Blur for a portrait photo) and end fade.
        Content = new ItemContent.Media(media.MediaId, ScaleMode(media.ScaleMode)),
        Loops = media.Loops ?? true,
        EndFade = media.EndFade,
    };

    public static RenderItem? BackdropItem(ObjectFill fill, SceneSize canvas, string baseId)
    {
        var o = new SlideObject
        {
            Id = baseId, ObjectKind = SlideObjectKind.Shape, Name = "Backdrop", Text = "",
            X = 0, Y = 0, Width = canvas.Width, Height = canvas.Height, Fill = fill,
        };
        return RenderItems(o, null, null, canvas).FirstOrDefault();
    }

    public static SceneRect Frame(SlideObject o, SlideObject? placeholder = null, SceneSize? canvas = null)
    {
        var c = canvas ?? CanvasSize;
        var fallback = o.ObjectKind == SlideObjectKind.Text && placeholder is not null && placeholder.Id != o.Id
            ? Frame(placeholder, null, c)
            : DefaultFrame(o.ObjectKind, c);
        return new SceneRect(o.X ?? fallback.X, o.Y ?? fallback.Y, o.Width ?? fallback.Width, o.Height ?? fallback.Height);
    }

    public static RenderItem RenderItemFor(SlideObject source, Theme? theme, SlideObject? placeholder = null, SceneSize? canvas = null)
    {
        var o = SlideObjectNormalization.Normalized(source);
        var c = canvas ?? CanvasSize;
        return new RenderItem
        {
            Id = o.Id,
            Frame = Frame(o, placeholder, c),
            Content = o.ObjectKind == SlideObjectKind.Text
                ? new ItemContent.Text(StyledTextFor(o, theme, placeholder))
                : new ItemContent.Shape(ShapeStyleFor(o)),
            RotationDegrees = o.RotationDegrees ?? 0,
            SkewX = o.SkewX ?? 0,
            SkewY = o.SkewY ?? 0,
            FlipHorizontal = o.FlipHorizontal ?? false,
            FlipVertical = o.FlipVertical ?? false,
            Opacity = o.Opacity ?? 1,
            BlendMode = o.BlendMode switch
            {
                Model.BlendMode.Multiply => SceneBlendMode.Multiply,
                Model.BlendMode.Screen => SceneBlendMode.Screen,
                Model.BlendMode.Add => SceneBlendMode.Add,
                _ => SceneBlendMode.Normal,
            },
            BlurRadius = (o.Effects ?? []).Where(e => e.EffectKind == EffectKind.Blur && (e.Enabled ?? true)).Sum(e => e.Radius ?? 0),
            Loops = o.Fill?.Loops ?? true,
        };
    }

    public static List<RenderItem> RenderItems(SlideObject source, Theme? theme, SlideObject? placeholder = null, SceneSize? canvas = null,
        string? baseId = null, Mask? maskedBy = null, string? matteGroup = null)
    {
        if (source.Hidden == true) return [];
        var o = SlideObjectNormalization.Normalized(source);
        var primary = RenderItemFor(o, theme, placeholder, canvas);
        var id = baseId ?? o.Id;
        primary = primary with { Id = id, MaskedBy = maskedBy?.Matte, MaskOut = maskedBy?.Out ?? false, MatteGroup = matteGroup };
        if (o.ObjectKind != SlideObjectKind.Shape || string.IsNullOrWhiteSpace(o.Text)) return [primary];

        // Text inside a shape renders as a second item over it.
        var text = StyledTextFor(o, theme, null);
        switch (o.ShapeTextPlacement ?? ShapeTextPlacement.Inside)
        {
            case ShapeTextPlacement.Inside:
                text = text with { PathData = null, PathReversed = false };
                break;
            default:
                // On the shape's edge: the text runs along its outline, outside it or (reversed, so it
                // reads upright) inside it. The offset points away from the shape either way.
                var placement = o.ShapeTextPlacement!.Value;
                var frame = primary.Frame;
                if (ShapeOutlineSvg.PathData(o.ShapeKind, new SceneSize(frame.Width, frame.Height),
                        o.ShapeTextCornerRadius ?? o.CornerRadius, o.PathData, placement) is not { } outline)
                    return [primary];
                var inside = placement == ShapeTextPlacement.EdgeInside;
                text = text with
                {
                    PathData = outline,
                    PathReversed = inside,
                    PathOffset = (o.TextStyle?.PathOffset ?? 0) * (inside ? -1 : 1),
                };
                break;
        }
        return
        [
            primary,
            primary with { Id = $"{id}::text", Content = new ItemContent.Text(text), BlurRadius = 0 },
        ];
    }

    /// <summary>The scene's easing for a document ramp (SlideSceneBuilder.sceneRamp).</summary>
    public static Animation.SceneAnimationRamp SceneRamp(AnimationRamp? ramp) => ramp switch
    {
        AnimationRamp.In => Animation.SceneAnimationRamp.EaseIn,
        AnimationRamp.Out => Animation.SceneAnimationRamp.EaseOut,
        AnimationRamp.Both => Animation.SceneAnimationRamp.EaseInOut,
        _ => Animation.SceneAnimationRamp.None,
    };

    /// <summary>Chord display (transposition and notation).</summary>
    public static Func<List<ChordPlacement>, string?, string?, ChordNotation, List<ChordPlacement>> DisplayChords { get; set; } =
        Lyrics.ChordMath.DisplayPlacements;

    public static StyledText StyledTextFor(SlideObject o, Theme? theme, SlideObject? placeholder = null, Presentation? music = null)
    {
        var own = o.TextStyle;
        var b = placeholder?.Id == o.Id ? null : placeholder?.TextStyle;
        T? R<T>(Func<TextStyle, T?> key) where T : class => (own is null ? null : key(own)) ?? (b is null ? null : key(b));
        T? V<T>(Func<TextStyle, T?> key) where T : struct => (own is null ? null : key(own)) ?? (b is null ? null : key(b));

        var showChords = V(s => s.ShowChords) ?? false;
        var chords = new List<ChordRun>();
        if (showChords && o.Chords is { Count: > 0 } placements && R(s => s.PathData) is null)
        {
            var display = o.TextLink is not null
                ? placements
                : DisplayChords(placements, music?.MusicKey, music?.DisplayKey, V(s => s.ChordNotation) ?? ChordNotation.Chords);
            chords = display.Select(c => new ChordRun(c.Line, c.Column, c.Symbol)).ToList();
        }

        return new StyledText
        {
            String = o.Text,
            FontName = R(s => s.FontName) ?? theme?.FontFamily ?? "HelveticaNeue-Bold",
            FontSize = V(s => s.FontSize) ?? theme?.FontSize ?? 96,
            Color = ColorHex.Color(R(s => s.ColorHex)) ?? (theme is null ? null : ColorHex.Color(theme.TextColorHex)) ?? SceneColor.White,
            Alignment = V(s => s.HorizontalAlignment) switch
            {
                TextHorizontalAlignment.Left => SceneTextAlignment.Left,
                TextHorizontalAlignment.Right => SceneTextAlignment.Right,
                _ => SceneTextAlignment.Center,
            },
            VerticalAlignment = V(s => s.VerticalAlignment) switch
            {
                TextVerticalAlignment.Top => SceneTextVerticalAlignment.Top,
                TextVerticalAlignment.Bottom => SceneTextVerticalAlignment.Bottom,
                _ => SceneTextVerticalAlignment.Middle,
            },
            Shadow = R(s => s.Shadow) is { } shadow ? SceneShadow(shadow) : null,
            Tracking = V(s => s.Tracking) ?? 0,
            LineHeightMultiple = V(s => s.LineHeightMultiple) ?? 1,
            Transform = V(s => s.TextTransform) == Model.TextTransform.Uppercase ? SceneTextTransform.Uppercase : SceneTextTransform.None,
            TabularFigures = V(s => s.TabularFigures) ?? false,
            AutoShrink = V(s => s.AutoShrink) ?? false,
            MinFontSize = V(s => s.MinFontSize) ?? StyledText.DefaultMinFontSize,
            KeepLinesWhole = V(s => s.KeepLinesWhole) ?? false,
            WholeLineFloor = Library.StarterPacks.WholeLineFloorFor(theme?.Id),
            BalancedWrap = V(s => s.BalancedWrap) ?? false,
            Outline = R(s => s.Outline) is { } outline && ColorHex.Color(outline.ColorHex) is { } outlineColor
                ? new TextOutline(outlineColor, outline.Width)
                : null,
            LineOverrides = (own?.LineStyles ?? [])
                .Select(l => new TextLineOverride(l.LineIndex, l.FontName, l.FontSize, ColorHex.Color(l.ColorHex), l.Tracking))
                .ToList(),
            Fill = R(s => s.Fill) is { } fill ? TextFill(fill) : null,
            LineFill = R(s => s.LineFill) is { } lineFill ? LineFillStyle(lineFill) : null,
            Chords = chords,
            ChordColor = ColorHex.Color(R(s => s.ChordColorHex)),
            InsetTop = V(s => s.InsetTop) ?? 0,
            InsetLeft = V(s => s.InsetLeft) ?? 0,
            InsetBottom = V(s => s.InsetBottom) ?? 0,
            InsetRight = V(s => s.InsetRight) ?? 0,
            FirstLineIndent = V(s => s.FirstLineIndent) ?? 0,
            LeftIndent = V(s => s.LeftIndent) ?? 0,
            RightIndent = V(s => s.RightIndent) ?? 0,
            ParagraphSpacing = V(s => s.ParagraphSpacing) ?? 0,
            Underline = V(s => s.Underline) ?? false,
            Strikethrough = V(s => s.Strikethrough) ?? false,
            // Text on a path and tickers. Inside a shape's edge the text runs the other way and its
            // offset points inwards, so it reads upright (as the Mac's styledText does).
            PathData = R(s => s.PathData),
            TickerSpeed = V(s => s.TickerSpeed) ?? 0,
            PathReversed = V(s => s.PathSide) == TextPathSide.Inside,
            PathOffset = (V(s => s.PathOffset) ?? 0) * (V(s => s.PathSide) == TextPathSide.Inside ? -1 : 1),
            TickerRepeat = V(s => s.TickerRepeat) ?? 0,
            TickerLeftToRight = V(s => s.TickerDirection) == TickerDirection.LeftToRight,
            TickerStream = V(s => s.TickerStream) ?? false,
            TickerGap = V(s => s.TickerGap) ?? 0,
            TickerSeparator = R(s => s.TickerSeparator) ?? "",
            WordSpacing = V(s => s.WordSpacing) ?? 0,
            TickerRamp = SceneRamp(V(s => s.TickerRamp)),
            Scroll = R(s => s.Scroll) is { } scroll ? Animation.AnimatedItems.BlockScroll(scroll) : null,
            StyleRuns = (o.StyleRuns ?? [])
                .Select(r => new StyleRun(r.Line, r.Column, r.Length, r.Underline, r.Strikethrough, r.FontName, r.FontSize,
                    ColorHex.Color(r.ColorHex), ColorHex.Color(r.HighlightColorHex)))
                .ToList(),
        };
    }

    public static TextLineFillStyle? LineFillStyle(TextLineFill lineFill)
    {
        if (TextFill(lineFill.Fill) is not { } fill || fill is SceneFill.NoFill) return null;
        return new TextLineFillStyle(
            fill,
            lineFill.WidthMode switch
            {
                TextLineFillWidthMode.LineWidth => LineFillWidthMode.LineWidth,
                TextLineFillWidthMode.MaxLineWidth => LineFillWidthMode.MaxLineWidth,
                _ => LineFillWidthMode.FullWidth,
            },
            lineFill.VerticalPadding ?? 0,
            lineFill.HorizontalPadding ?? 0,
            lineFill.VerticalOffset ?? 0,
            lineFill.HorizontalOffset ?? 0,
            lineFill.CornerRadius ?? 0);
    }

    public static SceneFill? TextFill(ObjectFill fill) => fill.FillKind switch
    {
        FillKind.None => SceneFill.None,
        FillKind.Solid => ColorHex.Color(fill.ColorHex) is { } color ? new SceneFill.Solid(color) : null,
        FillKind.LinearGradient => Gradient(fill),
        _ => null,
    };

    private static SceneFill.LinearGradient? Gradient(ObjectFill fill)
    {
        var stops = (fill.GradientStops ?? [])
            .Select(s => ColorHex.Color(s.ColorHex) is { } c ? new SceneGradientStop(c, s.Position) : (SceneGradientStop?)null)
            .OfType<SceneGradientStop>()
            .ToList();
        return stops.Count >= 2 ? new SceneFill.LinearGradient(fill.GradientAngleDegrees ?? 0, stops) : null;
    }

    public static ShapeStyle ShapeStyleFor(SlideObject o)
    {
        SceneShapeKind kind = (o.ShapeKind ?? Model.ShapeKind.Rectangle) switch
        {
            Model.ShapeKind.RoundedRectangle => new SceneShapeKind.RoundedRectangle(o.CornerRadius ?? 0),
            Model.ShapeKind.Ellipse => new SceneShapeKind.Ellipse(),
            Model.ShapeKind.Path => new SceneShapeKind.Path(o.PathData ?? ""),
            _ => SceneShapeKind.Rect,
        };
        return new ShapeStyle(
            kind,
            Fill(o.Fill),
            o.Stroke is { } stroke && ColorHex.Color(stroke.ColorHex) is { } strokeColor
                ? new SceneStroke(strokeColor, stroke.Width, stroke.DashKind switch
                {
                    StrokeDashKind.Dashed => StrokeDash.Dashed,
                    StrokeDashKind.Dotted => StrokeDash.Dotted,
                    _ => StrokeDash.Solid,
                })
                : null,
            o.Shadow is { } shadow ? SceneShadow(shadow) : null);
    }

    public static SceneFill Fill(ObjectFill? fill)
    {
        if (fill is null) return new SceneFill.Solid(SceneColor.White);
        switch (fill.FillKind)
        {
            case FillKind.None:
                return SceneFill.None;
            case FillKind.Solid:
                return new SceneFill.Solid(ColorHex.Color(fill.ColorHex) ?? SceneColor.White);
            case FillKind.LinearGradient:
                return (SceneFill?)Gradient(fill) ?? new SceneFill.Solid(SceneColor.White);
            default:
                // A screen mirror wins over a live input, which wins over a library file, as on the Mac.
                if (!string.IsNullOrEmpty(fill.ScreenSourceId))
                    return new SceneFill.Media(ScreenMirrorEngineId(fill.ScreenSourceId), ScaleMode(fill.MediaScaleMode));
                if (FillInputEngineId(fill) is { } input)
                    return new SceneFill.Media(input, ScaleMode(fill.MediaScaleMode));
                if (string.IsNullOrEmpty(fill.MediaId)) return SceneFill.None;
                return new SceneFill.Media(fill.MediaId, ScaleMode(fill.MediaScaleMode), SourceRect(fill.MediaSourceRect));
        }
    }

    // MARK: Live inputs and screen mirrors as fills (a picture-in-picture camera on a slide)

    /// <summary>
    /// The engine id of a live-input object: a named input from the inventory (<c>input::item::id</c>),
    /// else the legacy direct device reference (<c>input::camera::deviceId</c>, <c>input::ndi::name</c>).
    /// </summary>
    public static string LiveInputEngineId(SlideObject o)
    {
        if (!string.IsNullOrEmpty(o.LiveInputId)) return $"input::item::{o.LiveInputId}";
        var kind = o.CaptureSourceKind == CaptureSourceKind.Ndi ? "ndi" : "camera";
        return $"input::{kind}::{o.CaptureSourceId ?? ""}";
    }

    /// <summary>A mirror of one of this app's screens (what that screen's outputs show), drawn like a live input.</summary>
    public static string ScreenMirrorEngineId(string screenId) => $"screen::{screenId}";

    /// <summary>The screen a shape's fill mirrors, as an engine id, or null.</summary>
    public static string? FillScreenMirrorId(SlideObject source)
    {
        var o = SlideObjectNormalization.Normalized(source);
        if (o.ObjectKind != SlideObjectKind.Shape || o.Fill is not { FillKind: FillKind.Media } fill || string.IsNullOrEmpty(fill.ScreenSourceId)) return null;
        return ScreenMirrorEngineId(fill.ScreenSourceId);
    }

    /// <summary>The library media a shape's fill shows, or null (a live input or a mirror isn't library media).</summary>
    public static string? FillMediaId(SlideObject source)
    {
        var o = SlideObjectNormalization.Normalized(source);
        if (o.ObjectKind != SlideObjectKind.Shape || o.Fill is not { FillKind: FillKind.Media } fill
            || !string.IsNullOrEmpty(fill.ScreenSourceId) || FillInputEngineId(fill) is not null || string.IsNullOrEmpty(fill.MediaId))
            return null;
        return fill.MediaId;
    }

    /// <summary>The live input a shape's fill shows (an assigned one: a named input or a device), as an engine id, or null.</summary>
    public static string? FillLiveInputId(SlideObject source)
    {
        var o = SlideObjectNormalization.Normalized(source);
        if (o.ObjectKind != SlideObjectKind.Shape || o.Fill is not { FillKind: FillKind.Media } fill
            || !string.IsNullOrEmpty(fill.ScreenSourceId)
            || string.IsNullOrEmpty(fill.LiveInputId) && string.IsNullOrEmpty(fill.CaptureSourceId))
            return null;
        return FillInputEngineId(fill);
    }

    private static string? FillInputEngineId(ObjectFill fill)
    {
        if (!string.IsNullOrEmpty(fill.LiveInputId)) return $"input::item::{fill.LiveInputId}";
        if (fill.CaptureSourceKind is null && string.IsNullOrEmpty(fill.CaptureSourceId)) return null;
        var kind = fill.CaptureSourceKind == CaptureSourceKind.Ndi ? "ndi" : "camera";
        return $"input::{kind}::{fill.CaptureSourceId ?? ""}";
    }

    /// <summary>
    /// What a set of objects needs opened to draw: library media and live inputs (with whether they
    /// loop), then screen mirrors. An unassigned live input wants nothing (it draws its placeholder).
    /// Port of SlideSceneBuilder.mediaWants.
    /// </summary>
    public static Dictionary<string, bool?> MediaWants(IEnumerable<SlideObject> objects)
    {
        var normalized = SlideObjectNormalization.Normalized(objects);
        var wanted = new Dictionary<string, bool?>(StringComparer.Ordinal);
        foreach (var o in normalized)
            if ((FillMediaId(o) ?? FillLiveInputId(o)) is { } id) wanted.TryAdd(id, o.Fill?.Loops);
        foreach (var o in normalized)
            if (FillScreenMirrorId(o) is { } id) wanted.TryAdd(id, null);
        return wanted;
    }

    public static SceneMediaScaleMode ScaleMode(MediaScaleMode? mode) => mode switch
    {
        MediaScaleMode.Fit => SceneMediaScaleMode.Fit,
        MediaScaleMode.Stretch => SceneMediaScaleMode.Stretch,
        MediaScaleMode.ScaleAndBlur => SceneMediaScaleMode.ScaleAndBlur,
        _ => SceneMediaScaleMode.Fill,
    };

    private static SceneSourceRect? SourceRect(MediaSourceRect? rect)
    {
        if (rect is null || rect.Width <= 0 || rect.Height <= 0) return null;
        if (rect is { X: 0, Y: 0, Width: 1, Height: 1 }) return null;
        return new SceneSourceRect(rect.X, rect.Y, rect.Width, rect.Height);
    }

    private static TextShadow SceneShadow(ObjectShadow shadow) =>
        new(ColorHex.Color(shadow.ColorHex) ?? new SceneColor(0, 0, 0, 0.5), shadow.BlurRadius, shadow.OffsetX, shadow.OffsetY);
}
