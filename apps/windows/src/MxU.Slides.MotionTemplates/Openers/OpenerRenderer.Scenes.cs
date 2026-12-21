using MxU.Slides.Core.Openers;
using MxU.Slides.MotionTemplates.Lottie;
using SkiaSharp;

namespace MxU.Slides.MotionTemplates.Openers;

/// <summary>
/// Phase 25's title collection: the set pieces (glass, light leak, halo, doors, stars…) that a
/// look builds round its words, and the type tricks they need (a title traced as an outline, a
/// soft light reveal, a justified stack). As before, the plan decides and this only draws: every
/// set piece is worked out from the frame's <see cref="OpenerStage"/> (how far in and out, the
/// seconds, the background's phase), so the same moment always makes the same picture, and a
/// loop comes round.
/// <para>
/// A set piece is drawn at up to four moments of a frame:
/// <list type="bullet">
/// <item><b>Backdrop</b>: over the background, under the words, at the pictures' depth (aurora,
/// Adire lines, paper layers, the glass's colour).</item>
/// <item><b>Behind</b>: round the words, under them, moving with them (the glass panel, the ring
/// of light, the paper card, the light between the doors).</item>
/// <item><b>Front</b>: over the words (the doors, the stars, the ornamental frame, confetti).</item>
/// <item><b>Overlay</b>: over the whole picture (the light leak's wash).</item>
/// </list>
/// The costly shapes (the Adire pattern, the paper layers, a ring's glow, a neon glow) are
/// drawn once into a picture and then only placed and masked, like the words' sprites.
/// </para>
/// </summary>
public sealed partial class OpenerRenderer
{
    private OpenerStage? stage;

    /// <summary>The picture being drawn (for <see cref="Spread"/>); set by <see cref="Render(OpenerFrame, long, LottieFrame)"/>.</summary>
    private LottieFrame? into;
    private readonly Dictionary<string, SKTypeface> extraFaces = [];
    private readonly Dictionary<string, SKImage> sceneImages = [];

    /// <summary>Where a card's words will be: the block, the title (and its sprite and where its picture is placed), and every line.</summary>
    private sealed record SceneLayout(SKRect Block, SKRect Title, Sprite? TitleSprite, OpenerLine? TitleLine, SKRect TitlePlace, float Gap, SKRect Column);

    /// <summary>The title keeps a bare copy (no shadow) for a look whose light needs it.</summary>
    private bool NeedsBare => style.Ink == TitleInk.Gold;

    /// <summary>The title keeps its letters' outlines: it is traced, or stars gather on it.</summary>
    private bool NeedsOutline => style.Title == TextAnimator.Trace || style.Scene == TitleScene.Constellation;

    /// <summary>The colour of words on light paper: the palette's deep colour, made deeper still.</summary>
    private SKColor DeepInk
    {
        get
        {
            var c = colours.Length > 1 ? colours[1] : SKColors.Black;
            return new SKColor((byte)(c.Red * 0.7), (byte)(c.Green * 0.7), (byte)(c.Blue * 0.7));
        }
    }

    /// <summary>How much of the set piece is still there as it leaves (1 until it starts to go).</summary>
    private static double Vis(OpenerStage st) => 1 - Easing.Smooth(st.Out);

    /// <summary>How far through a move that starts <paramref name="from"/> seconds in and lasts <paramref name="length"/> (always done in a loop).</summary>
    private static double Step(OpenerStage st, double from, double length) => st.Held ? 1 : Easing.Clamp01((st.Seconds - from) / length);

    private static double Turn(OpenerStage st) => 2 * Math.PI * st.Phase;

    private static SKColor Mix(SKColor a, SKColor b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return new SKColor((byte)(a.Red + (b.Red - a.Red) * t), (byte)(a.Green + (b.Green - a.Green) * t), (byte)(a.Blue + (b.Blue - a.Blue) * t), (byte)(a.Alpha + (b.Alpha - a.Alpha) * t));
    }

    // MARK: Fonts

    /// <summary>A shipped font by name, loaded once.</summary>
    private SKTypeface Faced(OpenerFont font)
    {
        if (extraFaces.TryGetValue(font.PostScriptName, out var held)) return held;
        var face = FaceUncached(font);
        extraFaces[font.PostScriptName] = face;
        return face;
    }

    /// <summary>
    /// A font with every letter of <paramref name="text"/>, of the same kind as <paramref name="wanted"/>
    /// (Phase 25): for a serif, Windows' Cambria (it has Yoruba's ẹ ọ ṣ and tone marks, and is on every
    /// Windows PC); for anything else, the shipped Montserrat in the nearest weight. Null when neither has them.
    /// </summary>
    private SKTypeface? Stand_in(OpenerFont wanted, string text)
    {
        var letters = text.Replace("\n", "").Replace("\r", "");
        SKTypeface? face;
        if (wanted.Family.Contains("Serif", StringComparison.OrdinalIgnoreCase))
        {
            var key = "cambria|" + wanted.Style;
            if (!extraFaces.TryGetValue(key, out face))
            {
                var italic = wanted.Style.Contains("Italic", StringComparison.OrdinalIgnoreCase);
                face = SKTypeface.FromFamilyName("Cambria", new SKFontStyle(SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright));
                if (face is null || !face.FamilyName.Equals("Cambria", StringComparison.OrdinalIgnoreCase)) face = null;
                else extraFaces[key] = face;
            }
        }
        else
        {
            var weight = wanted.Style switch
            {
                "Black" => "Black",
                "ExtraBold" or "Regular" when wanted.Family == "Bebas Neue" => "ExtraBold",
                "ExtraBold" => "ExtraBold",
                "Bold" => "Bold",
                "SemiBold" or "Medium" => "SemiBold",
                _ => "Regular",
            };
            face = Faced(new OpenerFont($"Montserrat-{weight}", "Montserrat", weight));
        }
        if (face is null) return null;
        using var probe = new SKFont(face, 20);
        return probe.ContainsGlyphs(letters) ? face : null;
    }

    /// <summary>Gold foil: a gradient down each line of letters, pale at the top, rich in the middle, deep at the foot, as light falls on embossed foil.</summary>
    private SKShader Foil(float pad, float lineHeight, float size)
    {
        var top = pad;
        var bottom = pad + size * 0.75f;
        return SKShader.CreateLinearGradient(new SKPoint(0, top), new SKPoint(0, bottom),
            [new SKColor(0xFF, 0xF1, 0xC4), new SKColor(0xE9, 0xC4, 0x6A), new SKColor(0xB8, 0x86, 0x2E), new SKColor(0xF0, 0xD0, 0x80), new SKColor(0x9A, 0x6A, 0x1E)],
            [0, 0.3f, 0.55f, 0.75f, 1], SKShaderTileMode.Mirror);
    }

    // MARK: Outlines (traced titles and constellations)

    /// <summary>
    /// A title's letters as outlines: each closed stroke (an "o" has two) with its length, in
    /// reading order, so a tracing can draw them one after another or all together.
    /// </summary>
    private sealed class TracedOutline : IDisposable
    {
        public List<(SKPath Path, float Length, float Left)> Contours { get; } = [];

        public float Total { get; set; }

        /// <summary>Points along the outlines, a few per stroke, with which stroke each is on (for the constellation).</summary>
        public List<(SKPoint Point, int Contour)> Points { get; } = [];

        /// <summary>The whole outline glowing, drawn once (neon).</summary>
        public SKImage? Glow { get; set; }

        public void Dispose()
        {
            foreach (var c in Contours) c.Path.Dispose();
            Glow?.Dispose();
        }
    }

    /// <summary>The outlines of the lines exactly where <see cref="DrawTracked"/> drew their letters (an accent sits on its letter).</summary>
    private static TracedOutline Outline(SKFont font, List<(string Text, float Width)> lines, float[] starts, float[] baselines, float tracking)
    {
        var outline = new TracedOutline();
        var all = new List<(SKPath, float, float)>();
        for (var row = 0; row < lines.Count; row++)
        {
            var text = lines[row].Text;
            if (text.Length == 0) continue;
            var widths = font.GetGlyphWidths(text, out var bounds);
            var runes = text.EnumerateRunes().ToList();
            var positions = new SKPoint[widths.Length];
            if (widths.Length == runes.Count)
            {
                var metrics = font.Metrics;
                var lift = Math.Max(0, metrics.CapHeight - metrics.XHeight);
                var at = 0f;
                var (baseLeft, baseWidth, capital, stacked) = (0f, 0f, false, 0f);
                for (var i = 0; i < widths.Length; i++)
                {
                    if (IsMark(runes[i]))
                    {
                        var ink = bounds[i];
                        var above = ink.Bottom < -metrics.XHeight * 0.5f;
                        positions[i] = new SKPoint(starts[row] + baseLeft + baseWidth / 2 - (ink.Left + ink.Right) / 2, baselines[row] + (above ? -(capital ? lift : 0) - stacked : 0));
                        if (above) stacked += ink.Height * 1.1f;
                        continue;
                    }
                    positions[i] = new SKPoint(starts[row] + at, baselines[row]);
                    (baseLeft, baseWidth, stacked) = (at, widths[i], 0f);
                    capital = System.Text.Rune.IsUpper(runes[i]) || (System.Text.Rune.IsLetter(runes[i]) && bounds[i].Top < -metrics.XHeight * 1.15f && !System.Text.Rune.IsLower(runes[i]));
                    at += widths[i] + tracking * font.Size;
                }
            }
            else
            {
                var at = starts[row];
                for (var i = 0; i < widths.Length; i++)
                {
                    positions[i] = new SKPoint(at, baselines[row]);
                    at += widths[i];
                }
            }
            using var path = font.GetTextPath(text, positions);
            using var measure = new SKPathMeasure(path, false);
            do
            {
                var length = measure.Length;
                if (length <= 0.5f) continue;
                var piece = new SKPath();
                measure.GetSegment(0, length, piece, true);
                all.Add((piece, length, piece.Bounds.Left + row * 100000f));
            }
            while (measure.NextContour());
        }
        // Reading order: line by line, then left to right (a letter's inner stroke follows its outer one).
        foreach (var c in all.OrderBy(c => c.Item3)) outline.Contours.Add((c.Item1, c.Item2, c.Item3 % 100000f));
        outline.Total = outline.Contours.Sum(c => c.Length);

        // A few points on each stroke for the stars: about one every quarter of a letter's height.
        var spacing = font.Size * 0.3f;
        for (var k = 0; k < outline.Contours.Count; k++)
        {
            var (path, length, _) = outline.Contours[k];
            using var measure = new SKPathMeasure(path, true);
            var count = length < font.Size * 0.18f ? 1 : Math.Clamp((int)Math.Round(length / spacing), 3, 16);
            for (var i = 0; i < count; i++)
                if (measure.GetPosition(length * i / count, out var point)) outline.Points.Add((point, k));
        }
        return outline;
    }

    /// <summary>
    /// A traced title (Ink, Neon): a thin line draws each letter's outline, then the letters fill.
    /// Ink writes one stroke after another, like a pen; neon draws them all at once, a little
    /// apart, then the tubes flicker on.
    /// </summary>
    private void DrawTraced(SKCanvas canvas, Sprite sprite, TextMotion motion, SKRect place)
    {
        var state = KineticText.State(motion, 0, 1);
        var staying = 1 - Easing.InCubic(Easing.Clamp01(motion.Exit));
        if (sprite.Outline is not { } outline || outline.Total <= 0)
        {
            DrawPiece(canvas, sprite, new SKRect(0, 0, place.Width, place.Height), place, state with { Reveal = 1 });
            return;
        }
        if (motion.Enter <= 0 || staying <= 0) return;
        var trace = motion.Enter >= 1 ? 1 : state.Reveal;
        var fill = motion.Enter >= 1 ? staying : state.Opacity;
        canvas.Save();
        canvas.Translate(place.Left, place.Top);
        if (style.Scene == TitleScene.Neon) DrawNeonTubes(canvas, sprite, outline, trace, fill, motion, staying);
        else DrawInkStrokes(canvas, sprite, outline, trace, fill, staying);
        canvas.Restore();
    }

    private void DrawInkStrokes(SKCanvas canvas, Sprite sprite, TracedOutline outline, double trace, double fill, double staying)
    {
        var ink = new SKColor(0xF7, 0xEF, 0xE2);
        // The fill comes up like ink soaking in: soft at first, then sharp.
        if (fill > 0.002)
        {
            var sigma = (float)((1 - fill) * sprite.Size * 0.03);
            using var blur = sigma > 0.4f ? SKImageFilter.CreateBlur(sigma, sigma) : null;
            using var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(fill)), ImageFilter = blur };
            canvas.DrawImage(sprite.Image, 0, 0, Smooth, paint);
        }
        var stroke = (1 - 0.75 * Easing.Smooth(fill)) * staying;
        if (stroke <= 0.01) return;
        using var pen = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = Math.Max(1f, 0.0022f * Height), StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, Color = ink.WithAlpha(Alpha(0.95 * stroke)) };
        var drawn = (float)(trace * outline.Total);
        SKPoint? nib = null;
        using var segment = new SKPath();
        foreach (var (path, length, _) in outline.Contours)
        {
            if (drawn <= 0) break;
            var part = Math.Min(length, drawn);
            drawn -= length;
            if (part >= length)
            {
                canvas.DrawPath(path, pen);
                continue;
            }
            using var measure = new SKPathMeasure(path, false);
            segment.Reset();
            measure.GetSegment(0, part, segment, true);
            canvas.DrawPath(segment, pen);
            if (measure.GetPosition(part, out var head)) nib = head;
        }
        if (nib is { } at && dot is not null)
        {
            // The pen's nib: a small bright point where the line is being drawn.
            var r = 0.012f * Height;
            using var glowPaint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(0.9 * stroke)), BlendMode = SKBlendMode.Plus };
            canvas.DrawImage(dot, new SKRect(at.X - r, at.Y - r, at.X + r, at.Y + r), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None), glowPaint);
        }
    }

    private void DrawNeonTubes(SKCanvas canvas, Sprite sprite, TracedOutline outline, double trace, double fill, TextMotion motion, double staying)
    {
        var tube = accent;
        var n = outline.Contours.Count;
        // Once traced, the tubes flicker on (a fixed pattern, so every render is the same) and then hum.
        var since = Easing.Clamp01((motion.Enter - 0.6) / 0.4);
        var lit = motion.Enter >= 1 ? 1 : since <= 0 ? 0 : Flicker(since);
        var hum = stage is { } st ? 0.93 + 0.05 * Math.Sin(Turn(st) * 9) + 0.02 * Math.Sin(Turn(st) * 23 + 1) : 1;
        // A brief stutter twice a turn, so a held sign feels alive (always at the same moments).
        if (stage is { } s2 && motion.Enter >= 1)
        {
            var ph = s2.Phase % 0.5 * 2;
            if (ph is > 0.62 and < 0.66) hum *= 0.55;
        }
        var glowLevel = lit * hum * staying;

        if (fill > 0.002)
        {
            // The glass of the tubes: the letters filled very faintly.
            using var faint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(0.1 * Math.Min(1, fill + lit) * staying)) };
            canvas.DrawImage(sprite.Image, 0, 0, Smooth, faint);
        }
        if (glowLevel > 0.01)
        {
            outline.Glow ??= NeonGlow(sprite, outline, tube);
            using var add = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(Math.Min(1, glowLevel))), BlendMode = SKBlendMode.Plus };
            canvas.DrawImage(outline.Glow, 0, 0, Smooth, add);
        }
        using var colour = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = 0.0048f * Height, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, Color = tube.WithAlpha(Alpha(0.9 * staying)) };
        using var core = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = Math.Max(1f, 0.0016f * Height), StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, Color = Mix(tube, SKColors.White, 0.8).WithAlpha(Alpha(staying * (0.6 + 0.4 * lit))) };
        using var segment = new SKPath();
        for (var k = 0; k < n; k++)
        {
            var (path, length, _) = outline.Contours[k];
            var p = trace >= 1 ? 1 : Easing.Clamp01((trace - 0.5 * k / Math.Max(1, n)) / 0.5);
            if (p <= 0) continue;
            if (p >= 1)
            {
                canvas.DrawPath(path, colour);
                canvas.DrawPath(path, core);
                continue;
            }
            using var measure = new SKPathMeasure(path, false);
            segment.Reset();
            measure.GetSegment(0, (float)(length * p), segment, true);
            canvas.DrawPath(segment, colour);
            canvas.DrawPath(segment, core);
            if (glint is not null && measure.GetPosition((float)(length * p), out var head))
            {
                var r = 0.02f * Height;
                using var spark = new SKPaint { Color = Mix(tube, SKColors.White, 0.6).WithAlpha(220), BlendMode = SKBlendMode.Plus };
                canvas.DrawImage(glint, new SKRect(head.X - r, head.Y - r, head.X + r, head.Y + r), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None), spark);
            }
        }
    }

    /// <summary>A neon sign switching on: off, a flash, off, on, a dip, then steady (0–1 through the switching).</summary>
    private static double Flicker(double u) => u switch
    {
        < 0.1 => 0,
        < 0.18 => 0.9,
        < 0.26 => 0.1,
        < 0.4 => 1,
        < 0.48 => 0.35,
        _ => Easing.Smooth((u - 0.48) / 0.2) * 0.3 + 0.7,
    };

    /// <summary>The whole outline's glow, drawn once: a wide soft stroke and a tighter bright one.</summary>
    private SKImage NeonGlow(Sprite sprite, TracedOutline outline, SKColor tube)
    {
        var info = new SKImageInfo(sprite.Image.Width, sprite.Image.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info) ?? throw new InvalidOperationException("Skia can't make a picture for a neon glow");
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        using var wide = new SKPaint
        {
            IsAntialias = true, IsStroke = true, StrokeWidth = 0.012f * Height, StrokeJoin = SKStrokeJoin.Round, Color = tube.WithAlpha(110),
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 0.016f * Height),
        };
        using var tight = new SKPaint
        {
            IsAntialias = true, IsStroke = true, StrokeWidth = 0.006f * Height, StrokeJoin = SKStrokeJoin.Round, Color = Mix(tube, SKColors.White, 0.3).WithAlpha(150),
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 0.004f * Height),
        };
        foreach (var (path, _, _) in outline.Contours)
        {
            canvas.DrawPath(path, wide);
            canvas.DrawPath(path, tight);
        }
        canvas.Flush();
        return surface.Snapshot();
    }

    /// <summary>
    /// Light uncovers a line from the left through a wide feathered edge (Light Leak): the letters
    /// are fully there behind the edge, fading to nothing a quarter of the line's width ahead of it.
    /// </summary>
    private void DrawRevealed(SKCanvas canvas, Sprite sprite, TextMotion motion, SKRect place)
    {
        var state = KineticText.State(motion, 0, 1);
        if (state.Opacity <= 0.002 || state.Reveal <= 0.002) return;
        var feather = Math.Max(sprite.Width * 0.3f, sprite.Size);
        var left = place.Left + sprite.Pad;
        var edge = left + (float)state.Reveal * (sprite.Width + feather);
        canvas.SaveLayer(place, null);
        var sigma = (float)(state.Blur * sprite.Size);
        using (var blur = sigma > 0.4f ? SKImageFilter.CreateBlur(sigma, sigma) : null)
        using (var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(state.Opacity)), ImageFilter = blur })
            canvas.DrawImage(sprite.Image, place, Smooth, paint);
        using (var shader = SKShader.CreateLinearGradient(new SKPoint(edge - feather, 0), new SKPoint(edge, 0), [SKColors.White, SKColors.White.WithAlpha(0)], SKShaderTileMode.Clamp))
        using (var mask = new SKPaint { Shader = shader, BlendMode = SKBlendMode.DstIn, IsDither = true })
            canvas.DrawRect(place, mask);
        canvas.Restore();
    }

    // MARK: Where the words will be

    private SceneLayout Lay(List<(Sprite? Sprite, OpenerLine? Line, float Height, float GapAfter)> blocks, SKRect column, float bar, float y, OpenerCard card)
    {
        var block = SKRect.Empty;
        SKRect title = SKRect.Empty, titlePlace = SKRect.Empty;
        Sprite? titleSprite = null;
        OpenerLine? titleLine = null;
        float gap = 0;
        foreach (var (sprite, line, height, gapAfter) in blocks)
        {
            if (sprite is not null && line is not null)
            {
                var x = look.Left ? column.Left + bar : column.MidX - sprite.Width / 2;
                var rect = new SKRect(x, y, x + sprite.Width, y + height);
                block = block.IsEmpty ? rect : SKRect.Union(block, rect);
                if (titleSprite is null && IsTitle(line.Role) || titleSprite is null && line.Role == OpenerRole.Digits)
                {
                    (title, titleSprite, titleLine, gap) = (rect, sprite, line, gapAfter);
                    var top = y + height / 2 - (sprite.Height + 2 * sprite.Pad) / 2;
                    titlePlace = new SKRect(x - sprite.Pad, top, x - sprite.Pad + sprite.Image.Width, top + sprite.Image.Height);
                }
            }
            else
            {
                var rect = new SKRect(column.MidX - 0.1f * Width, y, column.MidX + 0.1f * Width, y + height);
                block = block.IsEmpty ? rect : SKRect.Union(block, rect);
            }
            y += height + gapAfter;
        }
        if (title.IsEmpty) title = block;
        return new SceneLayout(block, title, titleSprite, titleLine, titlePlace, gap, column);
    }

    // MARK: The four moments a set piece is drawn

    /// <summary>Where the last frame's words were laid out, in pixels (empty when it had none): the tests check it's inside the title-safe area.</summary>
    internal SKRect WordsAt { get; private set; }

    private void NoteWords(SKCanvas canvas, SKRect rect)
    {
        var mapped = canvas.TotalMatrix.MapRect(rect);
        WordsAt = WordsAt.IsEmpty ? mapped : SKRect.Union(WordsAt, mapped);
    }

    private void DrawBackdrop(LottieFrame target, SKCanvas canvas, OpenerStage st, OpenerCamera camera)
    {
        // Backdrops cover the whole picture, so they're drawn in bands on several threads (as the
        // background is). Anything they keep (a pattern, a paper layer) is made first, on this thread.
        var view = camera.Layer(OpenerCamera.PictureDepth);
        switch (st.Scene)
        {
            case TitleScene.Glass:
                Banded(target, part => Viewed(part, view, () => DrawGlassLight(part, st)));
                break;
            case TitleScene.Aurora:
                if (MakeAurora(st) is { } aurora)
                {
                    var amount = aurora.Amount;
                    Banded(target, part => Viewed(part, camera.Layer(OpenerCamera.BackgroundDepth), () => DrawAurora(part, aurora.Image, amount)));
                    aurora.Image.Dispose();
                }
                break;
            case TitleScene.Heritage:
                var pattern = AdireFor();
                Banded(target, part => Viewed(part, view, () => DrawAdire(part, st, pattern)));
                break;
            case TitleScene.Paper:
                var layers = PaperFor();
                Banded(target, part => DrawPaperLayers(part, st, camera, layers));
                break;
            case TitleScene.Royal:
                Banded(target, part => DrawVignette(part, 0.6 * Vis(st) * Step(st, 0, 1.2)));
                break;
            case TitleScene.Monolith or TitleScene.Vigil or TitleScene.Constellation:
                Banded(target, part => DrawVignette(part, 0.45 * Step(st, 0, 1.0)));
                break;
        }
    }

    private void DrawBehind(SKCanvas canvas, OpenerCard card, SceneLayout at)
    {
        var st = stage!;
        switch (st.Scene)
        {
            case TitleScene.Glass: DrawGlassPanel(canvas, st, at); break;
            case TitleScene.Halo: DrawHalo(canvas, st, at); break;
            case TitleScene.Editorial: DrawEditorial(canvas, st, at); break;
            case TitleScene.Monolith: Spread(canvas, part => DrawDoorLight(part, st, at)); break;
            case TitleScene.Paper: DrawPaperCard(canvas, st, at); break;
            case TitleScene.Neon: Spread(canvas, part => DrawNeonSpill(part, st, at)); break;
            case TitleScene.Celebration: DrawFallingConfetti(canvas, st); break;
            case TitleScene.Vigil: Spread(canvas, part => DrawVigilLight(part, st, at)); break;
        }
    }

    /// <summary>
    /// Draws a big, soft, full-height piece (the doors, a wash of light) in bands on several
    /// threads, as the background is, keeping the card's camera move. Only for pieces that use
    /// nothing kept or shared (each band draws at once). A small preview just draws it.
    /// </summary>
    private void Spread(SKCanvas canvas, Action<SKCanvas> draw)
    {
        if (into is null || Height < 720 || !ReferenceEquals(canvas, into.Canvas))
        {
            draw(canvas);
            return;
        }
        var matrix = canvas.TotalMatrix;
        Banded(into, part =>
        {
            part.Concat(in matrix);
            draw(part);
        });
    }

    private void DrawFront(SKCanvas canvas, OpenerCard card, SceneLayout at)
    {
        var st = stage!;
        switch (st.Scene)
        {
            case TitleScene.Monolith: Spread(canvas, part => DrawDoors(part, st, at)); break;
            case TitleScene.Constellation: DrawStars(canvas, st, at); break;
            case TitleScene.Royal: DrawCrest(canvas, st, at); break;
            case TitleScene.Celebration: DrawBurst(canvas, st, at); break;
            case TitleScene.Heritage: DrawAdireRules(canvas, st, at); break;
            case TitleScene.Ink: DrawFlourish(canvas, st, at); break;
            case TitleScene.Neon: DrawNeonFrame(canvas, st, at); break;
        }
    }

    private void DrawOverlay(LottieFrame target, OpenerStage st)
    {
        if (st.Scene == TitleScene.LightLeak) Banded(target, part => DrawLightLeak(part, st));
    }

    private void DisposeScenes()
    {
        foreach (var image in sceneImages.Values) image.Dispose();
        sceneImages.Clear();
        foreach (var face in extraFaces.Values.Distinct())
            if (!ReferenceEquals(face, SKTypeface.Default)) face.Dispose();
        extraFaces.Clear();
        auroraSurface?.Dispose();
    }

    /// <summary>A picture made once and kept, by name (a ring of a given size, the paper layers…).</summary>
    private SKImage Kept(string key, Func<SKImage> make)
    {
        if (sceneImages.TryGetValue(key, out var image)) return image;
        image = make();
        sceneImages[key] = image;
        return image;
    }

    /// <summary>A transparent picture of the given size, drawn into once.</summary>
    private static SKImage Painted(int width, int height, Action<SKCanvas> draw)
    {
        using var surface = SKSurface.Create(new SKImageInfo(Math.Max(1, width), Math.Max(1, height), SKColorType.Bgra8888, SKAlphaType.Premul))
                            ?? throw new InvalidOperationException("Skia can't make a picture for a set piece");
        surface.Canvas.Clear(SKColors.Transparent);
        draw(surface.Canvas);
        surface.Canvas.Flush();
        return surface.Snapshot();
    }

    /// <summary>Darkens the edges of the picture, so the middle (and the words) glow.</summary>
    private void DrawVignette(SKCanvas canvas, double amount)
    {
        if (amount <= 0.01) return;
        using var shader = SKShader.CreateRadialGradient(new SKPoint(Width / 2f, Height / 2f), Width * 0.62f,
            [SKColors.Black.WithAlpha(0), SKColors.Black.WithAlpha(Alpha(amount * 0.55)), SKColors.Black.WithAlpha(Alpha(amount))], [0.35f, 0.75f, 1], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader, IsDither = true };
        canvas.DrawRect(0, 0, Width, Height, paint);
    }

    // MARK: The kinetic stack

    /// <summary>
    /// The kinetic stack: the small line, each word of the title and the subtitle as rows of one
    /// justified block, every row exactly as wide as the others (each set at whatever size makes it
    /// so), each title row a different weight. The rows shoot in from alternate sides, each inside
    /// its own slot, and lock; they leave the same way.
    /// </summary>
    private void DrawStack(SKCanvas canvas, OpenerCard card, double phase)
    {
        float w = Width, h = Height;
        var width = Math.Min(0.46f * w, 0.84f * h);
        OpenerFont[] weights = [Weight("Black"), Weight("Regular"), Weight("ExtraBold"), Weight("SemiBold"), Weight("Bold")];
        var rows = new List<(OpenerRole Role, string Text, OpenerFont Font, OpenerLine Line)>();
        var titleRows = 0;
        foreach (var line in card.Lines)
        {
            if (IsTitle(line.Role))
            {
                var words = line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
                // A short word ("&", "of", "a") rides with the next, so no row is a lone giant symbol.
                var grouped = new List<string>();
                for (var i = 0; i < words.Count; i++)
                {
                    var word = words[i];
                    while (word.Length <= 2 && i + 1 < words.Count) word += " " + words[++i];
                    if (word.Length <= 2 && grouped.Count > 0) grouped[^1] += " " + word;
                    else grouped.Add(word);
                }
                // Too many rows wouldn't fit: pair them up.
                while (grouped.Count > 4) grouped = [.. grouped.Chunk(2).Select(c => string.Join(' ', c))];
                foreach (var word in grouped) rows.Add((line.Role, word, weights[titleRows++ % weights.Length], line));
            }
            else
            {
                rows.Add((line.Role, line.Text, line.Role == OpenerRole.Kicker ? Weight("SemiBold") : Weight("Bold"), line));
            }
        }

        var placed = new List<(Sprite Sprite, OpenerLine Line, float Top, float Height, float MarkRoom)>();
        var y = 0f;
        foreach (var (role, text, font, line) in rows)
        {
            var (_, baseSize, _, tracking, caps, _) = StyleOf(role);
            var shown = caps || look.Caps ? text.ToUpperInvariant() : text;
            var natural = MeasureIn(Faced(font), 100, shown, role is OpenerRole.Kicker or OpenerRole.Subtitle ? tracking : 0);
            var limit = IsTitle(role) ? 0.36f * h : role == OpenerRole.Kicker ? 0.05f * h : 0.075f * h;
            var size = natural > 0 ? Math.Min(limit, 100 * width / natural) : baseSize;
            if (role is OpenerRole.Body) size = Math.Min(size, baseSize);
            var sprite = SpriteFor(IsTitle(role) ? OpenerRole.Title : role, shown, w * 4, size, font);
            // Room above for Yoruba's tone marks over capitals, so a row never clips them.
            var markRoom = HasMarksAbove(shown) ? sprite.Size * 0.3f : 0;
            if (placed.Count > 0) y += (IsTitle(role) ? 0.016f : 0.03f) * h + markRoom;
            placed.Add((sprite, line, y, sprite.Height, markRoom));
            y += sprite.Height;
        }
        var total = y;
        var room = 0.8f * h;
        var fit = total > room ? room / total : 1f;
        canvas.Save();
        canvas.Scale(fit, fit, w / 2, h / 2);

        var master = card.Lines.FirstOrDefault(l => IsTitle(l.Role))?.Motion ?? card.Lines[0].Motion;
        var enter = master?.Enter ?? 1;
        var exit = master?.Exit ?? 0;
        var n = placed.Count;
        var turn = 2 * Math.PI * phase;
        var top = h / 2 - total / 2;
        NoteWords(canvas, new SKRect(w / 2 - width / 2, top, w / 2 + width / 2, top + total));
        for (var i = 0; i < n; i++)
        {
            var (sprite, line, rowTop, rowHeight, markRoom) = placed[i];
            var p = Easing.Clamp01(Easing.Clamp01(enter) * (1 + 0.11 * (n - 1)) - 0.11 * i);
            var q = Easing.Clamp01(Easing.Clamp01(exit) * (1 + 0.06 * (n - 1)) - 0.06 * i);
            if (p <= 0 || q >= 1) continue;
            var side = i % 2 == 0 ? -1 : 1;
            var travel = width * 1.08f;
            var x = w / 2 - sprite.Width / 2 + side * (float)(1 - Easing.OutExpo(p)) * travel - side * (float)Easing.InCubic(q) * travel
                    + side * (float)(0.003 * h * Math.Sin(turn + i * 1.3));
            var rowY = top + rowTop;
            var slot = new SKRect(w / 2 - width / 2 - 0.02f * h, rowY - markRoom - 0.01f * h, w / 2 + width / 2 + 0.02f * h, rowY + rowHeight + 0.012f * h);
            canvas.Save();
            canvas.ClipRect(slot, antialias: true);
            using var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(Math.Min(1, p * 5) * (1 - q * 0.5))) };
            canvas.DrawImage(sprite.Image, new SKRect(x - sprite.Pad, rowY + rowHeight / 2 - (sprite.Height + 2 * sprite.Pad) / 2,
                x - sprite.Pad + sprite.Image.Width, rowY + rowHeight / 2 - (sprite.Height + 2 * sprite.Pad) / 2 + sprite.Image.Height), Smooth, paint);
            canvas.Restore();
            // The accent rule under the last title row, wiping across from the left as that row locks.
            if (IsTitle(line.Role) && (i + 1 == n || !IsTitle(placed[i + 1].Line.Role)) && i + 1 < n)
            {
                var wipe = (float)Easing.OutExpo(Easing.Clamp01((p - 0.3) / 0.7)) * (1 - (float)Easing.InCubic(q));
                var ruleY = rowY + rowHeight + 0.008f * h + (placed[i + 1].Top - rowTop - rowHeight - 0.008f * h) / 2 - 0.004f * h;
                using var rule = new SKPaint { Color = accent, IsAntialias = true };
                canvas.DrawRect(new SKRect(w / 2 - width / 2, ruleY, w / 2 - width / 2 + width * wipe, ruleY + 0.006f * h), rule);
            }
        }
        canvas.Restore();
    }

    /// <summary>A Montserrat weight (the stack's rows are all Montserrat, which has every Yoruba letter).</summary>
    private static OpenerFont Weight(string style) => new($"Montserrat-{style}", "Montserrat", style);

    private static float MeasureIn(SKTypeface face, float size, string text, float tracking)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        return Measure(font, text, tracking);
    }

    /// <summary>True when a line has an accent above a letter (a tone mark on a capital needs room above the row).</summary>
    private static bool HasMarksAbove(string text) =>
        text.Normalize(System.Text.NormalizationForm.FormD).EnumerateRunes().Any(r => r.Value is >= 0x0300 and <= 0x0315 && r.Value != 0x0323);
}
