using System.Runtime.InteropServices;
using MxU.Slides.Core.Motion;
using MxU.Slides.Core.MotionTemplates;
using MxU.Slides.Core.Openers;
using MxU.Slides.MotionTemplates.Lottie;
using SkiaSharp;

namespace MxU.Slides.MotionTemplates.Openers;

/// <summary>
/// Draws the frames of an opener (Phase 13). <see cref="OpenerPlan"/> says what is on screen at a
/// moment (an <see cref="OpenerFrame"/>: a description, no pixels); this turns one into a picture:
/// <list type="number">
/// <item><b>The motion background</b>, by Phase 6's <see cref="MotionRenderer"/>. For a full-size
/// video it's drawn at half size and enlarged: the backgrounds are soft by design, so nothing is
/// lost, and it's a quarter of the work (which matters for a ten-minute countdown).</item>
/// <item><b>A montage's pictures and clips</b>, each filling the screen with its slow move. One
/// whose shape doesn't fit (a portrait photo) is shown whole over a blurred copy of itself.</item>
/// <item><b>The words</b>, in the look's fonts, with a soft shadow so they read over anything.
/// Each line is drawn once into a small picture of its own (a "sprite") and then just placed,
/// faded, moved and scaled frame by frame, which is far cheaper than drawing text and its
/// blurred shadow thirty times a second.</item>
/// <item><b>Black</b> on top, for the fades at each end.</item>
/// </list>
/// The drawing is Skia's (the library that draws the motion templates, already in this project).
/// The same class draws the window's small live preview and the final video, so what you see is
/// what you get. Use from one thread.
/// <para>
/// Phase 19 adds the production in <c>OpenerRenderer.Motion.cs</c>: a camera that moves the
/// background, pictures and words by different amounts; particles; words and letters that move
/// one by one (cut from the line's sprite, so it's still drawn once); a light sweep, glint and
/// glow; colour shapes, date chips and split layouts; cinema bars, film grain and a flash.
/// </para>
/// </summary>
public sealed partial class OpenerRenderer : IDisposable
{
    private const int KeptSprites = 96;
    private const int Bands = 12;

    private readonly OpenerPlan plan;
    private readonly OpenerLook look;
    private readonly ILottieFonts? fonts;
    private readonly OpenerPictures pictures;
    private readonly bool ownsPictures;
    private readonly RenderCrew crew;
    private readonly MotionRenderer background;
    private readonly byte[] backgroundPixels;
    private GCHandle backgroundPin;
    private readonly SKBitmap backgroundBitmap;
    private readonly SKTypeface titleFace;
    private readonly SKTypeface textFace;
    private readonly SKColor accent;
    private readonly Dictionary<string, (Sprite Sprite, long Used)> sprites = [];
    private readonly SKBitmap clipBitmap = new();
    private long uses;

    /// <param name="pictures">A picture store to share (the preview keeps one across changes to the words); null to have its own.</param>
    public OpenerRenderer(OpenerPlan plan, int width, int height, RenderCrew crew, ILottieFonts? fonts = null, OpenerPictures? pictures = null)
    {
        this.plan = plan;
        look = plan.Look;
        this.fonts = fonts;
        this.crew = crew;
        Width = Math.Max(2, width & ~1);
        Height = Math.Max(2, height & ~1);
        this.pictures = pictures ?? new OpenerPictures(Width, Height);
        ownsPictures = pictures is null;

        // Half size for a big picture (see the class summary); a small preview is drawn as it is.
        var divide = Height >= 720 ? 2 : 1;
        background = new MotionRenderer(plan.Background, Width / divide, Height / divide, crew);
        backgroundPixels = new byte[background.FrameBytes(MotionPixelFormat.Bgra32)];
        backgroundPin = GCHandle.Alloc(backgroundPixels, GCHandleType.Pinned);
        backgroundBitmap = new SKBitmap();
        backgroundBitmap.InstallPixels(new SKImageInfo(background.Width, background.Height, SKColorType.Bgra8888, SKAlphaType.Opaque),
            backgroundPin.AddrOfPinnedObject(), background.Width * 4);

        titleFace = Face(look.TitleFont);
        textFace = Face(look.TextFont);
        // The palette's highlight (its last colour) is the accent: it always goes with the background.
        accent = SKColor.TryParse(plan.Background.Colors[^1], out var highlight) ? highlight : SKColors.White;
        style = look.Style;
        colours = [.. plan.Background.Colors.Select(c => SKColor.TryParse(c, out var colour) ? colour : SKColors.White)];
        MakeLightPictures();
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Draws frame <paramref name="index"/> of the video into <paramref name="target"/> (which must be this renderer's size).</summary>
    public void Render(long index, LottieFrame target) => Render(plan.Frame(index), index, target);

    /// <summary>
    /// Draws <paramref name="frame"/> into <paramref name="target"/>. <paramref name="grain"/> picks the
    /// background's film grain (the frame's number, so a loop's grain repeats with it).
    /// </summary>
    public void Render(OpenerFrame frame, long grain, LottieFrame target)
    {
        if (target.Width != Width || target.Height != Height) throw new ArgumentException("The picture isn't this renderer's size", nameof(target));
        var canvas = target.Canvas;
        canvas.ResetMatrix();
        WordsAt = SKRect.Empty;
        if (frame.Black >= 1)
        {
            canvas.Clear(SKColors.Black);
            return;
        }
        var camera = frame.Camera ?? OpenerCamera.Still;
        if (frame.ShowBackground)
        {
            background.Render(frame.BackgroundPhase, ((grain % plan.FrameCount) + plan.FrameCount) % plan.FrameCount, MotionPixelFormat.Bgra32, backgroundPixels);
            // The particles go into the background's own (half-size) picture: they're soft, so
            // nothing is lost, and it's a quarter of the work of drawing them over the full frame.
            // The film grain too: it's in the picture behind the words, at a quarter of the cost of
            // laying it over the whole frame (Phase 19's speed review), and it shrinks with the preview.
            var loopFrame = ((grain % plan.FrameCount) + plan.FrameCount) % plan.FrameCount;
            if (frame.Particles is { Count: > 0 } || style.Grain)
            {
                using var onBackground = new SKCanvas(backgroundBitmap);
                if (style.Grain) DrawGrain(onBackground, background.Width, background.Height, loopFrame);
                onBackground.Scale(background.Width / (float)Width);
                if (frame.Particles is { Count: > 0 } particles) DrawParticles(onBackground, particles);
                onBackground.Flush();
            }
            backgroundBitmap.NotifyPixelsChanged();
            using var image = SKImage.FromBitmap(backgroundBitmap);
            var view = camera.Layer(OpenerCamera.BackgroundDepth);
            if (background.Width == Width && view.IsStill && style.Drift <= 0) canvas.DrawImage(image, 0, 0);
            else
            {
                // A drifting camera needs a little picture beyond each edge, so the background is drawn a touch bigger.
                var room = 1 + 5 * style.Drift;
                var dest = Centred(Width * view.Zoom * room, Height * view.Zoom * room, view.X * Height, view.Y * Height);
                Banded(target, part => part.DrawImage(image, dest, new SKSamplingOptions(SKCubicResampler.Mitchell)));
            }
        }
        else
        {
            canvas.Clear(SKColors.Black);
        }

        var shotView = camera.Layer(OpenerCamera.PictureDepth);
        foreach (var shot in frame.Shots) DrawShot(target, shot, shotView);
        pictures.KeepOnlyClips(frame.Shots.Select(s => s.Path));
        if (frame.Scrim > 0)
        {
            using var scrim = new SKPaint { Color = SKColors.Black.WithAlpha(Alpha(frame.Scrim)) };
            canvas.DrawRect(0, 0, Width, Height, scrim);
        }

        // Phase 25: the look's set piece. Its backdrop is behind the words, at the pictures' depth.
        stage = frame.Stage;
        into = target;
        if (stage is not null) DrawBackdrop(target, canvas, stage, camera);

        var words = camera.Layer(OpenerCamera.WordsDepth);
        foreach (var card in frame.Cards)
        {
            canvas.Save();
            Apply(canvas, words);
            DrawCard(canvas, card, frame.BackgroundPhase);
            canvas.Restore();
        }
        if (stage is not null) DrawOverlay(target, stage);

        if (frame.Letterbox > 0) DrawLetterbox(canvas, frame.Letterbox);

        if (frame.Black > 0)
        {
            using var black = new SKPaint { Color = SKColors.Black.WithAlpha(Alpha(frame.Black)) };
            canvas.DrawRect(0, 0, Width, Height, black);
        }
        if (frame.Flash > 0) DrawFlash(canvas, frame.Flash);
        canvas.Flush();
    }

    // MARK: A montage's pictures

    private static readonly SKSamplingOptions Smooth = new(SKFilterMode.Linear, SKMipmapMode.None);

    private void DrawShot(LottieFrame target, OpenerShot shot, OpenerCamera view)
    {
        if (shot.Opacity <= 0) return;
        if (OpenerPictures.IsVideo(shot.Path))
        {
            if (pictures.ClipFrame(shot.Path, shot.ClipSeconds, out var w, out var h) is not { } pixels) return;
            var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                clipBitmap.InstallPixels(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque), handle.AddrOfPinnedObject(), w * 4);
                using var frame = SKImage.FromBitmap(clipBitmap);
                Banded(target, part => Viewed(part, view, () => Fill(part, frame, null, shot)));
            }
            finally
            {
                handle.Free();
            }
            return;
        }
        if (pictures.Get(shot.Path) is { } picture) Banded(target, part => Viewed(part, view, () => Fill(part, picture.Image, picture.Blurred, shot)));
    }

    /// <summary>
    /// Runs <paramref name="draw"/> over the whole picture, shared out among the crew's threads.
    /// Scaling a full-screen picture smoothly is the slow part of a frame on one thread, so a big
    /// picture is cut into bands and each thread draws one: each band is a canvas of its own over
    /// the same pixels (as the motion templates draw theirs), shifted so <paramref name="draw"/>
    /// can draw as if on the whole picture. A small preview isn't worth the handing out.
    /// </summary>
    private void Banded(LottieFrame target, Action<SKCanvas> draw)
    {
        if (Height < 720)
        {
            draw(target.Canvas);
            return;
        }
        target.Canvas.Flush();
        var rows = (Height + Bands - 1) / Bands;
        crew.For(Bands, (band, _) =>
        {
            var top = band * rows;
            var height = Math.Min(rows, Height - top);
            if (height <= 0) return;
            var part = target.Band(top, height);
            part.Save();
            part.Translate(0, -top);
            draw(part);
            part.Restore();
            part.Flush();
        });
    }

    /// <summary>
    /// Fills the screen with a picture. When its shape is close to the screen's it's cropped to
    /// fit ("cover"); when that would cut away more than a third of it (a portrait photo), it's
    /// shown whole over <paramref name="blurred"/>, a blurred copy that fills the screen instead
    /// of black bars.
    /// </summary>
    private void Fill(SKCanvas canvas, SKImage image, SKImage? blurred, OpenerShot shot)
    {
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(shot.Opacity)) };
        var cover = Math.Max((double)Width / image.Width, (double)Height / image.Height);
        var contain = Math.Min((double)Width / image.Width, (double)Height / image.Height);
        var whole = contain / cover < 0.67;
        if (whole)
        {
            using var behind = new SKPaint { Color = SKColors.Black.WithAlpha(paint.Color.Alpha) };
            canvas.DrawRect(0, 0, Width, Height, behind);
            if (blurred is not null)
            {
                var spread = Math.Max((double)Width / blurred.Width, (double)Height / blurred.Height) * 1.05;
                // Dimmed, so the picture itself stands out from its own backdrop.
                using var dim = new SKPaint { Color = SKColors.White.WithAlpha(paint.Color.Alpha), ColorFilter = SKColorFilter.CreateBlendMode(new SKColor(140, 140, 140), SKBlendMode.Modulate) };
                canvas.DrawImage(blurred, Centred(blurred.Width * spread, blurred.Height * spread, 0, 0), new SKSamplingOptions(SKCubicResampler.Mitchell), dim);
            }
        }
        var scale = (whole ? contain : cover) * shot.Zoom;
        var (w, h) = (image.Width * scale, image.Height * scale);
        // The pan moves the view within the room the zoom leaves spare (none, for a picture shown whole).
        var panX = whole ? 0 : shot.PanX * Math.Max(0, w - Width) / 2;
        var panY = whole ? 0 : shot.PanY * Math.Max(0, h - Height) / 2;
        canvas.DrawImage(image, Centred(w, h, -panX, -panY), Smooth, paint);
    }

    private SKRect Centred(double w, double h, double dx, double dy)
    {
        var left = (float)((Width - w) / 2 + dx);
        var top = (float)((Height - h) / 2 + dy);
        return new SKRect(left, top, (float)(left + w), (float)(top + h));
    }

    // MARK: Words

    /// <summary>
    /// A line of words drawn once, shadow and all, to be placed many times. <see cref="Pad"/> is
    /// the room left round it for the shadow. Phase 19 keeps, beside it: <see cref="Units"/>, where
    /// each word or letter sits in the picture (so each can be cut out and moved on its own);
    /// <see cref="Size"/>, the letter size (a piece's motion is in ems of it); and for a title,
    /// <see cref="Bare"/> (the words without their shadow, for the light sweep) and
    /// <see cref="Glow"/> (the words blurred, for the bloom).
    /// </summary>
    private sealed record Sprite(SKImage Image, float Width, float Height, float Pad) : IDisposable
    {
        public IReadOnlyList<Unit> Units { get; init; } = [];

        public float Size { get; init; }

        public float CapHeight { get; init; }

        public SKImage? Bare { get; init; }

        public SKImage? Glow { get; init; }

        /// <summary>Phase 25: the letters' outlines, one stroke at a time (traced titles and constellations).</summary>
        public TracedOutline? Outline { get; init; }

        public void Dispose()
        {
            Image.Dispose();
            Bare?.Dispose();
            Glow?.Dispose();
            Outline?.Dispose();
        }
    }

    /// <summary>One word or letter of a sprite: the part of its picture it fills (pieces tile the whole picture), and how far its middle is from its line's, in ems.</summary>
    private readonly record struct Unit(SKRect Slice, float FromCentre);

    private void DrawCard(SKCanvas canvas, OpenerCard card, double phase)
    {
        float h = Height, w = Width;
        var margin = 0.08f * w;
        var picture = card.Picture is not null ? pictures.Get(card.Picture) : null;
        // A split wants a photo; a logo or other see-through picture keeps its panel (Phase 13's way).
        var layout = card.Layout switch
        {
            OpenerLayout.Split when picture is { HasAlpha: false } => OpenerLayout.Split,
            OpenerLayout.Giving when picture is not null => OpenerLayout.Giving,
            _ => OpenerLayout.Stack,
        };
        var besidePicture = layout == OpenerLayout.Stack && card is { PictureBeside: true } ? picture : null;
        var abovePicture = layout == OpenerLayout.Stack && card is { Picture: not null, PictureBeside: false } ? picture : null;
        if (style.Shape == AccentShape.Blobs) DrawBlobs(canvas, card.Accent, phase, layout != OpenerLayout.Stack || besidePicture is not null);
        var plain = layout == OpenerLayout.Stack && besidePicture is null && card.Chip is null;
        // Phase 25: the kinetic stack sets its own words, as one justified block.
        if (style.Scene == TitleScene.Stack && plain && abovePicture is null && card.Lines.Count > 0)
        {
            DrawStack(canvas, card, phase);
            return;
        }

        // The words' column: the whole width, or the left half when a picture has the right.
        var column = layout switch
        {
            OpenerLayout.Split => new SKRect(margin * 0.8f, 0, 0.5f * w - 0.03f * w, h),
            OpenerLayout.Giving => new SKRect(margin, 0, 0.56f * w, h),
            // Phase 25: the editorial page leaves the left third to its huge initial.
            _ when style.Scene == TitleScene.Editorial && plain => new SKRect(0.385f * w, 0, w - margin, h),
            _ => besidePicture is null ? new SKRect(margin, 0, w - margin, h) : new SKRect(margin, 0, 0.5f * w, h),
        };
        var bar = look.Left ? 0.034f * h : 0;
        var wrapWidth = column.Width - bar;

        // Lay the blocks out top to bottom, then centre the stack.
        var blocks = new List<(Sprite? Sprite, OpenerLine? Line, float Height, float GapAfter, bool Rule)>();
        if (card.Chip is not null) blocks.Add((null, null, ChipHeight, 0.05f * h, false));
        if (abovePicture is not null) blocks.Add((null, null, 0.26f * h, 0.045f * h, false));
        for (var i = 0; i < card.Lines.Count; i++)
        {
            var line = card.Lines[i];
            var sprite = SpriteFor(line.Role, line.Text, wrapWidth);
            var next = i + 1 < card.Lines.Count ? card.Lines[i + 1].Role : (OpenerRole?)null;
            var gap = next is null ? 0 : (line.Role, next) switch
            {
                (OpenerRole.Kicker, _) => 0.034f * h,
                (OpenerRole.Digits, _) => 0.045f * h,
                (OpenerRole.Title or OpenerRole.Hero, OpenerRole.Body) => 0.05f * h,
                _ => 0.034f * h,
            };
            var rule = look.Rule && IsTitle(line.Role) && next is not null;
            blocks.Add((sprite, line, sprite.Height, rule ? gap * 2f : gap, rule));
        }
        var total = blocks.Sum(b => b.Height + b.GapAfter);
        var y = (h - total) / 2;
        var top = y;

        // A tall card (long words, a chip, a picture) is shrunk to fit inside the title-safe area, or
        // between the cinema bars when the look has them, with room for the camera's push.
        var edge = style.Letterbox ? LetterboxBar + 0.03f * h : 0.06f * h;
        var room = (h - 2 * edge) / 1.1f;
        var fit = total > room ? room / total : 1f;
        canvas.Save();
        if (fit < 1) canvas.Scale(fit, fit, look.Left || layout != OpenerLayout.Stack ? column.Left : column.MidX, h / 2);
        var firstKicker = true;
        var left = float.MaxValue;
        var right = float.MinValue;

        // Phase 25: where everything will be, so the set piece can be drawn round it before the words.
        var scene = stage is not null && style.Scene != TitleScene.None ? Lay(blocks.Select(b => (b.Sprite, b.Line, b.Height, b.GapAfter)).ToList(), column, bar, y, card) : null;
        if (scene is not null) DrawBehind(canvas, card, scene);

        foreach (var (sprite, line, blockHeight, gapAfter, rule) in blocks)
        {
            if (sprite is null || line is null)
            {
                if (card.Chip is { } chip && blockHeight == ChipHeight && y == top)
                    DrawChip(canvas, chip, look.Left || layout != OpenerLayout.Stack ? column.Left + bar : column.MidX - ChipWidth(chip) / 2, y, card.Accent);
                else
                    DrawContained(canvas, abovePicture!, new SKRect(column.MidX - 0.3f * w, y, column.MidX + 0.3f * w, y + blockHeight), card.PictureOpacity);
            }
            else
            {
                var x = look.Left ? column.Left + bar : column.MidX - sprite.Width / 2;
                left = Math.Min(left, x);
                right = Math.Max(right, x + sprite.Width);
                if (style.Shape == AccentShape.Block && line.Role is OpenerRole.Subtitle or OpenerRole.Kicker)
                    DrawTag(canvas, sprite, x, y, card.Accent * Math.Min(1, line.Opacity * 1.5));
                if (style.Shape == AccentShape.Wings && line.Role == OpenerRole.Kicker && firstKicker)
                    DrawWings(canvas, x, x + sprite.Width, y + blockHeight / 2, card.Accent * line.Opacity);
                if (line.Role == OpenerRole.Kicker) firstKicker = false;
                if (line.Opacity > 0 || line.Motion is not null) DrawLine(canvas, sprite, line, x, y, blockHeight, card);
            }
            if (rule && card.Accent > 0 && style.Scene != TitleScene.Ink)
            {
                // A short thin rule under the title, drawing outward from its middle.
                var half = 0.05f * h * (float)card.Accent;
                var ruleY = y + blockHeight + gapAfter / 2;
                var mid = look.Left ? column.Left + bar + 0.05f * h : column.MidX;
                using var paint = new SKPaint { Color = accent.WithAlpha(Alpha(card.Accent)), IsAntialias = true };
                canvas.DrawRect(new SKRect(mid - half, ruleY - 0.002f * h, mid + half, ruleY + 0.002f * h), paint);
            }
            y += blockHeight + gapAfter;
        }

        if (left <= right) NoteWords(canvas, new SKRect(left, top, right, top + total));

        if (look.Left && card.Accent > 0 && total > 0)
        {
            // The accent bar beside the words, growing downward.
            using var paint = new SKPaint { Color = accent.WithAlpha(Alpha(card.Accent)), IsAntialias = true };
            var inset = 0.012f * h;
            canvas.DrawRect(new SKRect(column.Left, top + inset, column.Left + 0.009f * h, top + inset + (total - 2 * inset) * (float)card.Accent), paint);
        }
        if (style.Shape == AccentShape.Frame && card.Accent > 0 && right > left)
            DrawFrame(canvas, new SKRect(Math.Min(left, column.MidX - 0.2f * w) - 0.05f * h, top - 0.06f * h, Math.Max(right, column.MidX + 0.2f * w) + 0.05f * h, top + total + 0.06f * h), card.Accent);
        if (scene is not null) DrawFront(canvas, card, scene);

        canvas.Restore();

        if (layout == OpenerLayout.Split && picture is not null) DrawSplit(canvas, picture, card.PictureOpacity, card.Accent);
        else if (layout == OpenerLayout.Giving && picture is not null) DrawGiving(canvas, picture, card.PictureOpacity, card.Accent);
        else if (besidePicture is not null && card.PictureOpacity > 0)
        {
            var panel = new SKRect(0.56f * w, 0.17f * h, w - margin, 0.83f * h);
            if (besidePicture.HasAlpha)
            {
                DrawContained(canvas, besidePicture, panel, card.PictureOpacity);
            }
            else
            {
                // A photo: cropped to fill a panel with rounded corners.
                canvas.Save();
                canvas.ClipRoundRect(new SKRoundRect(panel, 0.022f * h), antialias: true);
                var image = besidePicture.Image;
                var scale = Math.Max(panel.Width / image.Width, panel.Height / image.Height);
                var (pw, ph) = (image.Width * scale, image.Height * scale);
                using var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(card.PictureOpacity)) };
                canvas.DrawImage(image, new SKRect(panel.MidX - pw / 2, panel.MidY - ph / 2, panel.MidX + pw / 2, panel.MidY + ph / 2), Smooth, paint);
                canvas.Restore();
            }
        }
    }

    /// <summary>
    /// One line of words where its block puts it: as one piece in Phase 13's way (faded, risen,
    /// slid, scaled), or, when the look moves it piece by piece, each word or letter cut from the
    /// sprite and moved on its own. Then the title's glow and light sweep.
    /// </summary>
    private void DrawLine(SKCanvas canvas, Sprite sprite, OpenerLine line, float x, float y, float blockHeight, OpenerCard card)
    {
        float h = Height;
        var (sw, sh) = (sprite.Width + 2 * sprite.Pad, sprite.Height + 2 * sprite.Pad);
        if (line.Motion is not { } motion)
        {
            var centre = new SKPoint(x + sprite.Width / 2 + (float)(line.Slide * h), y + blockHeight / 2 + (float)(line.Rise * h));
            var (scaledW, scaledH) = (sw * (float)line.Scale, sh * (float)line.Scale);
            using var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(line.Opacity)) };
            canvas.DrawImage(sprite.Image, new SKRect(centre.X - scaledW / 2, centre.Y - scaledH / 2, centre.X + scaledW / 2, centre.Y + scaledH / 2), Smooth, paint);
            return;
        }
        // The sprite's picture is a whole number of pixels: placed at exactly its own size, its pieces fall where they were cut.
        (sw, sh) = (sprite.Image.Width, sprite.Image.Height);
        var place = new SKRect(x - sprite.Pad, y + blockHeight / 2 - (sprite.Height + 2 * sprite.Pad) / 2, x - sprite.Pad + sw, y + blockHeight / 2 - (sprite.Height + 2 * sprite.Pad) / 2 + sh);
        if (motion.Animator == TextAnimator.Trace) DrawTraced(canvas, sprite, motion, place);
        else DrawPieces(canvas, sprite, motion, place);
        var restful = motion.Enter >= 1 && motion.Exit <= 0;
        if (IsTitle(line.Role) && sprite.Glow is not null && card.Glow > 0) DrawGlow(canvas, sprite, place, card.Glow * line.Opacity);
        if (IsTitle(line.Role) && restful && card.Sweep is > -0.3 and < 1.3) DrawSweep(canvas, sprite, place, card.Sweep);
    }

    /// <summary>A picture shown whole inside <paramref name="box"/> (a logo is never cropped).</summary>
    private static void DrawContained(SKCanvas canvas, OpenerPictures.Picture picture, SKRect box, double opacity)
    {
        if (opacity <= 0) return;
        var image = picture.Image;
        var scale = Math.Min(box.Width / image.Width, box.Height / image.Height);
        var (w, h) = (image.Width * scale, image.Height * scale);
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(opacity)) };
        canvas.DrawImage(image, new SKRect(box.MidX - w / 2, box.MidY - h / 2, box.MidX + w / 2, box.MidY + h / 2), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
    }

    /// <summary>The font, size, colour and spacing a role gets in this look. Sizes are fractions of the picture's height.</summary>
    private (SKTypeface Face, float Size, SKColor Colour, float Tracking, bool Caps, float Leading) StyleOf(OpenerRole role)
    {
        float h = Height;
        var soft = style.Ink == TitleInk.Deep ? DeepInk.WithAlpha(230) : SKColors.White.WithAlpha(225);
        var ink = style.Ink == TitleInk.Deep ? DeepInk : SKColors.White;
        var kicker = style.Ink == TitleInk.Deep ? Plate : accent;
        return role switch
        {
            OpenerRole.Title => (titleFace, (float)look.TitleSize * h, ink, (float)look.TitleTracking, look.Caps, look.Caps ? 1.08f : 1.16f),
            OpenerRole.Hero => (titleFace, (float)Math.Min(0.2, look.TitleSize * 1.5) * h, ink, (float)look.TitleTracking, look.Caps, look.Caps ? 1.04f : 1.1f),
            OpenerRole.Kicker => (textFace, 0.034f * h, kicker, 0.22f, true, 1.3f),
            OpenerRole.Subtitle => (textFace, 0.044f * h, soft, look.Id == "minimal" ? 0.08f : 0.005f, false, 1.3f),
            OpenerRole.Body => (textFace, 0.042f * h, soft, 0.005f, false, 1.42f),
            OpenerRole.Badge => (titleFace, 0.095f * h, SKColors.White, 0, false, 1f),
            // The weekday and month make sense of the number: big and heavy enough to read from the back of the hall.
            OpenerRole.BadgeLabel => (titleFace, 0.045f * h, SKColors.White, 0.08f, true, 1f),
            // The clock, in the title's font. Bebas Neue is narrow, so it can stand taller.
            _ => (titleFace, (look.Id == "bold" ? 0.40f : 0.27f) * h, SKColors.White, 0, false, 1f),
        };
    }

    /// <param name="size">Phase 25: a letter size of its own (the kinetic stack sizes each row to the block's width); null for the role's.</param>
    /// <param name="font">Phase 25: a font of its own (the stack's rows each have a different weight); null for the role's.</param>
    private Sprite SpriteFor(OpenerRole role, string text, float wrapWidth, float? size = null, OpenerFont? font = null)
    {
        var key = $"{(int)role}|{wrapWidth:0}|{size:0.0}|{font?.PostScriptName}|{text}";
        if (sprites.TryGetValue(key, out var held))
        {
            sprites[key] = (held.Sprite, ++uses);
            return held.Sprite;
        }
        if (sprites.Count >= KeptSprites)
        {
            // The clock makes a new sprite every second; let the ones longest unused go.
            foreach (var old in sprites.OrderBy(s => s.Value.Used).Take(KeptSprites / 4).ToList())
            {
                old.Value.Sprite.Dispose();
                sprites.Remove(old.Key);
            }
        }
        var sprite = MakeSprite(role, text, wrapWidth, size, font);
        sprites[key] = (sprite, ++uses);
        return sprite;
    }

    /// <summary><paramref name="face"/>, or when it lacks a letter of <paramref name="text"/>, a face that has them all (see <see cref="MakeSprite"/>).</summary>
    private SKTypeface Covering(SKTypeface face, OpenerFont wanted, string text, float size)
    {
        using var probe = new SKFont(face, size);
        if (probe.ContainsGlyphs(text.Replace("\n", "").Replace("\r", ""))) return face;
        var missing = text.EnumerateRunes().FirstOrDefault(r => !System.Text.Rune.IsControl(r) && !System.Text.Rune.IsWhiteSpace(r) && !probe.ContainsGlyph(r.Value));
        return Stand_in(wanted, text) ?? SKFontManager.Default.MatchCharacter(missing.Value) ?? face;
    }

    /// <summary>The face a line in <paramref name="role"/> saying <paramref name="text"/> is drawn in (for the tests: Yoruba must never lose a letter).</summary>
    internal SKTypeface FaceFor(OpenerRole role, string text)
    {
        var (face, size, _, _, caps, _) = StyleOf(role);
        var wanted = IsTitle(role) || role is OpenerRole.Digits or OpenerRole.Badge or OpenerRole.BadgeLabel ? look.TitleFont : look.TextFont;
        if (caps) text = text.ToUpperInvariant();
        return Covering(face, wanted, text.Normalize(System.Text.NormalizationForm.FormC), size);
    }

    private Sprite MakeSprite(OpenerRole role, string text, float wrapWidth, float? sizeOverride = null, OpenerFont? fontOverride = null)
    {
        var (face, size, colour, tracking, caps, leading) = StyleOf(role);
        var wanted = fontOverride ?? (IsTitle(role) || role is OpenerRole.Digits or OpenerRole.Badge or OpenerRole.BadgeLabel ? look.TitleFont : look.TextFont);
        if (fontOverride is not null) face = Faced(fontOverride);
        if (sizeOverride is { } own) size = own;
        if (caps) text = text.ToUpperInvariant();
        // Composed where Unicode can ("ẹ" one character, not e and a dot), so fewer accents stand alone.
        text = text.Normalize(System.Text.NormalizationForm.FormC);
        // A character the look's font hasn't got: Yoruba's ẹ ọ ṣ in DM Serif Display or Poppins, say
        // (Phase 25: a font of the same kind that has them, so a Yoruba title still looks designed), or
        // another alphabet or an emoji (a Windows font that has it). The whole line changes, never one letter.
        face = Covering(face, wanted, text, size);

        // A title too long for three lines is set smaller, rather than running off the screen.
        var maxLines = role switch { OpenerRole.Title => 3, OpenerRole.Hero => 2, OpenerRole.Body => 7, OpenerRole.Digits or OpenerRole.Badge or OpenerRole.BadgeLabel => 1, _ => 2 };
        SKFont font;
        List<(string Text, float Width)> lines;
        var shrink = 1f;
        while (true)
        {
            font = new SKFont(face, size * shrink) { Subpixel = true, Edging = SKFontEdging.Antialias, Hinting = SKFontHinting.None };
            lines = role == OpenerRole.Digits ? [(text, DigitsWidth(font, text))] : Wrap(font, text, wrapWidth, tracking);
            if ((lines.Count <= maxLines && lines.All(l => l.Width <= wrapWidth + 1)) || shrink < 0.45f) break;
            font.Dispose();
            shrink *= 0.88f;
        }

        using (font)
        {
            var lineHeight = font.Size * leading;
            var metrics = font.Metrics;
            var width = Math.Max(1, lines.Max(l => l.Width));
            // The block's height is from the top of the capitals of the first line to the baseline of the
            // last (plus a little for descenders), so lines of different sizes stack by what the eye sees.
            // Measured from a real letter, not read from the font's own table, which some fonts leave empty or wrong.
            font.MeasureText(role == OpenerRole.Digits ? "0" : "H", out var capital);
            var capHeight = capital.Height > 0 ? -capital.Top : -metrics.Ascent * 0.72f;
            var height = capHeight + lineHeight * (lines.Count - 1) + (role is OpenerRole.Digits or OpenerRole.Badge or OpenerRole.BadgeLabel ? 0 : metrics.Descent * 0.5f);
            var blur = 0.011f * Height;
            var pad = (float)Math.Ceiling(blur * 3 + 0.02f * Height);
            // Phase 25: dark words on light paper cast only a faint shadow; gold foil is a gradient, light at the top of the letters.
            var deep = style.Ink == TitleInk.Deep;
            var gold = style.Ink == TitleInk.Gold && (IsTitle(role) || role == OpenerRole.Digits);
            using var foil = gold ? Foil(pad, font.Size * leading, font.Size) : null;
            using var paint = new SKPaint
            {
                Color = colour, IsAntialias = true, Shader = foil,
                ImageFilter = SKImageFilter.CreateDropShadow(0, 0.004f * Height, blur, blur, SKColors.Black.WithAlpha((byte)(deep ? 40 : 150))),
            };
            var info = new SKImageInfo((int)Math.Ceiling(width + 2 * pad), (int)Math.Ceiling(height + 2 * pad), SKColorType.Bgra8888, SKAlphaType.Premul);
            var baselines = new float[lines.Count];
            var starts = new float[lines.Count];
            for (var i = 0; i < lines.Count; i++)
            {
                starts[i] = pad + (look.Left ? 0 : (width - lines[i].Width) / 2);
                baselines[i] = pad + capHeight + lineHeight * i;
            }
            SKImage Draw(SKPaint with)
            {
                using var surface = SKSurface.Create(info) ?? throw new InvalidOperationException("Skia can't make a picture for a line of words");
                var canvas = surface.Canvas;
                canvas.Clear(SKColors.Transparent);
                for (var i = 0; i < lines.Count; i++)
                {
                    if (role == OpenerRole.Digits) DrawDigits(canvas, font, lines[i].Text, starts[i], baselines[i], with);
                    else DrawTracked(canvas, font, lines[i].Text, starts[i], baselines[i], tracking, with);
                }
                canvas.Flush();
                return surface.Snapshot();
            }

            var image = Draw(paint);
            // A title in a look with a light sweep or a glow keeps two more copies: bare, and blurred.
            SKImage? bare = null, glow = null;
            if (IsTitle(role) && (style.Sweep || style.Bloom > 0 || NeedsBare))
            {
                using var plain = new SKPaint { Color = colour, IsAntialias = true, Shader = foil };
                bare = Draw(plain);
                var spread = Math.Min(font.Size * 0.16f, pad / 2.6f);
                using var softBlur = SKImageFilter.CreateBlur(spread, spread);
                using var soft = new SKPaint { Color = Lighter(accent), IsAntialias = true, ImageFilter = softBlur };
                glow = Draw(soft);
            }
            var unit = UnitOf(role);
            var units = unit == TextUnit.Line ? [] : Units(font, lines, starts, baselines, capHeight, tracking, unit, info.Width, info.Height);
            // Phase 25: a title that is traced, or that stars gather on, keeps its letters' outlines.
            var outline = IsTitle(role) && NeedsOutline ? Outline(font, lines, starts, baselines, tracking) : null;
            return new Sprite(image, width, height, pad) { Units = units, Size = font.Size, CapHeight = capHeight, Bare = bare, Glow = glow, Outline = outline };
        }
    }

    private static bool IsTitle(OpenerRole role) => role is OpenerRole.Title or OpenerRole.Hero;

    /// <summary>The pieces a line of <paramref name="role"/> moves in, in this look: none for a line that moves as one.</summary>
    private TextUnit UnitOf(OpenerRole role) => role switch
    {
        OpenerRole.Title or OpenerRole.Hero when style.Title != TextAnimator.None => style.TitleUnit,
        OpenerRole.Digits or OpenerRole.Badge or OpenerRole.BadgeLabel or OpenerRole.Title or OpenerRole.Hero => TextUnit.Line,
        _ => style.Text == TextAnimator.None ? TextUnit.Line : style.TextUnit,
    };

    /// <summary>
    /// Cuts a sprite into its words or letters: the glyphs are placed exactly as
    /// <see cref="DrawTracked"/> placed them (each its own width plus the tracking along from the
    /// last), each piece runs to halfway to its neighbour, and each line of a wrapped title to
    /// halfway to the next, so the pieces tile the whole picture: drawn at rest, they are the sprite.
    /// </summary>
    private static List<Unit> Units(SKFont font, List<(string Text, float Width)> lines, float[] starts, float[] baselines, float capHeight, float tracking,
        TextUnit unit, int width, int height)
    {
        var result = new List<Unit>();
        for (var row = 0; row < lines.Count; row++)
        {
            var text = lines[row].Text;
            if (text.Length == 0) continue;
            var widths = font.GetGlyphWidths(text);
            var runes = text.EnumerateRunes().ToList();
            if (widths.Length != runes.Count) continue;
            // Each glyph's left and right, then the pieces as runs of them. An accent typed as its own
            // character (Yoruba's ọ̀, ẹ́) sits on its letter and belongs to its piece: it never arrives on its own.
            var pieces = new List<(float Left, float Right)>();
            var at = starts[row];
            var right = at;
            var open = false;
            for (var i = 0; i < runes.Count; i++)
            {
                if (IsMark(runes[i]))
                {
                    continue; // drawn centred over its letter, inside the letter's piece
                }
                var space = System.Text.Rune.IsWhiteSpace(runes[i]);
                var (from, to) = (at, at + widths[i]);
                at = to + tracking * font.Size;
                right = to;
                if (space)
                {
                    open = false;
                    continue;
                }
                if (unit == TextUnit.Word && open) pieces[^1] = (pieces[^1].Left, to);
                else pieces.Add((from, to));
                open = true;
            }
            var rowTop = row == 0 ? 0 : (baselines[row - 1] + baselines[row] - capHeight) / 2;
            var rowBottom = row == lines.Count - 1 ? height : (baselines[row] + baselines[row + 1] - capHeight) / 2;
            var middle = (pieces.Count > 0 ? (pieces[0].Left + pieces[^1].Right) / 2 : 0);
            for (var i = 0; i < pieces.Count; i++)
            {
                var l = i == 0 ? 0 : (pieces[i - 1].Right + pieces[i].Left) / 2;
                var r = i == pieces.Count - 1 ? width : (pieces[i].Right + pieces[i + 1].Left) / 2;
                result.Add(new Unit(new SKRect(l, rowTop, r, rowBottom), ((pieces[i].Left + pieces[i].Right) / 2 - middle) / font.Size));
            }
        }
        return result;
    }

    /// <summary>Breaks text into lines no wider than <paramref name="maxWidth"/>, at spaces. A line break typed in is kept.</summary>
    private static List<(string Text, float Width)> Wrap(SKFont font, string text, float maxWidth, float tracking)
    {
        var lines = new List<(string, float)>();
        foreach (var paragraph in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var current = "";
            foreach (var word in KeepTogether(paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries)))
            {
                var trial = current.Length == 0 ? word : current + " " + word;
                if (current.Length > 0 && Measure(font, trial, tracking) > maxWidth)
                {
                    lines.Add((current, Measure(font, current, tracking)));
                    current = word;
                }
                else
                {
                    current = trial;
                }
            }
            if (current.Length > 0) lines.Add((current, Measure(font, current, tracking)));
        }
        if (lines.Count == 0) lines.Add(("", 1));
        return lines;
    }

    /// <summary>
    /// The words to wrap, with a short number kept with the word after it and a chapter and verse
    /// with the word before it, so "2 Corinthians 9:7" or "6 pm" is never split across two lines.
    /// </summary>
    private static List<string> KeepTogether(string[] words)
    {
        var pieces = new List<string>();
        for (var i = 0; i < words.Length; i++)
        {
            var word = i + 1 < words.Length && words[i].Length <= 2 && words[i].All(char.IsAsciiDigit) ? words[i] + " " + words[++i] : words[i];
            if (pieces.Count > 0 && word.Length > 2 && char.IsAsciiDigit(word[0]) && word.Contains(':') && !word.Contains(' ')) pieces[^1] += " " + word;
            else pieces.Add(word);
        }
        return pieces;
    }

    /// <summary>A line's width with <paramref name="tracking"/> ems added between its letters (not after the last). An accent typed on its own takes no room.</summary>
    private static float Measure(SKFont font, string text, float tracking)
    {
        if (text.Length == 0) return 0;
        var runes = text.EnumerateRunes().ToList();
        var widths = font.GetGlyphWidths(text);
        if (widths.Length != runes.Count) return font.MeasureText(text) + tracking * font.Size * Math.Max(0, runes.Count - 1);
        var letters = 0;
        var width = 0f;
        for (var i = 0; i < runes.Count; i++)
        {
            if (IsMark(runes[i])) continue;
            width += widths[i];
            letters++;
        }
        return width + tracking * font.Size * Math.Max(0, letters - 1);
    }

    /// <summary>An accent that sits on the letter before it (a combining mark): it takes no tracking and is never a piece of its own.</summary>
    internal static bool IsMark(System.Text.Rune rune) => System.Text.Rune.GetUnicodeCategory(rune) is
        System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark or System.Globalization.UnicodeCategory.EnclosingMark;

    /// <summary>
    /// Draws a line, each glyph placed by hand when it needs to be: with extra (or less) space
    /// between its letters (tracking), or with an accent typed as its own character (Yoruba's
    /// ọ̀, ẹ́ have no single character). Skia's plain text drawing doesn't move such an accent onto
    /// its letter (that's a text shaper's job, which the app doesn't have), so it's centred over
    /// its letter here, and lifted over a capital, which is taller than the small letters it was drawn for.
    /// </summary>
    private static void DrawTracked(SKCanvas canvas, SKFont font, string text, float x, float baseline, float tracking, SKPaint paint)
    {
        if (text.Length == 0) return;
        var widths = font.GetGlyphWidths(text, out var bounds);
        var runes = text.EnumerateRunes().ToList();
        var marks = runes.Any(IsMark);
        if ((tracking == 0 && !marks) || widths.Length != runes.Count)
        {
            canvas.DrawText(text, x, baseline, SKTextAlign.Left, font, paint);
            return;
        }
        var metrics = font.Metrics;
        var lift = Math.Max(0, metrics.CapHeight - metrics.XHeight);
        var positions = new SKPoint[widths.Length];
        var at = 0f;
        var (baseLeft, baseWidth, baseIsCapital, stacked) = (0f, 0f, false, 0f);
        for (var i = 0; i < widths.Length; i++)
        {
            if (IsMark(runes[i]))
            {
                var ink = bounds[i];
                var above = ink.Bottom < -metrics.XHeight * 0.5f;
                // Centred over the letter; above a capital, up by the difference between a capital and a small letter;
                // a second accent on the same letter goes above the first.
                var y = above ? -(baseIsCapital ? lift : 0) - stacked : 0;
                positions[i] = new SKPoint(baseLeft + baseWidth / 2 - (ink.Left + ink.Right) / 2, y);
                if (above) stacked += ink.Height * 1.1f;
                continue;
            }
            positions[i] = new SKPoint(at, 0);
            (baseLeft, baseWidth, stacked) = (at, widths[i], 0f);
            baseIsCapital = System.Text.Rune.IsUpper(runes[i]) || (System.Text.Rune.IsLetter(runes[i]) && bounds[i].Top < -metrics.XHeight * 1.15f && !System.Text.Rune.IsLower(runes[i]));
            at += widths[i] + tracking * font.Size;
        }
        using var blob = SKTextBlob.CreatePositioned(text, font, positions);
        if (blob is not null) canvas.DrawText(blob, x, baseline, paint);
    }

    /// <summary>
    /// The clock's figures each sit in a cell as wide as the widest figure, so "1:11" is as wide as
    /// "0:00" and the clock doesn't shuffle sideways as it counts.
    /// </summary>
    private static float DigitCell(SKFont font) => "0123456789".Max(c => font.MeasureText(c.ToString())) * 1.04f;

    private static float DigitsWidth(SKFont font, string text)
    {
        var cell = DigitCell(font);
        return text.Sum(c => char.IsAsciiDigit(c) ? cell : font.MeasureText(c.ToString()) * 1.3f);
    }

    private static void DrawDigits(SKCanvas canvas, SKFont font, string text, float x, float baseline, SKPaint paint)
    {
        var cell = DigitCell(font);
        foreach (var c in text)
        {
            var glyph = c.ToString();
            var own = font.MeasureText(glyph);
            var room = char.IsAsciiDigit(c) ? cell : own * 1.3f;
            canvas.DrawText(glyph, x + (room - own) / 2, baseline, SKTextAlign.Left, font, paint);
            x += room;
        }
    }

    /// <summary>A font the app ships, from the library's fonts folder; failing that the installed one, or Windows' default.</summary>
    private SKTypeface Face(OpenerFont font) => FaceUncached(font);

    private SKTypeface FaceUncached(OpenerFont font)
    {
        if (fonts?.Find(new LottieFont(font.PostScriptName, font.Family, font.Style, null)) is { } bytes)
        {
            using var data = SKData.CreateCopy(bytes);
            if (SKTypeface.FromData(data) is { } shipped) return shipped;
        }
        return SKTypeface.FromFamilyName(font.Family) ?? SKTypeface.Default;
    }

    private static byte Alpha(double opacity) => (byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255);

    public void Dispose()
    {
        DisposeLightPictures();
        DisposeScenes();
        foreach (var held in sprites.Values) held.Sprite.Dispose();
        sprites.Clear();
        clipBitmap.Dispose();
        backgroundBitmap.Dispose();
        if (backgroundPin.IsAllocated) backgroundPin.Free();
        if (ownsPictures) pictures.Dispose();
        if (!ReferenceEquals(titleFace, SKTypeface.Default)) titleFace.Dispose();
        if (!ReferenceEquals(textFace, SKTypeface.Default)) textFace.Dispose();
    }
}
