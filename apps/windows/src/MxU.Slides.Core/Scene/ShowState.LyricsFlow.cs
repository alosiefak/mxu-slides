using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Flowing;
using MxU.Slides.Core.Model;

namespace MxU.Slides.Core.Scene;

// Flowing lyrics (Core/Flowing): while a song is live and a style is chosen, the slide layer holds
// every line of the song and one track that says where in it the picture is. Going to another slide
// of the same song changes only the track, so the lines keep their ids and glide instead of dissolving.
public sealed partial class ShowState
{
    private LyricsFlowSettings lyricsFlow = new();
    private LyricsTrack lyricsTrack = LyricsTrack.At(0, dim: false);
    private int liveOccurrence;
    private (Presentation Song, string? Arrangement, Theme? Theme, LyricsFlowSettings Settings, SceneSize Canvas, LyricLines Lines, LyricsLayout Layout, List<RenderItem> Items)? lyricsBuilt;

    /// <summary>The style for songs that don't ask for their own. Changing it re-draws a live song where it is.</summary>
    public LyricsFlowSettings LyricsFlow
    {
        get => lyricsFlow;
        set
        {
            if (lyricsFlow == value) return;
            lyricsFlow = value;
            LyricsChanged();
        }
    }

    /// <summary>A song's own style, chosen on this PC; asked before its notes and the setting. Null = no choice.</summary>
    public Func<string, LyricsStyle?>? LyricsStyleFor { get; set; }

    /// <summary>How tall words are at a width, from the app's text layout; a rough count stands in without it.</summary>
    public Func<StyledText, double, double>? TextHeight { get; set; }

    /// <summary>The style the live slide is shown in; Slides when it isn't a song or none is chosen.</summary>
    public LyricsStyle LiveLyricsStyle => Live is { } live ? StyleOf(live) : LyricsStyle.Slides;

    /// <summary>Re-reads the live song: its style, its words or its theme has changed.</summary>
    public void LyricsChanged()
    {
        lyricsBuilt = null;
        if (Live is { } live && LyricLines.For(live.Presentation, live.ArrangementId) is { } lines)
        {
            var (line, dim) = lines.At(liveOccurrence);
            lyricsTrack = LyricsTrack.At(line, dim);
        }
        Changed?.Invoke();
    }

    private LyricsStyle StyleOf(LiveSlide live) =>
        live.Presentation is not { } song ? LyricsStyle.Slides
        : (LyricsStyleFor?.Invoke(song.Id) ?? LyricLines.Asked(song) ?? lyricsFlow.Style) is var style && style != LyricsStyle.Slides && LyricLines.For(song, live.ArrangementId) is not null
            ? style
            : LyricsStyle.Slides;

    /// <summary>A slide has gone live: glide from where the song was, or start at its line when it is another song.</summary>
    private void FollowLyrics(LiveSlide? before, LiveSlide now, int? occurrence)
    {
        if (now.Presentation is not { } song)
        {
            liveOccurrence = 0;
            return;
        }
        var same = before?.Presentation?.Id == song.Id && before.ArrangementId == now.ArrangementId;
        liveOccurrence = occurrence ?? LyricLines.Nearest(SlideSceneBuilder.ArrangedSlides(song, now.ArrangementId), now.Slide.Id, same ? liveOccurrence : 0);
        if (LyricLines.For(song, now.ArrangementId) is not { } lines) return;
        var (line, dim) = lines.At(liveOccurrence);
        lyricsTrack = same ? lyricsTrack.Towards(line, dim, now.FiredAtHostTime) : LyricsTrack.At(line, dim);
    }

    /// <summary>The song's lines on the slide layer. False when the live slide is to be drawn as designed.</summary>
    private bool AddLyrics(AnimatedScene scene, LiveSlide live, SceneSize canvas)
    {
        var style = StyleOf(live);
        if (style == LyricsStyle.Slides || live.Presentation is not { } song) return false;
        var settings = lyricsFlow with { Style = style };
        if (lyricsBuilt is not { } built || !ReferenceEquals(built.Song, song) || built.Arrangement != live.ArrangementId
            || !ReferenceEquals(built.Theme, live.Theme) || built.Settings != settings || built.Canvas != canvas)
        {
            if (BuildLyrics(song, live, settings, canvas) is not { } made) return false;
            lyricsBuilt = built = made;
        }
        for (var i = 0; i < built.Items.Count; i++)
            scene.AddItem(new AnimatedItem { Render = built.Items[i], Glide = new LyricGlide(i, built.Layout, lyricsTrack) }, LayerKind.Slide);
        return true;
    }

    private (Presentation, string?, Theme?, LyricsFlowSettings, SceneSize, LyricLines, LyricsLayout, List<RenderItem>)? BuildLyrics(
        Presentation song, LiveSlide live, LyricsFlowSettings settings, SceneSize canvas)
    {
        if (LyricLines.For(song, live.ArrangementId) is not { } lines) return null;
        var size = settings.Size * canvas.Height / 1080;
        var look = LyricLook(lines.All[0], live.Theme, canvas) with
        {
            FontSize = size, LineHeightMultiple = 1, AutoShrink = false, KeepLinesWhole = false, BalancedWrap = true,
            Alignment = settings.Style == LyricsStyle.Column ? SceneTextAlignment.Left : SceneTextAlignment.Center, VerticalAlignment = SceneTextVerticalAlignment.Middle,
            LineFill = null, LineOverrides = [], StyleRuns = [], Chords = [], PathData = null, Scroll = null,
            InsetTop = 0, InsetLeft = 0, InsetBottom = 0, InsetRight = 0, FirstLineIndent = 0, LeftIndent = 0, RightIndent = 0,
        };
        // The design's plates are left out, so dark words made for a light plate would be lost over a video.
        var backed = (live.Slide.BackgroundFill ?? song.BackgroundFill) is not null;
        if (!backed && 0.3 * look.Color.Red + 0.59 * look.Color.Green + 0.11 * look.Color.Blue < 0.55) look = look with { Color = SceneColor.White, Fill = null };
        look = look with { Shadow = look.Shadow ?? new TextShadow(SceneColor.Black.WithAlpha(0.4), 20, 0, 2) };

        var width = canvas.Width * LyricsFlowSettings.Width;
        var texts = lines.All.Select(l => look with { String = l.Words }).ToList();
        var heights = texts.Select(t => TextHeight?.Invoke(t, width) ?? RoughHeight(t, width)).ToList();
        var items = texts.Select((text, i) => new RenderItem
        {
            Id = $"lyrics-{settings.Style}-{song.Id}-{live.ArrangementId}-{i}",
            Frame = new SceneRect((canvas.Width - width) / 2, (canvas.Height - heights[i]) / 2, width, heights[i]),
            Content = new ItemContent.Text(text),
        }).ToList();
        return (song, live.ArrangementId, live.Theme, settings, canvas, lines, new LyricsLayout(settings.Style, canvas, size, heights), items);
    }

    /// <summary>The words as the song's own design has them (font, colour, capitals), from its first line.</summary>
    private static StyledText LyricLook(LyricLines.Line line, Theme? theme, SceneSize canvas)
    {
        var template = SlideSceneBuilder.ThemeSlide(line.Source, theme);
        var placeholder = SlideSceneBuilder.PlaceholderAssignments(line.Source.Objects, template).GetValueOrDefault(line.Main.Id);
        return SlideSceneBuilder.RenderItems(line.Main, theme, placeholder, canvas).Select(i => i.Content).OfType<ItemContent.Text>().FirstOrDefault()?.Styled ?? new StyledText();
    }

    private static double RoughHeight(StyledText text, double width) =>
        text.String.Split('\n').Sum(l => Math.Ceiling(Math.Max(1, l.Length * text.FontSize * 0.55 / width))) * text.FontSize * 1.22;
}
