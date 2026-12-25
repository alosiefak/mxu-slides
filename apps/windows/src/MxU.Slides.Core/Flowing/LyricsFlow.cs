using System.Text.RegularExpressions;
using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Lyrics;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;

namespace MxU.Slides.Core.Flowing;

// Flowing lyrics (Phase 29, Windows only): the whole song on screen at once, moving to each line as
// its slide goes live. The idea, the three styles and the way sung and coming lines dim follow
// "Worship Lyrics" by Josh Nassar (https://github.com/JoshNassar94/propresenter-lyrics, MIT licence,
// © 2026 Josh Nassar; notice in docs/THIRD-PARTY-NOTICES.md), which does it for ProPresenter in a
// web page sent back over NDI. This is our own C#, drawn by the app's own engine: no NDI, no page.

/// <summary>Slides = off: each slide as it was designed.</summary>
public enum LyricsStyle { Slides, Column, Space, Tunnel }

/// <param name="Size">The words' size in points on a 1080-line picture.</param>
public sealed record LyricsFlowSettings(LyricsStyle Style = LyricsStyle.Slides, double Size = LyricsFlowSettings.Large)
{
    public const double Normal = 84, Large = 104, ExtraLarge = 126;
    public const int Sung = 2, Coming = 3;
    public const double MoveSeconds = 0.62;

    /// <summary>How much of the picture's width the words may use.</summary>
    public const double Width = 0.84;

    /// <summary>
    /// The most any other line may be, against the line being sung. The church must know at a glance
    /// which words to sing, so in every style the live line is at least twice the size of the rest.
    /// </summary>
    public const double WaitingSize = 0.5;
}

/// <summary>
/// Where the picture is in the song, as a line number that slides from one line to the next. A jump
/// back to the chorus, or a press in the middle of a move, is only a different start and end.
/// </summary>
/// <param name="FromDim">1 while a slide with no words is live: nothing is lit, the place is kept.</param>
public sealed record LyricsTrack(double From, double To, double FromDim, double ToDim, double StartedAt, double Seconds)
{
    public static LyricsTrack At(double line, bool dim) => new(line, line, dim ? 1 : 0, dim ? 1 : 0, 0, 0);

    public bool IsMoving(double now) => now < StartedAt + Seconds;

    public double Line(double now) => From + (To - From) * Eased(now);

    public double Dim(double now) => FromDim + (ToDim - FromDim) * Eased(now);

    /// <summary>On to another line from wherever this has got to. Long jumps take a little longer, never more than twice.</summary>
    public LyricsTrack Towards(double line, bool dim, double now)
    {
        var from = Line(now);
        var seconds = LyricsFlowSettings.MoveSeconds * Math.Clamp(1 + (Math.Abs(line - from) - 1) * 0.12, 1, 2);
        return new LyricsTrack(from, line, Dim(now), dim ? 1 : 0, now, seconds);
    }

    // Quick away, soft landing.
    private double Eased(double now) => Seconds <= 0 ? 1 : 1 - Math.Pow(1 - Math.Clamp((now - StartedAt) / Seconds, 0, 1), 3.4);
}

/// <summary>How one line stands at one moment, against its own box in the middle of the picture.</summary>
public readonly record struct LyricPose(double X, double Y, double Scale, double Roll, double Opacity, double Blur)
{
    /// <param name="depth">Sizes mix the way distance does, so a line coming nearer grows as it would to a camera. Not in the column, where it would pull the left edge about.</param>
    public static LyricPose Between(LyricPose a, LyricPose b, double t, bool depth = true)
    {
        double Mix(double from, double to) => from + (to - from) * t;
        return new LyricPose(Mix(a.X, b.X), Mix(a.Y, b.Y), depth ? 1 / Mix(1 / a.Scale, 1 / b.Scale) : Mix(a.Scale, b.Scale), Mix(a.Roll, b.Roll), Mix(a.Opacity, b.Opacity), Mix(a.Blur, b.Blur));
    }
}

/// <summary>The song as laid out for one style: how tall each line is, and where each stands when any other is live.</summary>
public sealed class LyricsLayout(LyricsStyle style, SceneSize canvas, double size, IReadOnlyList<double> heights)
{
    private double Gap => size * 0.72;

    /// <summary>Line <paramref name="line"/> with the picture at <paramref name="at"/> (between two lines, part of the way).</summary>
    public LyricPose Pose(int line, double at, double dim)
    {
        var low = (int)Math.Floor(at);
        var part = at - low;
        var pose = part < 1e-6 ? Settled(line, low, dim) : LyricPose.Between(Settled(line, low, dim), Settled(line, low + 1, dim), part, depth: style != LyricsStyle.Column);
        // Lines fade away as they run off the top or bottom rather than being cut by the edge.
        var height = Height(line) * pose.Scale;
        var over = Math.Abs(pose.Y) + height / 2 - canvas.Height / 2;
        return over <= 0 || line == at ? pose : pose with { Opacity = pose.Opacity * Math.Clamp(1 - 1.7 * over / height, 0, 1) };
    }

    private double Height(int line) => line >= 0 && line < heights.Count ? heights[line] : size * 1.2;

    /// <summary>Where a line stands once the picture has landed on <paramref name="live"/>.</summary>
    private LyricPose Settled(int line, int live, double dim)
    {
        var away = line - live;
        if (away == 0) return new LyricPose(0, 0, 1, 0, 1 - 0.5 * dim, 0);
        return style == LyricsStyle.Column ? InColumn(line, live, away) : InDepth(line, live, away);
    }

    private LyricPose InColumn(int line, int live, int away)
    {
        var step = Math.Sign(away);
        var y = 0.0;
        for (var i = live; i != line; i += step)
        {
            var near = Math.Abs(i - live);
            // A clear space round the live line; the waiting ones sit closer together.
            y += step * (Height(i) * InList(near) / 2 + Gap * (near == 0 ? 0.9 : 0.5) + Height(i + step) * InList(near + 1) / 2);
        }
        var n = Math.Abs(away);
        var size = InList(n);
        var left = -canvas.Width * LyricsFlowSettings.Width * (1 - size) / 2; // a smaller line keeps the same left edge
        return away < 0
            ? new LyricPose(left, y, size, 0, n > LyricsFlowSettings.Sung ? 0 : 0.38 * Math.Pow(0.68, n - 1), 3.5 * Math.Min(n, 3))
            : new LyricPose(left, y, size, 0, n > LyricsFlowSettings.Coming ? 0 : Math.Max(0.32, 0.5 * Math.Pow(0.88, n - 1)), Math.Min(n, 3));
    }

    /// <summary>How big a line is in the column: the live one whole, the next half its size, the ones after a little less.</summary>
    private static double InList(int away) => away == 0 ? 1 : LyricsFlowSettings.WaitingSize * Math.Pow(0.9, Math.Min(away, 4) - 1);

    /// <summary>Depth: coming lines wait small and far off below the live one; a sung line passes the camera.</summary>
    private LyricPose InDepth(int line, int live, int away)
    {
        var tunnel = style == LyricsStyle.Tunnel;
        if (away < 0)
        {
            // Past the camera: large, up and fading; gone by the time the next one lands.
            return new LyricPose(tunnel ? 0 : Sway(line, live) * 1.6, -canvas.Height * (0.36 - 0.12 * away), tunnel ? 2.6 : 1.8, tunnel ? 0 : Roll(line, live) * 1.6, 0, 9);
        }
        var y = 0.0;
        var below = Height(live) / 2;
        for (var i = live + 1; i <= line; i++)
        {
            var half = Height(i) * Far(i - live) / 2;
            y += below + Gap * (0.35 + 0.35 * Far(i - live)) + half;
            below = half;
        }
        var opacity = away > LyricsFlowSettings.Coming ? 0 : Math.Max(0.32, 0.5 * Math.Pow(0.86, away - 1));
        return new LyricPose(tunnel ? 0 : Sway(line, live), y, Far(away), tunnel ? 0 : Roll(line, live), opacity, 0);
    }

    /// <summary>How big a line looks from the live one's place: a camera 1.1 screens away, lines 1.1 or 1.5 apart, so the next is half the size or less.</summary>
    private double Far(int away) => 1.1 / (1.1 + (style == LyricsStyle.Tunnel ? 1.5 : 1.1) * away);

    // A gentle path that never repeats, the same every time the song is sung.
    private static double Wander(double k) => Math.Sin(k * 12.9898 + 4.1414) * 0.5 + Math.Sin(k * 3.7 + 1.3) * 0.5;

    private double Sway(int line, int live) => Math.Clamp((Wander(line) - Wander(live)) * canvas.Width * 0.2, -canvas.Width * 0.24, canvas.Width * 0.24);

    private static double Roll(int line, int live) => Math.Clamp((Wander(line + 200) - Wander(live + 200)) * 3, -3.5, 3.5);
}

/// <summary>What a line's item carries: which line it is, the layout, and the track they all follow.</summary>
public sealed record LyricGlide(int Line, LyricsLayout Layout, LyricsTrack Track)
{
    public LyricPose At(double now) => Layout.Pose(Line, Track.Line(now), Track.Dim(now));

    /// <summary>The item as it stands at <paramref name="now"/>, or null when it can't be seen.</summary>
    public ResolvedItem? Resolve(AnimatedItem item, double now)
    {
        var pose = At(now);
        if (pose.Opacity < 0.004) return null;
        return new ResolvedItem(
            item with { Render = item.Render with { Opacity = item.Render.Opacity * pose.Opacity, BlurRadius = Math.Round(pose.Blur * 2) / 2, RotationDegrees = pose.Roll } },
            new AnimationMotion { Translate = new SceneVector(pose.X, pose.Y), Scale = pose.Scale });
    }

    /// <summary>The item where it lands, for pictures and checks that can't move: its box and its words at their size there.</summary>
    public RenderItem? AtRest(RenderItem render)
    {
        var pose = Layout.Pose(Line, Track.To, Track.ToDim);
        if (pose.Opacity < 0.004 || render.Content is not ItemContent.Text { Styled: var words }) return null;
        var f = render.Frame;
        return render with
        {
            Opacity = render.Opacity * pose.Opacity, BlurRadius = pose.Blur, RotationDegrees = pose.Roll,
            Frame = new SceneRect(f.X + f.Width * (1 - pose.Scale) / 2 + pose.X, f.Y + f.Height * (1 - pose.Scale) / 2 + pose.Y, f.Width * pose.Scale, f.Height * pose.Scale),
            Content = new ItemContent.Text(words with { FontSize = words.FontSize * pose.Scale }),
        };
    }
}

/// <summary>One song's lines and which line each of its slides is.</summary>
public sealed partial class LyricLines
{
    public sealed record Line(int Slide, Slide Source, SlideObject Main, string Words);

    private LyricLines(IReadOnlyList<Line> lines, int slides)
    {
        All = lines;
        this.slides = slides;
    }

    private readonly int slides;

    public IReadOnlyList<Line> All { get; }

    [GeneratedRegex(@"^\s*(title|blank)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex NotSung();

    [GeneratedRegex(@"^[ \t]*look[ \t]*[:=][ \t]*(.+?)[ \t]*\r?$", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex LookLine();

    /// <summary>The style a song's own notes ask for ("look: tunnel" on any slide), as Worship Lyrics reads them; null = none.</summary>
    public static LyricsStyle? Asked(Presentation song)
    {
        foreach (var slide in song.Slides)
            if (slide.Notes is { Length: > 0 } notes && LookLine().Match(notes) is { Success: true } found)
                return found.Groups[1].Value.ToLowerInvariant() switch
                {
                    "column" => LyricsStyle.Column,
                    "space" => LyricsStyle.Space,
                    "tunnel" => LyricsStyle.Tunnel,
                    "slides" or "off" => LyricsStyle.Slides,
                    _ => null,
                };
        return null;
    }

    /// <summary>The song's lines in the order they are sung, title and blank slides left out; null when it isn't a song with words.</summary>
    public static LyricLines? For(Presentation? song, string? arrangementId)
    {
        if (song is null || song.PresentationKind != PresentationKind.Song && !ChordProExport.IsSong(song)) return null;
        var slides = SlideSceneBuilder.ArrangedSlides(song, arrangementId);
        var sections = (song.Sections ?? []).ToDictionary(s => s.Id, s => s.Name);
        var lines = new List<Line>();
        for (var i = 0; i < slides.Count; i++)
        {
            var slide = slides[i];
            if (NotSung().IsMatch(slide.Name) || slide.SectionId is { } id && sections.TryGetValue(id, out var section) && NotSung().IsMatch(section)) continue;
            var words = slide.Objects.Where(o => o.ObjectKind == SlideObjectKind.Text && o.Hidden != true && o.TextLink is null && !string.IsNullOrWhiteSpace(o.Text)).ToList();
            if (words.Count == 0) continue;
            var text = string.Join("\n", words.SelectMany(o => o.Text.ReplaceLineEndings("\n").Split('\n')).Select(l => l.Trim()).Where(l => l.Length > 0));
            lines.Add(new Line(i, slide, words[0], text));
        }
        return lines.Count == 0 ? null : new LyricLines(lines, slides.Count);
    }

    /// <summary>The line a slide is, or the last one sung before it when it has no words (then nothing is lit).</summary>
    public (int Line, bool Dim) At(int slide)
    {
        var line = -1;
        for (var i = 0; i < All.Count && All[i].Slide <= slide; i++) line = i;
        return line < 0 ? (0, true) : (line, All[line].Slide != slide);
    }

    /// <summary>
    /// Which slide in the order a live slide is when only the slide itself is known: the copy nearest
    /// to where the song is now, the one ahead when two are as near (a chorus sung three times is one slide).
    /// </summary>
    public static int Nearest(IReadOnlyList<Slide> order, string slideId, int near)
    {
        var best = -1;
        for (var i = 0; i < order.Count; i++)
            if (order[i].Id == slideId && (best < 0 || Math.Abs(i - near) <= Math.Abs(best - near))) best = i;
        return Math.Max(best, 0);
    }
}
