using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;
using MxU.Slides.Windows.Infrastructure;

namespace MxU.Slides.Windows.Rendering;

/// <summary>
/// Which part of a picture has something in it, for the rule that says which overlays collide
/// (Core/Scene/OverlayCollisions.cs). A motion template's overlay is one picture the size of the
/// whole screen, clear everywhere but its strap; measured by its box it "covered" everything and
/// took every other overlay down. Here the picture is opened small and its see-through pixels are
/// left out, so only the strap counts.
/// </summary>
public sealed partial class MediaHub
{
    // Measured once per picture; again only when its file has changed (a template's still is redrawn in place).
    private readonly Dictionary<string, (DateTime Written, OverlayCollisions.DrawnPart? Part)> drawnParts = new(StringComparer.Ordinal);

    /// <summary>The part of an image in the library that isn't see-through; null for anything else, or a file that can't be read.</summary>
    public OverlayCollisions.DrawnPart? DrawnPart(string mediaId)
    {
        if (resolve(mediaId) is not { Kind: MediaKind.Image } media) return null;
        DateTime written;
        try { written = File.GetLastWriteTimeUtc(media.Path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
        if (drawnParts.TryGetValue(mediaId, out var known) && known.Written == written) return known.Part;
        var part = MeasureDrawnPart(media.Path);
        drawnParts[mediaId] = (written, part);
        return part;
    }

    /// <summary>How wide the picture is looked at: enough to place an edge within a few pixels of a 1920 screen.</summary>
    private const int DrawnPartWidth = 320;

    internal static OverlayCollisions.DrawnPart? MeasureDrawnPart(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
            if (frame.PixelWidth <= 0 || frame.PixelHeight <= 0) return null;
            BitmapSource source = frame;
            if (frame.PixelWidth > DrawnPartWidth)
            {
                var scale = (double)DrawnPartWidth / frame.PixelWidth;
                source = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
            }
            var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            var (width, height) = (bgra.PixelWidth, bgra.PixelHeight);
            var pixels = new byte[width * height * 4];
            bgra.CopyPixels(pixels, width * 4, 0);
            var part = OverlayCollisions.DrawnPartOf(pixels, width, height);
            // The picture's own shape, not the small copy's (rounding a 1920 × 1080 picture down changes it slightly).
            return part with { Aspect = (double)frame.PixelWidth / frame.PixelHeight };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException
            or InvalidOperationException or System.Runtime.InteropServices.COMException or FileFormatException)
        {
            Log.Warn($"Could not measure the drawn part of {path}: {ex.Message}");
            return null;
        }
    }
}
