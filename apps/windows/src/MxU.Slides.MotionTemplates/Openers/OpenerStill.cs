using MxU.Slides.Core.Motion;
using MxU.Slides.Core.Openers;
using MxU.Slides.MotionTemplates.Lottie;
using SkiaSharp;

namespace MxU.Slides.MotionTemplates.Openers;

/// <summary>
/// An opener as one still picture (Phase 25): its best moment (the plan's hero frame, when the
/// title has landed and the set piece is at its fullest), drawn at full size and saved as a PNG.
/// For a slide background, the screens before the video is ready, or a picture for the church's
/// social media. Drawn by the same renderer as the video, so it matches it exactly.
/// </summary>
public static class OpenerStill
{
    /// <summary>Draws <paramref name="plan"/>'s hero frame at <paramref name="width"/> × <paramref name="height"/> into a PNG at <paramref name="path"/>.</summary>
    public static void Save(OpenerPlan plan, string path, ILottieFonts fonts, int width = 1920, int height = 1080)
    {
        using var crew = new RenderCrew("Opener still");
        using var renderer = new OpenerRenderer(plan, width, height, crew, fonts);
        using var target = new LottieFrame(renderer.Width, renderer.Height);
        var at = plan.HeroSeconds;
        renderer.Render(plan.FrameAt(at), (long)Math.Round(at * plan.Recipe.FrameRate), target);
        using var bitmap = new SKBitmap();
        var pin = System.Runtime.InteropServices.GCHandle.Alloc(target.Pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            bitmap.InstallPixels(new SKImageInfo(renderer.Width, renderer.Height, SKColorType.Bgra8888, SKAlphaType.Premul), pin.AddrOfPinnedObject(), target.Stride);
            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllBytes(path, data.ToArray());
        }
        finally
        {
            pin.Free();
        }
    }
}
