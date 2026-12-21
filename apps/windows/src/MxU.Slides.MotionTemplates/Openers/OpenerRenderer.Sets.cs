using MxU.Slides.Core.Openers;
using SkiaSharp;

namespace MxU.Slides.MotionTemplates.Openers;

/// <summary>
/// Phase 25's set pieces, one by one (OpenerRenderer.Scenes.cs says when each is drawn). Sizes are
/// fractions of the picture's height, so a set piece looks the same in the small preview and the
/// 1080p video. Gradients are dithered, so a soft wash never shows bands on a big TV.
/// </summary>
public sealed partial class OpenerRenderer
{
    private SKSurface? auroraSurface;

    private static readonly SKSamplingOptions Cubic = new(SKCubicResampler.Mitchell);

    /// <summary>A soft round light: <paramref name="colour"/> at the middle fading to nothing at <paramref name="radius"/>.</summary>
    private static void Glow(SKCanvas canvas, SKPoint centre, float radius, SKColor colour, double opacity, SKBlendMode blend = SKBlendMode.Screen)
    {
        if (opacity <= 0.003 || radius <= 0) return;
        var a = Alpha(opacity);
        using var shader = SKShader.CreateRadialGradient(centre, radius,
            [colour.WithAlpha(a), colour.WithAlpha((byte)(a * 0.45)), colour.WithAlpha((byte)(a * 0.12)), colour.WithAlpha(0)], [0, 0.3f, 0.65f, 1], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader, BlendMode = blend, IsDither = true };
        canvas.DrawCircle(centre, radius, paint);
    }

    // MARK: Glass

    /// <summary>Two big soft lights in the palette's colours drifting behind the glass, so it always has something to soften (even on black).</summary>
    private void DrawGlassLight(SKCanvas canvas, OpenerStage st)
    {
        float w = Width, h = Height;
        var turn = Turn(st);
        var amount = Easing.Smooth(Step(st, 0, 1.4)) * Vis(st);
        // Placed at the panel's corners, so the frosting always has colour to soften at its edges.
        Glow(canvas, new SKPoint((float)(0.3 * w + 0.04 * w * Math.Sin(turn)), (float)(0.3 * h + 0.04 * h * Math.Cos(turn))), 0.5f * h, Colour(2), 0.95 * amount);
        Glow(canvas, new SKPoint((float)(0.72 * w - 0.04 * w * Math.Sin(turn + 1)), (float)(0.7 * h + 0.04 * h * Math.Sin(turn * 2))), 0.46f * h, Colour(3), 0.8 * amount);
        Glow(canvas, new SKPoint((float)(0.78 * w + 0.03 * w * Math.Cos(turn)), (float)(0.24 * h)), 0.22f * h, Mix(Colour(3), SKColors.White, 0.4), 0.45 * amount);
    }

    /// <summary>
    /// The frosted panel: it glides in from the right, decelerating hard, and leaves to the left.
    /// Behind it the picture is blurred (Skia's backdrop filter); on it, a faint white tint, a bright
    /// top edge where light catches the glass, a soft shadow beneath, and once the words are in, a
    /// single streak of light across.
    /// </summary>
    private void DrawGlassPanel(SKCanvas canvas, OpenerStage st, SceneLayout at)
    {
        float w = Width, h = Height;
        var arrive = Easing.Bezier(Step(st, 0.1, 1.35), 0.16, 1, 0.3, 1);
        var gone = Easing.Bezier(Easing.Clamp01(st.Out * 1.25), 0.7, 0, 0.84, 0);
        if (arrive <= 0 || gone >= 1) return;
        var panelW = Math.Max(at.Block.Width + 0.24f * h, 0.52f * w);
        var panelH = at.Block.Height + 0.24f * h;
        var dx = (float)((1 - arrive) * 0.5 * w - gone * 0.55 * w);
        var rect = SKRect.Create(at.Block.MidX - panelW / 2 + dx, at.Block.MidY - panelH / 2, panelW, panelH);
        var radius = 0.035f * h;
        var round = new SKRoundRect(rect, radius);
        var opacity = Math.Min(1, arrive * 2.5) * (1 - gone);

        // The soft shadow beneath is drawn once for the panel's size and kept (a big blur each frame is slow).
        var spread = 0.1f * h;
        var shadow = Kept($"glass|shadow|{panelW:0}|{panelH:0}", () => Painted((int)(panelW + 2 * spread), (int)(panelH + 2 * spread), c =>
        {
            using var soft = new SKPaint { Color = SKColors.Black, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 0.035f * h), IsAntialias = true };
            c.DrawRoundRect(new SKRoundRect(SKRect.Create(spread, spread, panelW, panelH), radius), soft);
        }));
        using (var shade = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(0.45 * opacity)) })
            canvas.DrawImage(shadow, rect.Left + 0.01f * h - spread, rect.Top + 0.03f * h - spread, shade);

        // The frosting: what's behind the panel, blurred. Done at a quarter of the size, where a big
        // blur is cheap (and smooth anyway), then enlarged back under the glass.
        if (Frosted(canvas, rect, 0.028f * h) is { } frost)
        {
            using (frost.Image)
            {
                canvas.Save();
                var matrix = canvas.TotalMatrix;
                canvas.ResetMatrix();
                using (var outline = new SKPath())
                {
                    outline.AddRoundRect(round);
                    outline.Transform(matrix);
                    canvas.ClipPath(outline, antialias: true);
                }
                using (var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(opacity)) })
                    canvas.DrawImage(frost.Image, frost.Box, Smooth, paint);
                canvas.Restore();
            }
        }
        canvas.Save();
        canvas.ClipRoundRect(round, antialias: true);
        using (var tint = SKShader.CreateLinearGradient(new SKPoint(rect.Left, rect.Top), new SKPoint(rect.Right, rect.Bottom),
                   [SKColors.White.WithAlpha(Alpha(0.18 * opacity)), SKColors.White.WithAlpha(Alpha(0.07 * opacity)), SKColors.White.WithAlpha(Alpha(0.12 * opacity))], [0, 0.6f, 1], SKShaderTileMode.Clamp))
        using (var paint = new SKPaint { Shader = tint, IsDither = true })
            canvas.DrawRect(rect, paint);
        // A single streak of light across the glass once the words have landed.
        var streak = Step(st, 2.3 + style.Delay, 1.5);
        if (streak is > 0 and < 1 && !st.Held)
        {
            var x = rect.Left - 0.3f * rect.Width + (float)Easing.Smooth(streak) * rect.Width * 1.6f;
            var band = 0.16f * rect.Width;
            var skew = SKMatrix.CreateTranslation(-x, -rect.MidY).PostConcat(SKMatrix.CreateSkew(-0.5f, 0)).PostConcat(SKMatrix.CreateTranslation(x, rect.MidY));
            using var light = SKShader.CreateLinearGradient(new SKPoint(x - band, 0), new SKPoint(x + band, 0),
                [SKColors.White.WithAlpha(0), SKColors.White.WithAlpha(Alpha(0.22 * opacity)), SKColors.White.WithAlpha(0)], [0, 0.5f, 1], SKShaderTileMode.Clamp, skew);
            using var paint = new SKPaint { Shader = light, BlendMode = SKBlendMode.Plus, IsDither = true };
            canvas.DrawRect(rect, paint);
        }
        canvas.Restore();

        // The edge: bright where the light catches the top left, fading round to the bottom right.
        using (var edge = SKShader.CreateLinearGradient(new SKPoint(rect.Left, rect.Top), new SKPoint(rect.Right, rect.Bottom),
                   [SKColors.White.WithAlpha(Alpha(0.7 * opacity)), SKColors.White.WithAlpha(Alpha(0.12 * opacity)), SKColors.White.WithAlpha(Alpha(0.3 * opacity))], [0, 0.55f, 1], SKShaderTileMode.Clamp))
        using (var paint = new SKPaint { Shader = edge, IsStroke = true, StrokeWidth = Math.Max(1, 0.0016f * h), IsAntialias = true })
            canvas.DrawRoundRect(round, paint);
    }

    /// <summary>
    /// What's already drawn behind <paramref name="rect"/> (in the canvas's own units), blurred by
    /// <paramref name="sigma"/>: a small picture and where it goes on the screen (in pixels). Read
    /// straight from the frame's pixels, shrunk to a quarter, blurred there and returned.
    /// </summary>
    private (SKImage Image, SKRect Box)? Frosted(SKCanvas canvas, SKRect rect, float sigma)
    {
        if (into is null || !ReferenceEquals(canvas, into.Canvas)) return null;
        var device = canvas.TotalMatrix.MapRect(rect);
        device.Inflate(2 * sigma, 2 * sigma);
        var box = SKRectI.Intersect(SKRectI.Round(device), new SKRectI(0, 0, Width, Height));
        if (box.Width < 8 || box.Height < 8) return null;
        canvas.Flush();
        var address = System.Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement(into.Pixels, box.Top * into.Stride + box.Left * 4);
        using var pixmap = new SKPixmap(new SKImageInfo(box.Width, box.Height, SKColorType.Bgra8888, SKAlphaType.Premul), address, into.Stride);
        using var behind = SKImage.FromPixels(pixmap);
        if (behind is null) return null;
        var (sw, sh) = (Math.Max(2, box.Width / 4), Math.Max(2, box.Height / 4));
        using var small = SKSurface.Create(new SKImageInfo(sw, sh, SKColorType.Bgra8888, SKAlphaType.Premul));
        if (small is null) return null;
        using (var blur = SKImageFilter.CreateBlur(sigma / 4, sigma / 4, SKShaderTileMode.Clamp))
        using (var paint = new SKPaint { ImageFilter = blur })
            small.Canvas.DrawImage(behind, new SKRect(0, 0, sw, sh), Smooth, paint);
        small.Canvas.Flush();
        return (small.Snapshot(), new SKRect(box.Left, box.Top, box.Right, box.Bottom));
    }

    // MARK: Light leak

    /// <summary>
    /// Warm film light. A big leak crosses the picture once (it passes the title as the title is
    /// uncovered), lifting everything warm as it goes; then a smaller one lingers at the right edge
    /// and breathes, with a faint one low on the left. All added as light ("screen"), never darkening.
    /// </summary>
    private void DrawLightLeak(SKCanvas canvas, OpenerStage st)
    {
        float w = Width, h = Height;
        var vis = Vis(st);
        var turn = Turn(st);
        var hot = new SKColor(0xFF, 0xE9, 0xB8);
        var orange = new SKColor(0xFF, 0x8A, 0x3A);
        var rose = new SKColor(0xFF, 0x4E, 0x6A);
        if (!st.Held)
        {
            var pass = Easing.Bezier(Easing.Clamp01((st.Seconds - 0.3) / 3.4), 0.42, 0, 0.3, 1);
            if (pass is > 0 and < 1)
            {
                var strength = Math.Pow(Math.Sin(pass * Math.PI), 0.8);
                var x = (float)(-0.35 * w + 1.7 * w * pass);
                var y = (float)(0.48 * h - 0.12 * h * Math.Sin(pass * Math.PI));
                Leak(canvas, new SKPoint(x, y), 0.75f * h, 1.9f, 18, orange, 0.85 * strength);
                Leak(canvas, new SKPoint(x + 0.04f * w, y - 0.04f * h), 0.32f * h, 1.6f, 18, hot, 0.9 * strength);
                Leak(canvas, new SKPoint(x - 0.28f * w, y + 0.1f * h), 0.55f * h, 1.4f, -10, rose, 0.5 * strength);
                using var wash = new SKPaint { Color = orange.WithAlpha(Alpha(0.12 * strength)), BlendMode = SKBlendMode.Screen };
                canvas.DrawRect(0, 0, w, h, wash);
            }
        }
        var linger = Easing.Smooth(Step(st, 2.4, 1.8)) * vis;
        if (linger > 0.01)
        {
            var breathe = 0.8 + 0.2 * Math.Sin(turn * 2) + 0.06 * Math.Sin(turn * 5 + 1);
            Leak(canvas, new SKPoint((float)(1.02 * w), (float)(0.28 * h + 0.06 * h * Math.Sin(turn))), 0.6f * h, 1.7f, 25, orange, 0.55 * linger * breathe);
            Leak(canvas, new SKPoint((float)(0.99 * w), (float)(0.22 * h + 0.06 * h * Math.Sin(turn))), 0.22f * h, 1.5f, 25, hot, 0.45 * linger * breathe);
            Leak(canvas, new SKPoint((float)(-0.02 * w), (float)(0.86 * h)), 0.5f * h, 1.5f, -20, rose, 0.3 * linger * (0.85 + 0.15 * Math.Sin(turn + 2)));
        }
    }

    /// <summary>One soft, stretched, tilted patch of light.</summary>
    private static void Leak(SKCanvas canvas, SKPoint centre, float radius, float stretch, float degrees, SKColor colour, double opacity)
    {
        if (opacity <= 0.003) return;
        var a = Alpha(opacity);
        var shape = SKMatrix.CreateScale(1, stretch, centre.X, centre.Y).PostConcat(SKMatrix.CreateRotationDegrees(degrees, centre.X, centre.Y));
        using var shader = SKShader.CreateRadialGradient(centre, radius,
            [colour.WithAlpha(a), colour.WithAlpha((byte)(a * 0.55)), colour.WithAlpha((byte)(a * 0.18)), colour.WithAlpha(0)], [0, 0.25f, 0.6f, 1], SKShaderTileMode.Clamp, shape);
        using var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Screen, IsDither = true };
        canvas.DrawCircle(centre, radius * stretch, paint);
    }

    // MARK: Aurora

    /// <summary>
    /// Three ribbons of light, like the northern lights: each a curtain hanging from a slowly
    /// swaying line, brightest at its foot, with fine vertical folds. Drawn small (a quarter of the
    /// size, where blurring is cheap) and enlarged, which also makes them soft.
    /// </summary>
    private (SKImage Image, double Amount)? MakeAurora(OpenerStage st)
    {
        var (lw, lh) = (Math.Max(64, Width / 4), Math.Max(36, Height / 4));
        auroraSurface ??= SKSurface.Create(new SKImageInfo(lw, lh, SKColorType.Bgra8888, SKAlphaType.Premul));
        if (auroraSurface is null) return null;
        var c = auroraSurface.Canvas;
        c.Clear(SKColors.Transparent);
        var turn = Turn(st);
        var rise = Easing.Smooth(Step(st, 0, 2.6));
        var amount = rise * Vis(st);
        if (amount <= 0.01) return null;
        using (var blur = SKImageFilter.CreateBlur(lw * 0.004f, lh * 0.03f))
        using (var soft = new SKPaint { ImageFilter = blur })
        {
            c.SaveLayer(soft);
            for (var r = 0; r < 3; r++)
            {
                var colour = r switch { 0 => Colour(2), 1 => Colour(3), _ => Mix(Colour(2), Colour(3), 0.5) };
                var baseY = (0.42f + 0.1f * r) * lh + (float)(1 - rise) * 0.3f * lh;
                var amp = (0.06f + 0.015f * r) * lh;
                var curtain = (0.34f - 0.06f * r) * lh;
                using var path = new SKPath();
                var steps = 48;
                var foot = new SKPoint[steps + 1];
                for (var i = 0; i <= steps; i++)
                {
                    var x = -0.1f * lw + 1.2f * lw * i / steps;
                    var u = x / lw;
                    var y = baseY + amp * (float)Math.Sin(u * Math.PI * 2 * (0.7 + 0.25 * r) + turn * (r % 2 == 0 ? 1 : -1) + r * 1.7)
                            + 0.45f * amp * (float)Math.Sin(u * Math.PI * 2 * 2.1 + turn * 2 + r);
                    foot[i] = new SKPoint(x, y);
                }
                path.MoveTo(foot[0].X, foot[0].Y - curtain);
                for (var i = 1; i <= steps; i++) path.LineTo(foot[i].X, foot[i].Y - curtain);
                for (var i = steps; i >= 0; i--) path.LineTo(foot[i]);
                path.Close();
                using var shader = SKShader.CreateLinearGradient(new SKPoint(0, baseY - curtain - amp), new SKPoint(0, baseY + amp),
                    [colour.WithAlpha(0), colour.WithAlpha(70), colour.WithAlpha(200)], [0, 0.6f, 1], SKShaderTileMode.Clamp);
                using var fill = new SKPaint { Shader = shader, IsAntialias = true, IsDither = true };
                c.DrawPath(path, fill);
                // The folds: fine vertical lines of brighter and darker light, drifting slowly sideways.
                c.Save();
                c.ClipPath(path, antialias: true);
                using var fold = new SKPaint { IsAntialias = true, StrokeWidth = Math.Max(1, lw / 260f), Color = Mix(colour, SKColors.White, 0.35) };
                for (var i = 0; i < 70; i++)
                {
                    var hash = (i * 0.618034 + r * 0.31) % 1;
                    var x = (float)(((hash + st.Phase * (r % 2 == 0 ? 0.05 : -0.05)) % 1 + 1) % 1 * 1.2 * lw - 0.1 * lw);
                    fold.Color = fold.Color.WithAlpha((byte)(30 + 70 * ((i * 0.37) % 1)));
                    c.DrawLine(x, 0, x, lh, fold);
                }
                c.Restore();
            }
            c.Restore();
        }
        c.Flush();
        return (auroraSurface.Snapshot(), amount);
    }

    /// <summary>Enlarges the small aurora picture over the whole frame (smooth, not sharp, sampling: it's meant to be soft, and it's four times cheaper).</summary>
    private void DrawAurora(SKCanvas canvas, SKImage image, double amount)
    {
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(amount)), BlendMode = SKBlendMode.Screen, IsDither = true };
        canvas.DrawImage(image, new SKRect(-0.02f * Width, -0.02f * Height, Width * 1.02f, Height * 1.02f), Smooth, paint);
    }

    // MARK: Halo

    /// <summary>
    /// A ring of light round the words, drawn once (a soft aura, a glow and a fine bright line, with
    /// a faint second ring outside it). It draws itself on from the top, clockwise, a bright head
    /// leading; then it breathes, a little bigger and brighter and back, with the background's turn.
    /// </summary>
    private void DrawHalo(SKCanvas canvas, OpenerStage st, SceneLayout at)
    {
        float h = Height;
        var rx = Math.Max(at.Block.Width / 2 + 0.1f * h, 0.3f * h);
        var ry = Math.Max(at.Block.Height / 2 + 0.11f * h, 0.3f * h);
        if (rx > ry * 1.75f) ry = rx / 1.75f;
        ry = Math.Min(ry, 0.45f * h);
        rx = MathF.Round(rx / 4) * 4;
        ry = MathF.Round(ry / 4) * 4;
        var margin = 0.09f * h;
        var ring = Kept($"halo|{rx}|{ry}", () => Painted((int)(2 * (rx + margin)), (int)(2 * (ry + margin)), c =>
        {
            var oval = new SKRect(margin, margin, margin + 2 * rx, margin + 2 * ry);
            var warm = Lighter(accent);
            using (var aura = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = 0.03f * h, Color = accent.WithAlpha(70), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 0.03f * h) })
                c.DrawOval(oval, aura);
            using (var glow = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = 0.008f * h, Color = warm.WithAlpha(170), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 0.007f * h) })
                c.DrawOval(oval, glow);
            using (var line = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = Math.Max(1.2f, 0.0024f * h), Color = Mix(warm, SKColors.White, 0.6) })
                c.DrawOval(oval, line);
            var outer = SKRect.Inflate(oval, 0.02f * h, 0.02f * h);
            using (var faint = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = Math.Max(1, 0.0012f * h), Color = warm.WithAlpha(70) })
                c.DrawOval(outer, faint);
        }));
        var drawn = Easing.Bezier(Step(st, 0.25, 2.1), 0.55, 0, 0.25, 1);
        if (drawn <= 0) return;
        var turn = Turn(st);
        var settled = Easing.Smooth(Step(st, 2.3, 1.2));
        var breathe = 1 + settled * 0.012 * Math.Sin(turn * 3);
        var gone = Easing.Smooth(st.Out);
        var scale = (float)(breathe * (1 + 0.05 * gone));
        var opacity = (0.92 + settled * 0.08 * Math.Sin(turn * 3 + 0.6)) * (1 - gone);
        var centre = new SKPoint(at.Block.MidX, at.Block.MidY);
        var place = new SKRect(centre.X - ring.Width / 2f * scale, centre.Y - ring.Height / 2f * scale, centre.X + ring.Width / 2f * scale, centre.Y + ring.Height / 2f * scale);
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(opacity)), BlendMode = SKBlendMode.Plus };
        if (drawn >= 1)
        {
            canvas.DrawImage(ring, place, Smooth, paint);
            return;
        }
        canvas.SaveLayer(place, paint);
        canvas.DrawImage(ring, place, Smooth);
        // The part drawn so far, by angle from the top.
        var sweep = SKMatrix.CreateRotationDegrees(-90, centre.X, centre.Y);
        var d = (float)drawn;
        using (var shader = SKShader.CreateSweepGradient(centre, [SKColors.White, SKColors.White, SKColors.White.WithAlpha(0), SKColors.White.WithAlpha(0)], [0, Math.Max(0, d - 0.004f), d, 1], sweep))
        using (var mask = new SKPaint { Shader = shader, BlendMode = SKBlendMode.DstIn })
            canvas.DrawRect(place, mask);
        canvas.Restore();
        // The head: a bright point travelling round.
        if (glint is not null)
        {
            var angle = -Math.PI / 2 + drawn * 2 * Math.PI;
            var (ex, ey) = (rx * scale * Math.Cos(angle), ry * scale * Math.Sin(angle));
            var head = new SKPoint(centre.X + (float)ex, centre.Y + (float)ey);
            var r = 0.07f * h;
            using var spark = new SKPaint { Color = Lighter(accent).WithAlpha(Alpha(0.9 * (1 - drawn * drawn))), BlendMode = SKBlendMode.Plus };
            canvas.DrawImage(glint, new SKRect(head.X - r, head.Y - r, head.X + r, head.Y + r), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None), spark);
        }
    }

    // MARK: Editorial

    /// <summary>
    /// The magazine page: the title's first letter, huge, in the left third, rising into place
    /// through a mask; a hairline down the page's fold and another across above the words.
    /// </summary>
    private void DrawEditorial(SKCanvas canvas, OpenerStage st, SceneLayout at)
    {
        float w = Width, h = Height;
        var vis = Vis(st);
        var text = at.TitleLine?.Text ?? "";
        var initial = text.Normalize(System.Text.NormalizationForm.FormC).EnumerateRunes().TakeWhile((r, i) => i == 0 || IsMark(r)).Aggregate("", (a, r) => a + r.ToString());
        if (initial.Length > 0)
        {
            if (look.Caps) initial = initial.ToUpperInvariant();
            var big = SpriteFor(OpenerRole.Title, initial, w, 0.82f * h);
            var rise = Easing.Bezier(Step(st, 0.15, 1.7), 0.16, 1, 0.3, 1);
            var foot = h / 2 + big.Height / 2;
            var x = 0.355f * w - 0.04f * w - big.Width;
            x = Math.Max(0.04f * w, x);
            var y = foot - big.Height + (float)((1 - rise) * 0.4 * h) + (float)(Easing.InCubic(st.Out) * 0.1 * h);
            canvas.Save();
            canvas.ClipRect(new SKRect(0, 0, 0.36f * w, foot + 0.04f * h));
            var place = new SKRect(x - big.Pad, y - big.Pad, x - big.Pad + big.Image.Width, y - big.Pad + big.Image.Height);
            using (var layer = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(vis * Math.Min(1, rise * 2))) })
            {
                canvas.SaveLayer(place, layer);
                canvas.DrawImage(big.Image, place, Smooth);
                using var shader = SKShader.CreateLinearGradient(new SKPoint(0, y), new SKPoint(0, y + big.Height),
                    [accent.WithAlpha(235), Mix(accent, Colour(2), 0.5).WithAlpha(150), Colour(2).WithAlpha(40)], [0, 0.55f, 1], SKShaderTileMode.Clamp);
                using var tint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.SrcIn, IsDither = true };
                canvas.DrawRect(place, tint);
                canvas.Restore();
            }
            canvas.Restore();
        }
        using var hair = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(0.55 * vis)), IsAntialias = true };
        var t = Math.Max(1, 0.0014f * h);
        var down = (float)Easing.Bezier(Step(st, 0.5, 1.3), 0.6, 0, 0.2, 1);
        var foldX = 0.365f * w;
        var (top, bottom) = (at.Block.Top - 0.09f * h, at.Block.Bottom + 0.09f * h);
        canvas.DrawRect(new SKRect(foldX, top, foldX + t, top + (bottom - top) * down), hair);
        var across = (float)Easing.Bezier(Step(st, 0.8, 1.3), 0.6, 0, 0.2, 1);
        var ruleY = at.Block.Top - 0.045f * h;
        canvas.DrawRect(new SKRect(at.Column.Left, ruleY, at.Column.Left + (at.Column.Width * 0.8f) * across, ruleY + t), hair);
    }

    // MARK: Monolith

    private (float Gap, float Centre) DoorGap(OpenerStage st, SceneLayout at)
    {
        var open = st.Held ? 1 : Easing.Bezier(Step(st, 0.2, 2.0), 0.7, 0, 0.18, 1);
        open *= 1 - Easing.Bezier(st.Out, 0.5, 0, 0.5, 1);
        var widest = Math.Clamp(at.Block.Width + 0.3f * Height, 0.5f * Width, 0.8f * Width);
        return ((float)(widest * open), Width / 2f);
    }

    /// <summary>The light between the doors, behind the words: a bright hairline while they're closed, widening and dimming as they part.</summary>
    private void DrawDoorLight(SKCanvas canvas, OpenerStage st, SceneLayout at)
    {
        float w = Width, h = Height;
        var (gap, cx) = DoorGap(st, at);
        var since = Step(st, 0.05, 0.4);
        if (since <= 0) return;
        var warm = Lighter(accent);
        var open = gap / Math.Max(1, 0.8f * w);
        var strength = since * (0.35 + 0.65 * (1 - open)) * Vis(st);
        var half = gap / 2 + 0.05f * w;
        using var shader = SKShader.CreateLinearGradient(new SKPoint(cx - half, 0), new SKPoint(cx + half, 0),
            [warm.WithAlpha(0), warm.WithAlpha(Alpha(0.5 * strength)), Mix(warm, SKColors.White, 0.5).WithAlpha(Alpha(0.85 * strength)), warm.WithAlpha(Alpha(0.5 * strength)), warm.WithAlpha(0)],
            [0, 0.35f, 0.5f, 0.65f, 1], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Screen, IsDither = true };
        canvas.DrawRect(new SKRect(cx - half, -0.1f * h, cx + half, 1.1f * h), paint);
        Glow(canvas, new SKPoint(cx, h * 0.5f), 0.6f * h, warm, 0.35 * strength);
    }

    /// <summary>
    /// The doors: two tall dark slabs, meeting in the middle at first, that part slowly and heavily
    /// (a long, weighted start, then a glide) and stay as pillars either side of the words. Each
    /// has a lit inner edge and casts a soft shadow inward.
    /// </summary>
    private void DrawDoors(SKCanvas canvas, OpenerStage st, SceneLayout at)
    {
        float w = Width, h = Height;
        var (gap, cx) = DoorGap(st, at);
        var deep = Colour(0);
        var body = Mix(Colour(0), Colour(1), 0.45);
        var edge = Lighter(accent);
        foreach (var side in new[] { -1, 1 })
        {
            var inner = cx + side * gap / 2;
            var outer = inner + side * 0.8f * w;
            var slab = side < 0 ? new SKRect(outer, -0.1f * h, inner, 1.1f * h) : new SKRect(inner, -0.1f * h, outer, 1.1f * h);
            // The shadow each slab throws inward, onto the words' space.
            var throwTo = inner - side * 0.07f * w;
            using (var shade = SKShader.CreateLinearGradient(new SKPoint(inner, 0), new SKPoint(throwTo, 0), [SKColors.Black.WithAlpha(150), SKColors.Black.WithAlpha(0)], SKShaderTileMode.Clamp))
            using (var paint = new SKPaint { Shader = shade, IsDither = true })
                canvas.DrawRect(side < 0 ? new SKRect(inner, 0, throwTo, h) : new SKRect(throwTo, 0, inner, h), paint);
            using (var face = SKShader.CreateLinearGradient(new SKPoint(outer, 0), new SKPoint(inner, 0), [deep, body, Mix(body, edge, 0.08)], [0, 0.85f, 1], SKShaderTileMode.Clamp))
            using (var paint = new SKPaint { Shader = face, IsDither = true })
                canvas.DrawRect(slab, paint);
            // A faint sheen down the slab, and the lit edge.
            using (var sheen = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, h), [SKColors.White.WithAlpha(14), SKColors.White.WithAlpha(0), SKColors.White.WithAlpha(8)], [0, 0.6f, 1], SKShaderTileMode.Clamp))
            using (var paint = new SKPaint { Shader = sheen, IsDither = true })
                canvas.DrawRect(slab, paint);
            using (var lit = new SKPaint { Color = edge.WithAlpha(170), IsAntialias = true })
                canvas.DrawRect(side < 0 ? new SKRect(inner - Math.Max(1, 0.0022f * h), -0.1f * h, inner, 1.1f * h) : new SKRect(inner, -0.1f * h, inner + Math.Max(1, 0.0022f * h), 1.1f * h), lit);
        }
    }

    // MARK: Constellation

    private static double Hash(int i, int salt)
    {
        var x = (ulong)(i * 2654435761L + salt * 40503L) ^ 0x9E3779B97F4A7C15UL;
        x ^= x >> 31;
        x *= 0xBF58476D1CE4E5B9UL;
        x ^= x >> 29;
        return (x >> 11) * (1.0 / (1UL << 53));
    }

    /// <summary>
    /// Stars appear scattered over the sky, twinkling; then each travels (on a gentle curve) to a
    /// point on the title's outline, and the points join up, letter by letter. As the title glows
    /// into being the lines fade to a faint trace and the stars stay, twinkling on its letters.
    /// </summary>
    private void DrawStars(SKCanvas canvas, OpenerStage st, SceneLayout at)
    {
        if (at.TitleSprite?.Outline is not { } outline || dot is null) return;
        float w = Width, h = Height;
        var turn = Turn(st);
        var vis = Vis(st);
        var place = at.TitlePlace;
        var title = at.TitleLine?.Opacity ?? 0;
        var points = outline.Points;
        var arrived = new double[points.Count];
        var spots = new SKPoint[points.Count];
        var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None);
        using var paint = new SKPaint { BlendMode = SKBlendMode.Plus };
        var star = Mix(accent, SKColors.White, 0.55);
        for (var i = 0; i < points.Count; i++)
        {
            var target = new SKPoint(place.Left + points[i].Point.X, place.Top + points[i].Point.Y);
            var from = new SKPoint((float)((0.04 + 0.92 * Hash(i, 1)) * w), (float)((0.06 + 0.88 * Hash(i, 2)) * h));
            var appear = Step(st, 0.15 + 0.8 * Hash(i, 3), 0.5);
            var travel = Easing.Bezier(Step(st, 0.9 + 0.55 * Hash(i, 4), 1.15), 0.45, 0, 0.2, 1);
            var bend = (float)(Math.Sin(travel * Math.PI) * (Hash(i, 5) - 0.5) * 0.12 * h);
            var (dx, dy) = (target.X - from.X, target.Y - from.Y);
            var length = MathF.Max(1, MathF.Sqrt(dx * dx + dy * dy));
            spots[i] = new SKPoint(from.X + dx * (float)travel - dy / length * bend, from.Y + dy * (float)travel + dx / length * bend);
            arrived[i] = Easing.Clamp01((travel - 0.85) / 0.15);
            var twinkle = 0.7 + 0.3 * Math.Sin(turn * (3 + (int)(Hash(i, 6) * 4)) + Hash(i, 7) * 6.3);
            var r = (float)((0.004 + 0.004 * Hash(i, 8)) * h * (1 + 0.6 * (1 - arrived[i]) * (1 - travel)));
            paint.Color = star.WithAlpha(Alpha(appear * twinkle * vis));
            canvas.DrawImage(dot, new SKRect(spots[i].X - r * 2.2f, spots[i].Y - r * 2.2f, spots[i].X + r * 2.2f, spots[i].Y + r * 2.2f), sampling, paint);
        }
        // The lines between neighbouring stars on the same stroke, once both have arrived.
        var lineLevel = (0.55 - 0.4 * title) * vis;
        using var line = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = Math.Max(1, 0.0012f * h), BlendMode = SKBlendMode.Plus };
        for (var i = 0; i < points.Count; i++)
        {
            var j = i + 1 < points.Count && points[i + 1].Contour == points[i].Contour ? i + 1 : FirstOf(points, points[i].Contour);
            if (j == i) continue;
            var a = Math.Min(arrived[i], arrived[j]) * lineLevel;
            if (a <= 0.01) continue;
            line.Color = star.WithAlpha(Alpha(a));
            canvas.DrawLine(spots[i], spots[j], line);
        }
        // A few more stars that stay where they are, so the sky isn't empty.
        for (var i = 0; i < 46; i++)
        {
            var spot = new SKPoint((float)(Hash(i, 11) * w), (float)(Hash(i, 12) * h));
            var r = (float)((0.002 + 0.003 * Hash(i, 13)) * h);
            var twinkle = 0.55 + 0.45 * Math.Sin(turn * (2 + (int)(Hash(i, 14) * 5)) + Hash(i, 15) * 6.3);
            paint.Color = SKColors.White.WithAlpha(Alpha(0.55 * twinkle * Step(st, 0.1 + Hash(i, 16), 0.8) * vis));
            canvas.DrawImage(dot, new SKRect(spot.X - r * 2.2f, spot.Y - r * 2.2f, spot.X + r * 2.2f, spot.Y + r * 2.2f), sampling, paint);
        }
    }

    private static int FirstOf(List<(SKPoint Point, int Contour)> points, int contour)
    {
        for (var i = 0; i < points.Count; i++)
            if (points[i].Contour == contour) return i;
        return 0;
    }

    // MARK: Paper

    /// <summary>
    /// Layers of cut paper along the foot of the picture, each with a soft wavy edge and a shadow
    /// cast on the one behind, and a paper sun in the top corner. They slide up one after another
    /// on springs, sit at different depths (the camera's drift moves the nearer ones more), bob
    /// very gently, and slide away at the end.
    /// </summary>
    private static readonly SKColor Cream = new(0xFB, 0xF4, 0xE6);

    /// <summary>The four paper layers and the paper sun, made once (they're kept).</summary>
    private SKImage[] PaperFor()
    {
        var h = Height;
        SKColor[] tints = [Mix(Colour(1), Cream, 0.45), Mix(Colour(2), Cream, 0.4), Mix(Colour(3), Cream, 0.25), Cream];
        var images = new SKImage[5];
        for (var k = 0; k < 4; k++) images[k] = Kept($"paper|{k}", () => PaperLayer(k, tints[k]));
        images[4] = Kept("paper|sun", () => Painted((int)(0.34f * h), (int)(0.34f * h), c =>
        {
            var r = 0.13f * h;
            using var paint = new SKPaint { Color = Mix(Colour(3), Cream, 0.15), IsAntialias = true, ImageFilter = SKImageFilter.CreateDropShadow(0, 0.008f * h, 0.012f * h, 0.012f * h, SKColors.Black.WithAlpha(70)) };
            c.DrawCircle(0.17f * h, 0.17f * h, r, paint);
            using var inner = new SKPaint { Color = Mix(Colour(3), Cream, 0.45), IsAntialias = true, ImageFilter = SKImageFilter.CreateDropShadow(0, 0.005f * h, 0.008f * h, 0.008f * h, SKColors.Black.WithAlpha(50)) };
            c.DrawCircle(0.17f * h, 0.17f * h, r * 0.62f, inner);
        }));
        return images;
    }

    private void DrawPaperLayers(SKCanvas canvas, OpenerStage st, OpenerCamera camera, SKImage[] images)
    {
        float w = Width, h = Height;
        var turn = Turn(st);
        var gone = st.Out;
        // A paper sky: a soft, flat pastel the layers stand against, so the scene is the same
        // whatever is (or isn't) behind it. It comes up at once and goes as the layers fall.
        var sky = Easing.Smooth(Step(st, 0, 0.5)) * (1 - Easing.Smooth(Easing.Clamp01((gone - 0.35) / 0.65)));
        if (sky > 0.01)
        {
            using var shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, h),
                [Mix(Colour(2), Cream, 0.55).WithAlpha(Alpha(sky)), Mix(Colour(3), Cream, 0.7).WithAlpha(Alpha(sky))], SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = shader, IsDither = true };
            canvas.DrawRect(0, 0, w, h, paint);
        }
        for (var k = 0; k < 4; k++)
        {
            var layer = images[k];
            var arrive = Easing.Spring(Step(st, 0.05 + 0.13 * k, 1.2), 0.72);
            var leave = Easing.InCubic(Easing.Clamp01(gone * 1.3 - 0.1 * (3 - k)));
            var depth = 0.4f + 0.25f * k;
            var dx = (float)(camera.X * h * depth);
            var dy = (float)(camera.Y * h * depth + (1 - arrive) * 0.6 * h + leave * 0.6 * h + 0.004 * h * Math.Sin(turn + k * 1.3));
            var top = h - layer.Height;
            canvas.DrawImage(layer, new SKRect(-0.04f * w + dx, top + dy, -0.04f * w + dx + layer.Width, top + dy + layer.Height), Smooth);
        }
        var sun = images[4];
        var pop = Easing.Spring(Step(st, 0.6, 1.0), 0.55) * (1 - Easing.InCubic(gone));
        if (pop > 0.01)
        {
            var (sx, sy) = (0.84f * w + (float)(camera.X * h * 0.3), 0.22f * h + (float)(camera.Y * h * 0.3 + 0.006 * h * Math.Sin(turn * 2)));
            var size = sun.Width * (float)pop;
            using var fade = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(Math.Min(1, sky * 1.5))) };
            canvas.DrawImage(sun, new SKRect(sx - size / 2, sy - size / 2, sx + size / 2, sy + size / 2), Smooth, fade);
        }
    }

    /// <summary>One paper layer: its top edge a sum of slow waves (the same every time), filled down past the foot, with its shadow.</summary>
    private SKImage PaperLayer(int k, SKColor colour)
    {
        float w = Width * 1.08f, h = Height;
        var baseY = (0.2f + 0.065f * k) * h;
        var height = (int)(baseY + 0.32f * h);
        return Painted((int)w, height, c =>
        {
            using var path = new SKPath();
            var steps = 64;
            path.MoveTo(0, height);
            for (var i = 0; i <= steps; i++)
            {
                var x = w * i / steps;
                var u = x / w * 2 * Math.PI;
                var y = 0.1f * h + 0.065f * k * h - (float)(0.045 * h * Math.Sin(u * (1.1 + 0.35 * k) + k * 1.9) + 0.02 * h * Math.Sin(u * (2.7 + 0.2 * k) + k * 0.7) + 0.008 * h * Math.Sin(u * 6.1 + k));
                if (i == 0) path.LineTo(x, y);
                else
                {
                    var px = w * (i - 0.5f) / steps;
                    path.QuadTo(px, y, x, y);
                }
            }
            path.LineTo(w, height);
            path.Close();
            using var shadow = SKImageFilter.CreateDropShadow(0, -0.006f * h, 0.014f * h, 0.014f * h, SKColors.Black.WithAlpha(85));
            using var shader = SKShader.CreateLinearGradient(new SKPoint(0, 0.05f * h), new SKPoint(0, height), [Mix(colour, SKColors.White, 0.08), colour, Mix(colour, SKColors.Black, 0.06)], [0, 0.4f, 1], SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = shader, IsAntialias = true, ImageFilter = shadow, IsDither = true };
            c.DrawPath(path, paint);
        });
    }

    /// <summary>The paper card the words sit on: cream, turned a touch, with a strip of tape at the top; it pops in on a spring just before the words.</summary>
    private void DrawPaperCard(SKCanvas canvas, OpenerStage st, SceneLayout at)
    {
        float h = Height;
        var pop = Easing.Spring(Step(st, 0.35 + style.Delay * 0.4, 0.9), 0.55);
        var gone = Easing.InCubic(Easing.Clamp01(st.Out * 1.2));
        if (pop <= 0.01 || gone >= 1) return;
        var rect = SKRect.Inflate(at.Block, 0.075f * h, 0.065f * h);
        canvas.Save();
        canvas.Translate(rect.MidX, rect.MidY);
        canvas.RotateDegrees(-1.4f);
        canvas.Scale((float)(pop * (1 - 0.3 * gone)));
        canvas.Translate(-rect.MidX, -rect.MidY);
        var opacity = Math.Min(1, pop * 3) * (1 - gone);
        using (var shadow = new SKPaint { Color = SKColors.Black.WithAlpha(Alpha(0.35 * opacity)), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 0.022f * h), IsAntialias = true })
            canvas.DrawRoundRect(new SKRoundRect(SKRect.Create(rect.Left + 0.006f * h, rect.Top + 0.016f * h, rect.Width, rect.Height), 0.012f * h), shadow);
        using (var shader = SKShader.CreateLinearGradient(new SKPoint(0, rect.Top), new SKPoint(0, rect.Bottom), [new SKColor(0xFF, 0xFC, 0xF4), new SKColor(0xF6, 0xEE, 0xDF)], SKShaderTileMode.Clamp))
        using (var card = new SKPaint { Shader = shader, IsAntialias = true, Color = SKColors.White.WithAlpha(Alpha(opacity)), IsDither = true })
            canvas.DrawRoundRect(new SKRoundRect(rect, 0.012f * h), card);
        canvas.Save();
        canvas.Translate(rect.MidX, rect.Top);
        canvas.RotateDegrees(3);
        using (var tape = new SKPaint { Color = Colour(2).WithAlpha(Alpha(0.55 * opacity)), IsAntialias = true })
            canvas.DrawRect(new SKRect(-0.07f * h, -0.02f * h, 0.07f * h, 0.02f * h), tape);
        canvas.Restore();
        canvas.Restore();
    }

    // MARK: Neon

    /// <summary>The sign's light on the wall behind it: two soft colours, coming up as the tubes do.</summary>
    private void DrawNeonSpill(SKCanvas canvas, OpenerStage st, SceneLayout at)
    {
        var lit = at.TitleLine?.Motion is { } m ? (m.Enter >= 1 ? 1 : Easing.Clamp01((m.Enter - 0.6) / 0.4) is var u && u > 0 ? Flicker(u) : 0) : 1;
        var level = lit * Vis(st) * (0.94 + 0.06 * Math.Sin(Turn(st) * 9));
        Glow(canvas, new SKPoint(at.Title.MidX - at.Title.Width * 0.2f, at.Title.MidY), Math.Max(at.Title.Width * 0.7f, 0.4f * Height), accent, 0.28 * level);
        Glow(canvas, new SKPoint(at.Title.MidX + at.Title.Width * 0.25f, at.Title.MidY + 0.05f * Height), Math.Max(at.Title.Width * 0.6f, 0.35f * Height), Colour(2), 0.22 * level);
    }

    /// <summary>A second tube, in the palette's other colour, tracing a rounded frame round the words after the title is lit.</summary>
    private void DrawNeonFrame(SKCanvas canvas, OpenerStage st, SceneLayout at)
    {
        float h = Height;
        var rect = SKRect.Inflate(at.Block, 0.07f * h, 0.06f * h);
        var radius = 0.035f * h;
        var trace = Easing.Bezier(Step(st, 1.3 + style.Delay, 1.3), 0.5, 0, 0.3, 1);
        if (trace <= 0) return;
        var vis = Vis(st);
        var lit = Flicker(Easing.Clamp01((Step(st, 1.3 + style.Delay, 1.3) - 0.95) / 0.05 + 0.48));
        var tube = Colour(2);
        var glowImage = Kept($"neonframe|{rect.Width:0}|{rect.Height:0}", () =>
        {
            var m = 0.06f * h;
            return Painted((int)(rect.Width + 2 * m), (int)(rect.Height + 2 * m), c =>
            {
                var r = new SKRoundRect(new SKRect(m, m, m + rect.Width, m + rect.Height), radius);
                using var wide = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = 0.012f * h, Color = tube.WithAlpha(110), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 0.016f * h) };
                c.DrawRoundRect(r, wide);
            });
        });
        if (trace >= 1)
        {
            var m = (glowImage.Width - rect.Width) / 2;
            using var add = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(lit * vis * (0.93 + 0.05 * Math.Sin(Turn(st) * 9 + 2)))), BlendMode = SKBlendMode.Plus };
            canvas.DrawImage(glowImage, new SKRect(rect.Left - m, rect.Top - m, rect.Right + m, rect.Bottom + m), Smooth, add);
        }
        using var path = new SKPath();
        path.AddRoundRect(new SKRoundRect(rect, radius));
        using var measure = new SKPathMeasure(path, false);
        using var part = new SKPath();
        // Two lines from the top middle, round each side, meeting at the bottom.
        var length = measure.Length;
        var half = (float)(length / 2 * trace);
        var start = length * 0.125f;
        using var colour = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = 0.0042f * h, StrokeCap = SKStrokeCap.Round, Color = tube.WithAlpha(Alpha(0.9 * vis)) };
        using var core = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = Math.Max(1, 0.0014f * h), StrokeCap = SKStrokeCap.Round, Color = Mix(tube, SKColors.White, 0.8).WithAlpha(Alpha(vis)) };
        foreach (var (from, to) in new[] { (start, start + half), (start - half, start) })
        {
            part.Reset();
            if (from < 0)
            {
                measure.GetSegment(length + from, length, part, true);
                measure.GetSegment(0, to, part, true);
            }
            else measure.GetSegment(from, Math.Min(length, to), part, true);
            canvas.DrawPath(part, colour);
            canvas.DrawPath(part, core);
        }
    }

    // MARK: Royal

    /// <summary>
    /// The ornamental frame: a fine gold double rule that draws out from the top middle both ways
    /// round, small diamonds at its corners, and at the top a little crest (a lozenge between two
    /// sprigs of leaves) that settles in last.
    /// </summary>
    private void DrawCrest(SKCanvas canvas, OpenerStage st, SceneLayout at)
    {
        float w = Width, h = Height;
        var vis = Vis(st);
        var drawn = Easing.Bezier(Step(st, 0.3, 2.0), 0.5, 0, 0.2, 1);
        if (drawn <= 0 || vis <= 0) return;
        var rect = SKRect.Inflate(at.Block, 0.12f * h, 0.1f * h);
        if (rect.Width < 0.5f * w) rect = SKRect.Inflate(rect, (0.5f * w - rect.Width) / 2, 0);
        rect.Top = Math.Max(rect.Top, 0.07f * h);
        rect.Bottom = Math.Min(rect.Bottom, 0.93f * h);
        var gold = accent;
        using var foil = SKShader.CreateLinearGradient(new SKPoint(rect.Left, rect.Top), new SKPoint(rect.Right, rect.Bottom),
            [Mix(gold, SKColors.White, 0.5), gold, Mix(gold, SKColors.Black, 0.25), gold, Mix(gold, SKColors.White, 0.4)], [0, 0.25f, 0.5f, 0.75f, 1], SKShaderTileMode.Clamp);
        using var outer = new SKPaint { Shader = foil, IsStroke = true, StrokeWidth = Math.Max(1.2f, 0.0018f * h), IsAntialias = true, Color = SKColors.White.WithAlpha(Alpha(vis)) };
        using var inner = new SKPaint { Shader = foil, IsStroke = true, StrokeWidth = Math.Max(1, 0.0011f * h), IsAntialias = true, Color = SKColors.White.WithAlpha(Alpha(0.6 * vis)) };
        var gapHalf = 0.075f * h;
        foreach (var (box, paint) in new[] { (rect, outer), (SKRect.Inflate(rect, -0.014f * h, -0.014f * h), inner) })
        {
            // Each half starts beside the crest and runs round to the bottom middle.
            using var right = new SKPath();
            right.MoveTo(box.MidX + gapHalf, box.Top);
            right.LineTo(box.Right, box.Top);
            right.LineTo(box.Right, box.Bottom);
            right.LineTo(box.MidX, box.Bottom);
            using var left = new SKPath();
            left.MoveTo(box.MidX - gapHalf, box.Top);
            left.LineTo(box.Left, box.Top);
            left.LineTo(box.Left, box.Bottom);
            left.LineTo(box.MidX, box.Bottom);
            foreach (var half in new[] { right, left })
            {
                using var measure = new SKPathMeasure(half, false);
                using var part = new SKPath();
                measure.GetSegment(0, measure.Length * (float)drawn, part, true);
                canvas.DrawPath(part, paint);
            }
        }
        // Diamonds at the corners, as the line reaches each.
        using var fill = new SKPaint { Shader = foil, IsAntialias = true };
        var corners = new[] { (new SKPoint(rect.Left, rect.Top), 0.28), (new SKPoint(rect.Right, rect.Top), 0.28), (new SKPoint(rect.Left, rect.Bottom), 0.72), (new SKPoint(rect.Right, rect.Bottom), 0.72), (new SKPoint(rect.MidX, rect.Bottom), 0.99) };
        foreach (var (point, when) in corners)
        {
            var s = Easing.BackOut(Easing.Clamp01((drawn - when) / 0.12));
            if (s <= 0) continue;
            fill.Color = SKColors.White.WithAlpha(Alpha(vis));
            Diamond(canvas, point, (float)(0.011 * h * s), fill);
        }
        // The crest.
        var crest = Easing.BackOut(Step(st, 1.9, 0.8));
        if (crest > 0)
        {
            var c = new SKPoint(rect.MidX, rect.Top);
            canvas.Save();
            canvas.Translate(c.X, c.Y);
            canvas.Scale((float)crest);
            fill.Color = SKColors.White.WithAlpha(Alpha(vis * Math.Min(1, crest)));
            Diamond(canvas, new SKPoint(0, 0), 0.022f * h, fill);
            using var hollow = new SKPaint { Color = Colour(1), IsAntialias = true };
            Diamond(canvas, new SKPoint(0, 0), 0.009f * h, hollow);
            using var sprig = new SKPaint { Shader = foil, IsStroke = true, StrokeWidth = Math.Max(1, 0.0014f * h), IsAntialias = true, StrokeCap = SKStrokeCap.Round, Color = fill.Color };
            foreach (var side in new[] { -1f, 1f })
            {
                using var stem = new SKPath();
                stem.MoveTo(side * 0.03f * h, 0.004f * h);
                stem.QuadTo(side * 0.055f * h, -0.012f * h, side * 0.068f * h, -0.002f * h);
                canvas.DrawPath(stem, sprig);
                for (var i = 0; i < 3; i++)
                {
                    var t = 0.3f + 0.3f * i;
                    var x = side * (0.03f + 0.038f * t) * h;
                    var y = (0.004f - 0.016f * t * (1 - t) * 2.2f) * h;
                    canvas.Save();
                    canvas.Translate(x, y);
                    canvas.RotateDegrees(side * (-35 + 15 * i));
                    canvas.DrawOval(new SKRect(-0.0035f * h, -0.009f * h, 0.0035f * h, 0f), fill);
                    canvas.Restore();
                }
            }
            canvas.Restore();
        }
    }

    private static void Diamond(SKCanvas canvas, SKPoint centre, float radius, SKPaint paint)
    {
        using var path = new SKPath();
        path.MoveTo(centre.X, centre.Y - radius);
        path.LineTo(centre.X + radius * 0.72f, centre.Y);
        path.LineTo(centre.X, centre.Y + radius);
        path.LineTo(centre.X - radius * 0.72f, centre.Y);
        path.Close();
        canvas.DrawPath(path, paint);
    }

    // MARK: Celebration

    /// <summary>The colours of a piece of confetti: the palette's bright ones, gold and white.</summary>
    private SKColor Confetti(int i) => (i % 5) switch
    {
        0 => Colour(2),
        1 => Colour(3),
        2 => new SKColor(0xF6, 0xC4, 0x53),
        3 => SKColors.White,
        _ => Mix(Colour(2), Colour(3), 0.5),
    };

    /// <summary>
    /// The moment the title lands: a flash of light from it, a ring racing outward, rays, and two
    /// cannons of confetti from the bottom corners. The confetti flies on real physics (thrown up,
    /// slowed by the air, falling, fluttering and flipping as it goes), worked out from the seconds
    /// since the landing alone, so any frame can be drawn on its own.
    /// </summary>
    private void DrawBurst(SKCanvas canvas, OpenerStage st, SceneLayout at)
    {
        if (st.Held) return;
        float w = Width, h = Height;
        var since = st.Landed;
        if (since < 0 || since > 7) return;
        var centre = new SKPoint(at.Title.MidX, at.Title.MidY);
        var warm = Lighter(accent);
        if (since < 1.1)
        {
            var fade = Math.Pow(1 - since / 1.1, 2);
            Glow(canvas, centre, (float)(0.25 * h + 0.9 * h * Easing.OutCubic(since / 0.8)), Mix(warm, SKColors.White, 0.5), 0.6 * fade, SKBlendMode.Plus);
            var ringLife = Easing.Clamp01(since / 0.9);
            using (var ring = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = (float)(0.008 * h * (1 - ringLife)) + 0.5f, Color = warm.WithAlpha(Alpha(0.7 * (1 - ringLife))), BlendMode = SKBlendMode.Plus })
                canvas.DrawCircle(centre, (float)(0.12 * h + 1.0 * h * Easing.OutCubic(ringLife)), ring);
            var rayLife = Easing.Clamp01(since / 0.75);
            using var ray = new SKPaint { IsAntialias = true, Color = warm.WithAlpha(Alpha(0.45 * (1 - rayLife))), BlendMode = SKBlendMode.Plus };
            for (var i = 0; i < 16; i++)
            {
                var angle = i * Math.PI * 2 / 16 + 0.1;
                var r1 = (float)(0.16 * h + 0.55 * h * Easing.OutExpo(rayLife));
                var r2 = r1 + (float)(0.22 * h * (1 - rayLife) * (0.6 + 0.4 * Hash(i, 30)));
                var (cos, sin) = ((float)Math.Cos(angle), (float)Math.Sin(angle));
                var width = 0.006f * h;
                using var path = new SKPath();
                path.MoveTo(centre.X + cos * r1 - sin * width, centre.Y + sin * r1 + cos * width);
                path.LineTo(centre.X + cos * r2, centre.Y + sin * r2);
                path.LineTo(centre.X + cos * r1 + sin * width, centre.Y + sin * r1 - cos * width);
                path.Close();
                canvas.DrawPath(path, ray);
            }
        }
        using var piece = new SKPaint { IsAntialias = true };
        for (var i = 0; i < 180; i++)
        {
            var t = since - 0.04 * Hash(i, 40);
            if (t <= 0) continue;
            var left = i % 2 == 0;
            var (x0, y0) = (left ? 0.06 * w : 0.94 * w, 1.04 * h);
            var angle = (left ? -1 : 1) * (0.18 + 0.42 * Hash(i, 41)) - Math.PI / 2;
            var speed = (1.5 + 1.1 * Hash(i, 42)) * h;
            var (vx, vy) = (Math.Cos(angle) * speed * (left ? -1 : 1) * -1, Math.Sin(angle) * speed);
            if (!left) vx = -Math.Abs(vx);
            else vx = Math.Abs(vx);
            var k = 1.7 + 1.1 * Hash(i, 43);
            var g = 0.32 * h * k;
            var slow = (1 - Math.Exp(-k * t)) / k;
            var x = x0 + vx * slow + 0.025 * h * Math.Sin(t * (3 + 3 * Hash(i, 44)) + Hash(i, 45) * 6.3) * Math.Min(1, t);
            var y = y0 + g * t / k + (vy - g / k) * slow;
            if (y > 1.1 * h && t > 1) continue;
            var size = (float)((0.011 + 0.008 * Hash(i, 46)) * h);
            var spin = t * (2 + 5 * Hash(i, 47)) * (Hash(i, 48) < 0.5 ? -1 : 1);
            var flip = Math.Cos(t * (5 + 7 * Hash(i, 49)) + Hash(i, 50) * 6.3);
            var colour = Confetti(i);
            if (flip < 0) colour = Mix(colour, SKColors.Black, 0.3);
            piece.Color = colour.WithAlpha(Alpha(Math.Min(1, (7 - since) / 1.5)));
            canvas.Save();
            canvas.Translate((float)x, (float)y);
            canvas.RotateRadians((float)spin);
            canvas.Scale(1, (float)Math.Max(0.12, Math.Abs(flip)));
            if (i % 7 == 0) canvas.DrawCircle(0, 0, size * 0.4f, piece);
            else canvas.DrawRect(new SKRect(-size / 2, -size * 0.22f, size / 2, size * 0.22f), piece);
            canvas.Restore();
        }
    }

    /// <summary>A gentle fall of confetti behind the words while they hold (it comes round with the background, so a loop has no seam).</summary>
    private void DrawFallingConfetti(SKCanvas canvas, OpenerStage st)
    {
        float w = Width, h = Height;
        var amount = (st.Held ? 1 : Easing.Smooth(Easing.Clamp01((st.Landed - 1.2) / 1.5))) * Vis(st);
        if (amount <= 0.01) return;
        var turn = Turn(st);
        using var piece = new SKPaint { IsAntialias = true };
        for (var i = 0; i < 44; i++)
        {
            var trips = 1 + (int)(Hash(i, 60) * 2);
            var fall = (Hash(i, 61) + st.Phase * trips) % 1;
            var x = (float)(Hash(i, 62) * w + 0.03 * w * Math.Sin(turn * (1 + (int)(Hash(i, 63) * 3)) + Hash(i, 64) * 6.3));
            var y = (float)(fall * 1.2 * h - 0.1 * h);
            var size = (float)((0.008 + 0.006 * Hash(i, 65)) * h);
            var flip = Math.Cos(turn * (4 + (int)(Hash(i, 66) * 4)) + Hash(i, 67) * 6.3);
            var colour = Confetti(i);
            if (flip < 0) colour = Mix(colour, SKColors.Black, 0.3);
            piece.Color = colour.WithAlpha(Alpha(0.75 * amount));
            canvas.Save();
            canvas.Translate(x, y);
            canvas.RotateRadians((float)(turn * (Hash(i, 68) < 0.5 ? -2 : 2) + Hash(i, 69) * 6.3));
            canvas.Scale(1, (float)Math.Max(0.15, Math.Abs(flip)));
            canvas.DrawRect(new SKRect(-size / 2, -size * 0.22f, size / 2, size * 0.22f), piece);
            canvas.Restore();
        }
    }

    // MARK: Heritage

    /// <summary>
    /// The Adire field: a grid of squares, each holding one of a few simple motifs in fine lines
    /// (rings, dots, ladders, cross-hatching, nested lozenges, rays, zigzags), repeated by row as
    /// resist-dyed cloth repeats its panels. Original patterns in the spirit of Adire, not copies.
    /// The field draws itself on behind a soft diagonal wave, keeps clear behind the words, and a
    /// faint shimmer passes along it while the words hold.
    /// </summary>
    private SKImage AdireFor() => Kept("adire", () => AdirePattern(Lighter(accent)));

    private void DrawAdire(SKCanvas canvas, OpenerStage st, SKImage pattern)
    {
        float w = Width, h = Height;
        var vis = Vis(st);
        var front = Easing.Bezier(Step(st, 0, 2.6), 0.45, 0, 0.25, 1) * 1.3 - 0.1;
        if (front <= -0.05) return;
        var place = new SKRect(-0.04f * w, -0.04f * h, 1.04f * w, 1.04f * h);
        // The cloth itself: a deep indigo wash, darkest at the edges, that rises with the pattern.
        var dyed = Easing.Smooth(Step(st, 0, 1.6)) * vis;
        if (dyed > 0.01)
        {
            using var cloth = SKShader.CreateRadialGradient(new SKPoint(w / 2, h / 2), 0.62f * w,
                [Colour(2).WithAlpha(Alpha(0.5 * dyed)), Colour(1).WithAlpha(Alpha(0.7 * dyed)), Colour(0).WithAlpha(Alpha(0.85 * dyed))], [0, 0.55f, 1], SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = cloth, IsDither = true };
            canvas.DrawRect(place, paint);
        }
        using (var layer = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(0.62 * vis)) })
        {
            canvas.SaveLayer(place, layer);
            canvas.DrawImage(pattern, place, Smooth);
            var f = (float)front;
            using (var wave = SKShader.CreateLinearGradient(new SKPoint(0, h), new SKPoint(w, 0), [SKColors.White, SKColors.White, SKColors.White.WithAlpha(0)],
                       [0, Math.Clamp(f - 0.12f, 0, 1), Math.Clamp(f, 0.001f, 1)], SKShaderTileMode.Clamp))
            using (var mask = new SKPaint { Shader = wave, BlendMode = SKBlendMode.DstIn })
                canvas.DrawRect(place, mask);
            // Clear behind the words.
            using (var clear = SKShader.CreateRadialGradient(new SKPoint(w / 2, h / 2), 0.6f * h, [SKColors.White.WithAlpha(245), SKColors.White.WithAlpha(150), SKColors.White.WithAlpha(0)], [0, 0.6f, 1], SKShaderTileMode.Clamp,
                       SKMatrix.CreateScale(2.0f, 1, w / 2, h / 2)))
            using (var hole = new SKPaint { Shader = clear, BlendMode = SKBlendMode.DstOut, IsDither = true })
                canvas.DrawRect(place, hole);
            canvas.Restore();
        }
        // The shimmer: a soft band of light travelling along the lines, once a turn.
        var shimmer = Easing.Smooth(Step(st, 2.6, 1.0)) * vis;
        if (shimmer > 0.01)
        {
            var u = (float)(st.Phase * 1.6 - 0.3);
            using var add = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(0.45 * shimmer)), BlendMode = SKBlendMode.Plus };
            canvas.SaveLayer(place, add);
            canvas.DrawImage(pattern, place, Smooth);
            using (var band = SKShader.CreateLinearGradient(new SKPoint(0, h), new SKPoint(w, 0), [SKColors.White.WithAlpha(0), SKColors.White, SKColors.White.WithAlpha(0)],
                       [Math.Clamp(u - 0.12f, 0, 1), Math.Clamp(u, 0, 1), Math.Clamp(u + 0.12f, 0, 1)], SKShaderTileMode.Clamp))
            using (var mask = new SKPaint { Shader = band, BlendMode = SKBlendMode.DstIn })
                canvas.DrawRect(place, mask);
            canvas.Restore();
        }
    }

    private SKImage AdirePattern(SKColor line)
    {
        float w = Width * 1.08f, h = Height * 1.08f;
        var tile = 0.22f * Height;
        // Alternate panels are dyed a shade lighter and darker, as resist-dyed cloth is.
        var light = Mix(Colour(1), Colour(2), 0.55).WithAlpha(120);
        var dark = Colour(0).WithAlpha(110);
        return Painted((int)w, (int)h, c =>
        {
            using var fill = new SKPaint { IsAntialias = false };
            using var pen = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = Math.Max(1, 0.0016f * Height), Color = line, StrokeCap = SKStrokeCap.Round };
            using var grid = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = Math.Max(1, 0.0011f * Height), Color = line.WithAlpha(140) };
            using var dotPaint = new SKPaint { IsAntialias = true, Color = line };
            var columns = (int)Math.Ceiling(w / tile);
            var rows = (int)Math.Ceiling(h / tile);
            var offsetX = (w - columns * tile) / 2;
            var offsetY = (h - rows * tile) / 2;
            // Each row repeats a pair of motifs, as a cloth's panels do; the pairs follow one another down the cloth.
            int[][] pairs = [[0, 1], [3, 4], [2, 5], [6, 0], [4, 1], [5, 3]];
            for (var r = 0; r < rows; r++)
                for (var col = 0; col < columns; col++)
                {
                    var x = offsetX + col * tile;
                    var y = offsetY + r * tile;
                    fill.Color = (r + col) % 2 == 0 ? light : dark;
                    c.DrawRect(new SKRect(x, y, x + tile, y + tile), fill);
                    c.DrawRect(new SKRect(x, y, x + tile, y + tile), grid);
                    var motif = pairs[r % pairs.Length][col % 2];
                    Motif(c, motif, new SKRect(x, y, x + tile, y + tile), pen, dotPaint);
                }
        });
    }

    private static void Motif(SKCanvas c, int motif, SKRect box, SKPaint pen, SKPaint dot)
    {
        var (cx, cy, s) = (box.MidX, box.MidY, box.Width);
        switch (motif)
        {
            case 0: // rings
                c.DrawCircle(cx, cy, 0.36f * s, pen);
                c.DrawCircle(cx, cy, 0.24f * s, pen);
                c.DrawCircle(cx, cy, 0.12f * s, pen);
                c.DrawCircle(cx, cy, 0.03f * s, dot);
                break;
            case 1: // a square of dots
                for (var i = -1; i <= 1; i++)
                    for (var j = -1; j <= 1; j++)
                        c.DrawCircle(cx + i * 0.24f * s, cy + j * 0.24f * s, (i == 0 && j == 0 ? 0.05f : 0.032f) * s, dot);
                break;
            case 2: // a ladder
                c.DrawLine(cx, box.Top + 0.12f * s, cx, box.Bottom - 0.12f * s, pen);
                for (var i = 0; i < 5; i++)
                {
                    var y = box.Top + (0.18f + 0.16f * i) * s;
                    c.DrawLine(box.Left + 0.18f * s, y, box.Right - 0.18f * s, y, pen);
                }
                break;
            case 3: // cross-hatching inside a square
                c.Save();
                var inner = SKRect.Inflate(box, -0.14f * s, -0.14f * s);
                c.DrawRect(inner, pen);
                c.ClipRect(inner);
                for (var i = -3; i <= 3; i++)
                {
                    var d = i * 0.16f * s;
                    c.DrawLine(cx + d - s, cy - s, cx + d + s, cy + s, pen);
                    c.DrawLine(cx + d + s, cy - s, cx + d - s, cy + s, pen);
                }
                c.Restore();
                break;
            case 4: // nested lozenges
                foreach (var r in new[] { 0.38f, 0.25f, 0.12f })
                {
                    using var path = new SKPath();
                    path.MoveTo(cx, cy - r * s);
                    path.LineTo(cx + r * s, cy);
                    path.LineTo(cx, cy + r * s);
                    path.LineTo(cx - r * s, cy);
                    path.Close();
                    c.DrawPath(path, pen);
                }
                break;
            case 5: // rays round a small ring
                c.DrawCircle(cx, cy, 0.1f * s, pen);
                for (var i = 0; i < 12; i++)
                {
                    var a = i * Math.PI / 6;
                    var (cos, sin) = ((float)Math.Cos(a), (float)Math.Sin(a));
                    c.DrawLine(cx + cos * 0.17f * s, cy + sin * 0.17f * s, cx + cos * 0.36f * s, cy + sin * 0.36f * s, pen);
                }
                break;
            default: // zigzags
                for (var row = 0; row < 3; row++)
                {
                    using var path = new SKPath();
                    var y = box.Top + (0.28f + 0.22f * row) * s;
                    path.MoveTo(box.Left + 0.14f * s, y);
                    for (var i = 1; i <= 6; i++) path.LineTo(box.Left + (0.14f + 0.12f * i) * s, y + (i % 2 == 1 ? -0.07f : 0.07f) * s + 0.035f * s - 0.035f * s);
                    c.DrawPath(path, pen);
                }
                break;
        }
    }

    /// <summary>Fine rules above and below the words, drawing out from the middle, each ending in a small diamond: a border, as on the cloth.</summary>
    private void DrawAdireRules(SKCanvas canvas, OpenerStage st, SceneLayout at)
    {
        float h = Height;
        var grow = Easing.Bezier(Step(st, 0.5, 1.4), 0.5, 0, 0.2, 1) * Vis(st);
        if (grow <= 0.01) return;
        var half = (float)((Math.Max(at.Block.Width / 2 + 0.06f * h, 0.3f * h)) * grow);
        var t = Math.Max(1, 0.0016f * h);
        using var paint = new SKPaint { Color = Lighter(accent).WithAlpha(Alpha(0.85 * Vis(st))), IsAntialias = true };
        foreach (var y in new[] { at.Block.Top - 0.06f * h, at.Block.Bottom + 0.06f * h })
        {
            canvas.DrawRect(new SKRect(at.Block.MidX - half, y - t / 2, at.Block.MidX + half, y + t / 2), paint);
            Diamond(canvas, new SKPoint(at.Block.MidX - half, y), 0.008f * h, paint);
            Diamond(canvas, new SKPoint(at.Block.MidX + half, y), 0.008f * h, paint);
            Diamond(canvas, new SKPoint(at.Block.MidX, y), 0.006f * h * (float)grow, paint);
        }
    }

    // MARK: Ink

    /// <summary>A flourish under the written title: a hook, then one long easy curve, drawn on as if signed once the title has filled.</summary>
    private void DrawFlourish(SKCanvas canvas, OpenerStage st, SceneLayout at)
    {
        float h = Height;
        var sign = Easing.Bezier(Step(st, 2.4 + style.Delay, 1.0), 0.4, 0, 0.3, 1);
        if (sign <= 0) return;
        var (l, tw) = (at.Title.Left, Math.Max(at.Title.Width, 0.3f * h));
        if (at.Title.Width < 0.3f * h) l = at.Title.MidX - tw / 2;
        var y = at.Title.Bottom + Math.Max(0.02f * h, at.Gap * 0.35f);
        using var path = new SKPath();
        path.MoveTo(l + 0.1f * tw, y + 0.012f * h);
        path.CubicTo(l + 0.02f * tw, y - 0.022f * h, l + 0.15f * tw, y - 0.04f * h, l + 0.17f * tw, y - 0.002f * h);
        path.CubicTo(l + 0.22f * tw, y + 0.03f * h, l + 0.55f * tw, y + 0.022f * h, l + 0.76f * tw, y + 0.004f * h);
        path.CubicTo(l + 0.88f * tw, y - 0.006f * h, l + 0.97f * tw, y - 0.012f * h, l + 1.03f * tw, y - 0.028f * h);
        using var measure = new SKPathMeasure(path, false);
        using var part = new SKPath();
        measure.GetSegment(0, measure.Length * (float)sign, part, true);
        using var pen = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = Math.Max(1.2f, 0.0026f * h), StrokeCap = SKStrokeCap.Round, Color = accent.WithAlpha(Alpha(0.9 * Vis(st))) };
        canvas.DrawPath(part, pen);
    }

    // MARK: Vigil

    /// <summary>
    /// One warm light beneath the words, like a candle in a dark room: a small bright heart, a wide
    /// soft glow that breathes slowly (with a faint, uneven flicker), and a thin line of light
    /// spreading out either side, as if on a surface.
    /// </summary>
    private void DrawVigilLight(SKCanvas canvas, OpenerStage st, SceneLayout at)
    {
        float w = Width, h = Height;
        var grow = Easing.Smooth(Step(st, 0.1, 2.0)) * Vis(st);
        if (grow <= 0.01) return;
        var turn = Turn(st);
        var breathe = 0.86 + 0.09 * Math.Sin(turn * 2) + 0.03 * Math.Sin(turn * 7 + 1) + 0.02 * Math.Sin(turn * 13 + 2);
        var amber = new SKColor(0xFF, 0xB8, 0x6E);
        var source = new SKPoint(at.Block.MidX, Math.Min(at.Block.Bottom + 0.12f * h, 0.9f * h));
        Glow(canvas, source, 0.62f * h, amber, 0.3 * grow * breathe);
        Glow(canvas, source, 0.16f * h, amber, 0.45 * grow * breathe);
        Glow(canvas, source, 0.035f * h, Mix(amber, SKColors.White, 0.7), 0.95 * grow, SKBlendMode.Plus);
        var spread = (float)(Easing.Bezier(Step(st, 0.6, 2.2), 0.5, 0, 0.2, 1) * 0.3 * w);
        if (spread > 1)
        {
            using var shader = SKShader.CreateLinearGradient(new SKPoint(source.X - spread, 0), new SKPoint(source.X + spread, 0),
                [amber.WithAlpha(0), amber.WithAlpha(Alpha(0.7 * grow)), Mix(amber, SKColors.White, 0.6).WithAlpha(Alpha(0.9 * grow)), amber.WithAlpha(Alpha(0.7 * grow)), amber.WithAlpha(0)],
                [0, 0.3f, 0.5f, 0.7f, 1], SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Screen, IsDither = true };
            var t = Math.Max(1, 0.0016f * h);
            canvas.DrawRect(new SKRect(source.X - spread, source.Y + 0.012f * h, source.X + spread, source.Y + 0.012f * h + t), paint);
        }
    }
}
