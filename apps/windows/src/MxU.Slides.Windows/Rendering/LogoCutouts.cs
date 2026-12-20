using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MxU.Slides.Core.Branding;

namespace MxU.Slides.Windows.Rendering;

/// <summary>
/// The Windows half of cutting a logo out of a white page: it opens the picture, hands its dots to
/// <see cref="StickerCutout"/> (which does the thinking), and saves the result as a PNG, the
/// picture format that can be see-through.
/// </summary>
public static class LogoCutouts
{
    /// <summary>A logo never needs to be wider than this on a 1080p screen; bigger pictures are shrunk first, which also keeps the cut-out quick.</summary>
    public const int WidestDots = 1600;

    /// <summary>
    /// The path of a cut-out copy in <paramref name="folder"/>, or null when the picture needs no
    /// cutting (it is already see-through, or it is a photo rather than a logo on white).
    /// </summary>
    public static async Task<string?> PreparedAsync(string path, string folder)
    {
        BitmapSource source;
        using (var stream = File.OpenRead(path))
        {
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            source = decoder.Frames[0];
        }
        if (source.PixelWidth > WidestDots)
        {
            var scale = (double)WidestDots / source.PixelWidth;
            source = new TransformedBitmap(source, new ScaleTransform(scale, scale));
        }
        var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int width = bgra.PixelWidth, height = bgra.PixelHeight;
        var dots = new byte[width * height * 4];
        bgra.CopyPixels(dots, width * 4, 0);
        if (!StickerCutout.HasWhiteBackground(dots, width, height)) return null;

        // The cutting is plain arithmetic on bytes, so it can run off the window's thread.
        var cut = await Task.Run(() => StickerCutout.Cut(dots, width, height));
        if (cut is null) return null;

        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, Path.GetFileNameWithoutExtension(path) + " (cut out).png");
        var picture = BitmapSource.Create(cut.Width, cut.Height, 96, 96, PixelFormats.Bgra32, null, cut.Bgra, cut.Width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        using (var output = File.Create(target)) encoder.Save(output);
        return target;
    }
}
