using MxU.Slides.Core.Openers;
using MxU.Slides.MotionTemplates.Lottie;
using SkiaSharp;

namespace MxU.Slides.MotionTemplates.Openers;

/// <summary>
/// Phase 19's production on top of Phase 13's drawing: the camera, particles, kinetic words,
/// light, shapes, chips, split layouts, bars, grain and flash. Everything here draws what the
/// frame's description says, and nothing else: the decisions are all in the plan
/// (Core/Openers/OpenerPlan.cs), so they can be tested without pixels.
/// <para>
/// <b>Keeping it quick.</b> 1080p must draw at least as fast as it plays on a mid-range laptop.
/// So the costly things are made once and then only placed: a soft dot and a bokeh disc for every
/// particle, a glint, a tile of film grain; each line's words are still drawn once into a sprite,
/// and a moving word or letter is just a piece of that sprite drawn somewhere else. The only work
/// that grows with the screen (the grain) is shared among the crew's threads, like the background.
/// </para>
/// </summary>
public sealed partial class OpenerRenderer
{
    private const int GrainTile = 256;

    private readonly OpenerStyle style;
    private readonly SKColor[] colours;
    private SKImage? dot;
    private SKImage? disc;
    private SKImage? glint;
    private SKImage? grainTile;

    /// <summary>Makes the small pictures the particles, the glint and the grain are drawn with. They're greyscale masks: drawn, they take the paint's colour.</summary>
    private void MakeLightPictures()
    {
        const int size = 64;
        dot = Mask(size, (x, y) => Math.Exp(-(x * x + y * y) * 4.5));
        // A lens's out-of-focus disc: nearly flat, a slightly brighter rim, a soft edge.
        disc = Mask(size, (x, y) =>
        {
            var r = Math.Sqrt(x * x + y * y);
            return r >= 1 ? 0 : (0.55 + 0.25 * Math.Pow(r, 6)) * Math.Clamp((1 - r) / 0.08, 0, 1);
        });
        // Four thin rays and a bright heart.
        glint = Mask(size * 2, (x, y) =>
        {
            var (ax, ay) = (Math.Abs(x), Math.Abs(y));
            var rays = Math.Exp(-ay * ay * 900) * (1 - ax) + Math.Exp(-ax * ax * 900) * (1 - ay);
            return Math.Clamp(rays + Math.Exp(-(x * x + y * y) * 60), 0, 1);
        });
        if (style.Grain)
        {
            // Grey noise around mid-grey: drawn with "overlay" it leaves the picture's brightness alone and adds only texture.
            var pixels = new byte[GrainTile * GrainTile * 4];
            var state = 0x2545F4914F6CDD1DUL;
            for (var i = 0; i < GrainTile * GrainTile; i++)
            {
                state ^= state << 13;
                state ^= state >> 7;
                state ^= state << 17;
                var noise = (int)(state % 1000) / 1000.0 + (int)((state >> 20) % 1000) / 1000.0 - 1;
                var grey = (byte)Math.Clamp(128 + noise * 90, 0, 255);
                pixels[i * 4] = pixels[i * 4 + 1] = pixels[i * 4 + 2] = grey;
                pixels[i * 4 + 3] = 255;
            }
            grainTile = SKImage.FromPixelCopy(new SKImageInfo(GrainTile, GrainTile, SKColorType.Bgra8888, SKAlphaType.Opaque), pixels, GrainTile * 4);
        }
    }

    private static SKImage Mask(int size, Func<double, double, double> alpha)
    {
        var pixels = new byte[size * size];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var (u, v) = ((x + 0.5) / size * 2 - 1, (y + 0.5) / size * 2 - 1);
                pixels[y * size + x] = (byte)Math.Round(Math.Clamp(alpha(u, v), 0, 1) * 255);
            }
        return SKImage.FromPixelCopy(new SKImageInfo(size, size, SKColorType.Alpha8, SKAlphaType.Premul), pixels, size);
    }

    private void DisposeLightPictures()
    {
        dot?.Dispose();
        disc?.Dispose();
        glint?.Dispose();
        grainTile?.Dispose();
    }

    /// <summary>A colour of the palette: 0 the deepest to 3 the highlight; −1 white.</summary>
    private SKColor Colour(int index) => index < 0 || colours.Length == 0 ? SKColors.White : colours[Math.Min(index, colours.Length - 1)];

    /// <summary>The middle colour that plates and chips are filled with: strong enough for white words on it.</summary>
    private SKColor Plate => colours.Length >= 3 ? colours[^2] : accent;

    /// <summary>A paler version of a colour, for light.</summary>
    private static SKColor Lighter(SKColor c) => new((byte)(c.Red + (255 - c.Red) * 0.55), (byte)(c.Green + (255 - c.Green) * 0.55), (byte)(c.Blue + (255 - c.Blue) * 0.55));

    // MARK: The camera

    /// <summary>Moves the canvas as <paramref name="view"/> sees the picture: zoomed about the middle, then shifted.</summary>
    private void Apply(SKCanvas canvas, OpenerCamera view)
    {
        if (view.IsStill) return;
        canvas.Translate(Width / 2f + (float)(view.X * Height), Height / 2f + (float)(view.Y * Height));
        canvas.Scale((float)view.Zoom);
        canvas.Translate(-Width / 2f, -Height / 2f);
    }

    private void Viewed(SKCanvas canvas, OpenerCamera view, Action draw)
    {
        if (view.IsStill)
        {
            draw();
            return;
        }
        canvas.Save();
        Apply(canvas, view);
        draw();
        canvas.Restore();
    }

    // MARK: Particles, bars, grain and flash

    /// <summary>Draws the particles (onto the background's picture, so they move with it when the camera does).</summary>
    private void DrawParticles(SKCanvas canvas, IReadOnlyList<Particle> particles)
    {
        var bokeh = style.Particles == ParticleKind.Bokeh;
        var image = bokeh ? disc! : dot!;
        using var paint = new SKPaint { IsAntialias = true, BlendMode = style.Particles == ParticleKind.Snow ? SKBlendMode.SrcOver : SKBlendMode.Plus };
        var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None);
        foreach (var p in particles)
        {
            // A small dot is drawn bigger than its radius: its soft edge is most of it.
            var r = (float)(p.Radius * Height * (bokeh ? 1 : 2.2));
            if (r < 0.4f || p.Opacity <= 0.003) continue;
            var (x, y) = ((float)(p.X * Width), (float)(p.Y * Height));
            paint.Color = Colour(p.Colour).WithAlpha(Alpha(p.Opacity));
            canvas.DrawImage(image, new SKRect(x - r, y - r, x + r, y + r), sampling, paint);
        }
    }

    /// <summary>Cinema bars: a 2.39:1 picture inside the 16:9 one, coming in from the edges.</summary>
    /// <summary>The height of one cinema bar when fully in: what's left between them is 2.39:1.</summary>
    private float LetterboxBar => (float)Math.Max(0, Height * (1 - Width / 2.39 / Height) / 2);

    private void DrawLetterbox(SKCanvas canvas, double amount)
    {
        var bar = LetterboxBar * (float)Easing.Clamp01(amount);
        if (bar <= 0) return;
        using var paint = new SKPaint { Color = SKColors.Black };
        canvas.DrawRect(0, 0, Width, bar, paint);
        canvas.DrawRect(0, Height - bar, Width, bar, paint);
    }

    /// <summary>Film grain: the noise tile, laid over the whole picture at a different place each frame (the same place for the same frame).</summary>
    private void DrawGrain(SKCanvas canvas, int width, int height, long frame)
    {
        if (grainTile is null) return;
        // The grain follows the frame's number round a loop too, so a loop's last frame leads into its first.
        var hash = (ulong)frame * 0x9E3779B97F4A7C15UL;
        var (dx, dy) = ((float)(hash >> 40 & 0xFF), (float)(hash >> 24 & 0xFF));
        // Drawn into the background's picture (half the frame's size at 1080p): one grain is one of its
        // pixels, two of the video's, and it's scaled with the picture in a small preview.
        using var shader = SKShader.CreateImage(grainTile, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat, SKMatrix.CreateTranslation(dx, dy));
        using var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Overlay, Color = SKColors.White.WithAlpha(40) };
        canvas.DrawRect(0, 0, width, height, paint);
    }

    /// <summary>A burst of soft light: white in the middle, warm towards the edges, added to what's there.</summary>
    private void DrawFlash(SKCanvas canvas, double amount)
    {
        var a = Alpha(amount);
        using var shader = SKShader.CreateRadialGradient(new SKPoint(Width / 2f, Height / 2f), Width * 0.75f,
            [SKColors.White.WithAlpha(a), Lighter(accent).WithAlpha((byte)(a * 0.85))], [0, 1], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Screen };
        canvas.DrawRect(0, 0, Width, Height, paint);
    }

    // MARK: Kinetic words and light

    /// <summary>Draws a line's words or letters, each where <see cref="KineticText.State"/> puts it, cut from the sprite placed at <paramref name="place"/>.</summary>
    private void DrawPieces(SKCanvas canvas, Sprite sprite, TextMotion motion, SKRect place)
    {
        if (motion.Animator == TextAnimator.Reveal && !(motion.Enter >= 1 && motion.Exit <= 0))
        {
            DrawRevealed(canvas, sprite, motion, place);
            return;
        }
        var units = sprite.Units;
        if (units.Count == 0 || (motion.Enter >= 1 && motion.Exit <= 0))
        {
            // A whole line (one piece), or one at rest: drawn in one go.
            var state = units.Count == 0 ? KineticText.State(motion, 0, 1) : UnitState.Rest;
            DrawPiece(canvas, sprite, new SKRect(0, 0, place.Width, place.Height), place, state);
            return;
        }
        for (var i = 0; i < units.Count; i++)
        {
            var state = KineticText.State(motion, i, units.Count, units[i].FromCentre);
            if (state.Opacity <= 0.002) continue;
            var slice = units[i].Slice;
            DrawPiece(canvas, sprite, slice, new SKRect(place.Left + slice.Left, place.Top + slice.Top, place.Left + slice.Right, place.Top + slice.Bottom), state);
        }
    }

    private void DrawPiece(SKCanvas canvas, Sprite sprite, SKRect source, SKRect dest, UnitState state)
    {
        if (state.Opacity <= 0.002 || state.Reveal <= 0.002) return;
        var em = sprite.Size;
        if (state.Reveal < 1)
        {
            var shown = (float)state.Reveal;
            source = new SKRect(source.Left, source.Top, source.Left + source.Width * shown, source.Bottom);
            dest = new SKRect(dest.Left, dest.Top, dest.Left + dest.Width * shown, dest.Bottom);
        }
        var (cx, cy) = (dest.MidX + (float)(state.X * em), dest.MidY + (float)(state.Y * em));
        var (hw, hh) = (dest.Width / 2 * (float)state.Scale, dest.Height / 2 * (float)state.Scale);
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(state.Opacity)) };
        var sigma = (float)(state.Blur * em);
        using var blur = sigma > 0.4f ? SKImageFilter.CreateBlur(sigma, sigma) : null;
        paint.ImageFilter = blur;
        canvas.DrawImage(sprite.Image, source, new SKRect(cx - hw, cy - hh, cx + hw, cy + hh), Smooth, paint);
    }

    /// <summary>The title's glow: its blurred copy added on top, so the letters seem to give off light.</summary>
    private void DrawGlow(SKCanvas canvas, Sprite sprite, SKRect place, double amount)
    {
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(amount * 0.8)), BlendMode = SKBlendMode.Plus };
        canvas.DrawImage(sprite.Glow!, place, Smooth, paint);
    }

    /// <summary>
    /// A soft band of light crossing the title at <paramref name="at"/> (0 its left edge, 1 its
    /// right), slanted like light catching metal: it tints the letters (and only the letters) with
    /// the palette's highlight, haloes them a little, and leaves a glint as it reaches the end.
    /// </summary>
    private void DrawSweep(SKCanvas canvas, Sprite sprite, SKRect place, double at)
    {
        var x = place.Left + sprite.Pad + (float)at * sprite.Width;
        var band = Math.Max(sprite.Height * 0.55f, sprite.Size * 0.7f);
        var light = Lighter(accent);
        var slant = SKMatrix.CreateTranslation(-x, -place.MidY).PostConcat(SKMatrix.CreateSkew(-0.35f, 0)).PostConcat(SKMatrix.CreateTranslation(x, place.MidY));
        using var shader = SKShader.CreateLinearGradient(new SKPoint(x - band, 0), new SKPoint(x + band, 0),
            [light.WithAlpha(0), light.WithAlpha(235), SKColors.White, light.WithAlpha(235), light.WithAlpha(0)], [0, 0.35f, 0.5f, 0.65f, 1], SKShaderTileMode.Clamp, slant);
        canvas.SaveLayer(place, null);
        canvas.DrawImage(sprite.Bare ?? sprite.Image, place, Smooth);
        using (var tint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.SrcIn })
            canvas.DrawRect(place, tint);
        canvas.Restore();
        if (sprite.Glow is not null)
        {
            // The halo: the glow, only where the band is, added as light.
            using var add = new SKPaint { BlendMode = SKBlendMode.Plus };
            canvas.SaveLayer(place, add);
            canvas.DrawImage(sprite.Glow, place, Smooth);
            using (var mask = new SKPaint { Shader = shader, BlendMode = SKBlendMode.DstIn })
                canvas.DrawRect(place, mask);
            canvas.Restore();
        }
        // The glint: a little star where the light leaves the last letter.
        var shine = at < 0.75 || at > 1.3 ? 0 : at < 1 ? (at - 0.75) / 0.25 : 1 - (at - 1) / 0.3;
        if (shine > 0 && glint is not null)
        {
            var r = sprite.Size * 0.55f * (float)(0.6 + 0.4 * shine);
            var (gx, gy) = (place.Left + sprite.Pad + sprite.Width - sprite.Size * 0.08f, place.Top + sprite.Pad + sprite.CapHeight * 0.12f);
            using var paint = new SKPaint { Color = light.WithAlpha(Alpha(shine)), BlendMode = SKBlendMode.Plus };
            canvas.DrawImage(glint, new SKRect(gx - r, gy - r, gx + r, gy + r), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None), paint);
        }
    }

    // MARK: Shapes

    /// <summary>A colour plate behind a small line (Broadcast), wiping in from the left.</summary>
    private void DrawTag(SKCanvas canvas, Sprite sprite, float x, float y, double amount)
    {
        if (amount <= 0) return;
        var (padX, padY) = (sprite.Size * 0.45f, sprite.Size * 0.3f);
        var full = new SKRect(x - padX, y - padY, x + sprite.Width + padX, y + sprite.Height + padY);
        var wiped = new SKRect(full.Left, full.Top, full.Left + full.Width * (float)Easing.OutCubic(amount), full.Bottom);
        using var paint = new SKPaint { Color = Plate.WithAlpha(Alpha(0.92 * Math.Min(1, amount * 3))), IsAntialias = true };
        canvas.DrawRoundRect(new SKRoundRect(wiped, sprite.Size * 0.12f), paint);
    }

    /// <summary>Thin rules either side of the line above the title (Cinematic), drawing outward.</summary>
    private void DrawWings(SKCanvas canvas, float left, float right, float y, double amount)
    {
        if (amount <= 0) return;
        var (gap, length) = (0.03f * Height, 0.09f * Height * (float)Easing.OutCubic(amount));
        using var paint = new SKPaint { Color = accent.WithAlpha(Alpha(amount * 0.9)), IsAntialias = true };
        var t = 0.0016f * Height;
        canvas.DrawRect(new SKRect(left - gap - length, y - t, left - gap, y + t), paint);
        canvas.DrawRect(new SKRect(right + gap, y - t, right + gap + length, y + t), paint);
    }

    /// <summary>A thin frame drawing itself round the words (Minimal): two strokes from opposite corners that meet.</summary>
    private void DrawFrame(SKCanvas canvas, SKRect box, double amount)
    {
        using var path = new SKPath();
        path.AddRect(box);
        using var measure = new SKPathMeasure(path, false);
        var length = measure.Length;
        var drawn = length / 2 * (float)Easing.OutCubic(amount);
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(0.55 * amount)), IsAntialias = true, IsStroke = true, StrokeWidth = 0.0018f * Height };
        using var one = new SKPath();
        using var two = new SKPath();
        measure.GetSegment(0, drawn, one, true);
        measure.GetSegment(length / 2, length / 2 + drawn, two, true);
        canvas.DrawPath(one, paint);
        canvas.DrawPath(two, paint);
    }

    /// <summary>
    /// Vibrant's colour shapes: a big disc and a slanted bar in the palette's
    /// brightest colours, sweeping in from the edges with an overshoot and then floating gently
    /// (with the background's turn, so a loop stays seamless). They keep to the edges, away from
    /// the words; with a picture on the right they keep to the left and bottom.
    /// </summary>
    private void DrawBlobs(SKCanvas canvas, double amount, double phase, bool pictureRight)
    {
        if (amount <= 0) return;
        float w = Width, h = Height;
        var arrive = (float)Easing.BackOut(amount);
        var turn = 2 * Math.PI * phase;
        var (bob1, bob2) = ((float)Math.Sin(turn) * 0.012f * h, (float)Math.Cos(turn) * 0.015f * h);
        var (deep, middle, bright) = (Colour(1), Colour(2), Colour(3));
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.White.WithAlpha(Alpha(Math.Min(1, amount * 2) * 0.92)) };

        // The disc, top right (bottom left when a picture has the right).
        var disc = pictureRight ? new SKPoint(-0.02f * w, 1.02f * h) : new SKPoint(0.93f * w, 0.1f * h);
        var discFrom = pictureRight ? new SKPoint(-0.4f * w, 1.4f * h) : new SKPoint(1.4f * w, -0.4f * h);
        var centre = new SKPoint(discFrom.X + (disc.X - discFrom.X) * arrive, discFrom.Y + (disc.Y - discFrom.Y) * arrive + bob1);
        var radius = 0.36f * h;
        using (var shader = SKShader.CreateLinearGradient(new SKPoint(centre.X - radius, centre.Y - radius), new SKPoint(centre.X + radius, centre.Y + radius),
                   [middle, deep], SKShaderTileMode.Clamp))
        {
            paint.Shader = shader;
            canvas.DrawCircle(centre, radius, paint);
        }

        // The slanted bar along the bottom right (or top left).
        canvas.Save();
        var barAt = pictureRight ? new SKPoint(0.2f * w, -0.04f * h + bob2) : new SKPoint(0.84f * w, 0.95f * h + bob2);
        canvas.Translate(barAt.X + (pictureRight ? -1 : 1) * (1 - arrive) * 0.7f * w, barAt.Y);
        canvas.RotateDegrees(-14);
        var bar = new SKRect(-0.3f * w, -0.07f * h, 0.3f * w, 0.07f * h);
        using (var shader = SKShader.CreateLinearGradient(new SKPoint(bar.Left, 0), new SKPoint(bar.Right, 0), [bright, middle], SKShaderTileMode.Clamp))
        {
            paint.Shader = shader;
            canvas.DrawRoundRect(new SKRoundRect(bar, 0.07f * h), paint);
        }
        canvas.Restore();

    }

    // MARK: Chips and layouts

    private float ChipHeight => 0.25f * Height;

    private float ChipWidth(DateChip chip)
    {
        var big = SpriteFor(OpenerRole.Badge, chip.Big, Width);
        var labels = new[] { chip.Top, chip.Bottom }.Where(t => t.Length > 0).Select(t => SpriteFor(OpenerRole.BadgeLabel, t, Width).Width).DefaultIfEmpty(0).Max();
        return Math.Max(0.21f * Height, Math.Max(big.Width, labels) + 0.08f * Height);
    }

    /// <summary>The date chip: a rounded block in the plate colour with the weekday, the day and the month, popping in on a spring.</summary>
    private void DrawChip(SKCanvas canvas, DateChip chip, float x, float y, double amount)
    {
        if (amount <= 0) return;
        var (w, h) = (ChipWidth(chip), ChipHeight);
        var box = new SKRect(x, y, x + w, y + h);
        var pop = (float)Math.Max(0.01, Easing.Spring(amount, 0.5));
        canvas.Save();
        canvas.Translate(box.MidX, box.MidY);
        canvas.Scale(pop);
        canvas.Translate(-box.MidX, -box.MidY);
        var opacity = Math.Min(1, amount * 3);
        using (var shader = SKShader.CreateLinearGradient(new SKPoint(box.Left, box.Top), new SKPoint(box.Right, box.Bottom), [Lighter(Plate), Plate, Colour(1)], [0, 0.45f, 1], SKShaderTileMode.Clamp))
        using (var paint = new SKPaint { Shader = shader, IsAntialias = true, Color = SKColors.White.WithAlpha(Alpha(opacity)) })
            canvas.DrawRoundRect(new SKRoundRect(box, 0.024f * Height), paint);

        var parts = new List<Sprite>(3);
        if (chip.Top.Length > 0) parts.Add(SpriteFor(OpenerRole.BadgeLabel, chip.Top, w));
        parts.Add(SpriteFor(OpenerRole.Badge, chip.Big, w));
        if (chip.Bottom.Length > 0) parts.Add(SpriteFor(OpenerRole.BadgeLabel, chip.Bottom, w));
        var gap = 0.01f * Height;
        var stack = parts.Sum(p => p.Height) + gap * (parts.Count - 1);
        var at = box.MidY - stack / 2;
        using var words = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(opacity)) };
        foreach (var part in parts)
        {
            canvas.DrawImage(part.Image, new SKRect(box.MidX - part.Width / 2 - part.Pad, at - part.Pad, box.MidX + part.Width / 2 + part.Pad, at + part.Height + part.Pad), Smooth, words);
            at += part.Height + gap;
        }
        canvas.Restore();
    }

    /// <summary>
    /// A photo filling the right half edge to edge, sliding in a little and settling, with a
    /// colour stripe at its edge growing down from the top.
    /// </summary>
    private void DrawSplit(SKCanvas canvas, OpenerPictures.Picture picture, double opacity, double amount)
    {
        if (opacity <= 0) return;
        float w = Width, h = Height;
        var slide = (float)(1 - Easing.OutCubic(amount)) * 0.06f * w;
        // A little taller than the screen, so the camera's drift never shows background above or below the photo.
        var panel = new SKRect(0.52f * w + slide, -0.04f * h, w + 0.02f * w, 1.04f * h);
        canvas.Save();
        canvas.ClipRect(panel, antialias: true);
        var image = picture.Image;
        // A slow settle from a little large, as the camera does.
        var scale = Math.Max(panel.Width / image.Width, panel.Height / image.Height) * (float)(1 + 0.05 * (1 - Easing.OutCubic(amount)));
        var (pw, ph) = (image.Width * scale, image.Height * scale);
        using (var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(opacity)) })
            canvas.DrawImage(image, new SKRect(panel.MidX - pw / 2, panel.MidY - ph / 2, panel.MidX + pw / 2, panel.MidY + ph / 2), Smooth, paint);
        canvas.Restore();
        // A soft shadow on the photo's edge and the stripe over it.
        using (var shade = SKShader.CreateLinearGradient(new SKPoint(panel.Left, 0), new SKPoint(panel.Left + 0.06f * w, 0), [SKColors.Black.WithAlpha(Alpha(0.45 * opacity)), SKColors.Black.WithAlpha(0)], SKShaderTileMode.Clamp))
        using (var paint = new SKPaint { Shader = shade })
            canvas.DrawRect(new SKRect(panel.Left, panel.Top, panel.Left + 0.06f * w, panel.Bottom), paint);
        using var stripe = new SKPaint { Color = Plate.WithAlpha(Alpha(opacity)), IsAntialias = true };
        canvas.DrawRect(new SKRect(panel.Left - 0.009f * w, panel.Top, panel.Left, panel.Top + panel.Height * (float)Easing.OutCubic(amount)), stripe);
    }

    /// <summary>The giving card's picture (a QR code, a logo): on a white tile on the right, never cropped, so a phone can read a code from the back of the hall.</summary>
    private void DrawGiving(SKCanvas canvas, OpenerPictures.Picture picture, double opacity, double amount)
    {
        if (opacity <= 0) return;
        float w = Width, h = Height;
        var side = 0.5f * h;
        var lift = (float)(1 - Easing.Spring(amount, 0.7)) * 0.05f * h;
        var tile = new SKRect(0.88f * w - side, (h - side) / 2 + lift, 0.88f * w, (h + side) / 2 + lift);
        using (var blur = SKImageFilter.CreateBlur(0.02f * h, 0.02f * h))
        using (var shadow = new SKPaint { Color = SKColors.Black.WithAlpha(Alpha(0.45 * opacity)), ImageFilter = blur })
            canvas.DrawRoundRect(new SKRoundRect(new SKRect(tile.Left, tile.Top + 0.012f * h, tile.Right, tile.Bottom + 0.012f * h), 0.03f * h), shadow);
        using (var white = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(opacity)), IsAntialias = true })
            canvas.DrawRoundRect(new SKRoundRect(tile, 0.03f * h), white);
        var inner = new SKRect(tile.Left + 0.04f * h, tile.Top + 0.04f * h, tile.Right - 0.04f * h, tile.Bottom - 0.04f * h);
        var image = picture.Image;
        var scale = Math.Min(inner.Width / image.Width, inner.Height / image.Height);
        var (pw, ph) = (image.Width * scale, image.Height * scale);
        // Nearest-neighbour for a small picture blown up (a QR code stays crisp); smooth for a big one.
        var sampling = scale > 2 ? new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None) : new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(opacity)) };
        canvas.DrawImage(image, new SKRect(inner.MidX - pw / 2, inner.MidY - ph / 2, inner.MidX + pw / 2, inner.MidY + ph / 2), sampling, paint);
    }
}
