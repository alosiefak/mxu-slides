using MxU.Slides.Core.Branding;

namespace MxU.Slides.Core.Tests.Branding;

// Cutting a logo out of a white page (Branding/StickerCutout.cs).
public class StickerCutoutTests
{
    /// <summary>A white page with a blue ring on it (white inside the ring), and one stray dark dot.</summary>
    private static byte[] Page(int size, out int centre)
    {
        var bgra = new byte[size * size * 4];
        Array.Fill(bgra, (byte)255);
        centre = size / 2;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var r = Math.Sqrt((x - centre) * (x - centre) + (y - centre) * (y - centre));
                if (r < size * 0.18 || r > size * 0.3) continue;
                var i = (y * size + x) * 4;
                bgra[i] = 200; bgra[i + 1] = 60; bgra[i + 2] = 20;
            }
        }
        bgra[(4 * size + 4) * 4] = 0; // a speck of noise near the corner
        return bgra;
    }

    private static byte Alpha(StickerCutout.Picture picture, int x, int y) => picture.Bgra[(y * picture.Width + x) * 4 + 3];

    [Fact]
    public void AWhitePageIsRecognisedAndAPhotoOrACutOutIsNot()
    {
        var page = Page(200, out _);
        Assert.True(StickerCutout.HasWhiteBackground(page, 200, 200));

        var photo = new byte[200 * 200 * 4];
        Array.Fill(photo, (byte)120);
        Assert.False(StickerCutout.HasWhiteBackground(photo, 200, 200));

        var clear = (byte[])page.Clone();
        for (var i = 3; i < clear.Length; i += 4) clear[i] = 0;
        Assert.False(StickerCutout.HasWhiteBackground(clear, 200, 200));
    }

    [Fact]
    public void TheRingIsKeptWithItsWhiteMiddleAndThePageGoesClear()
    {
        var page = Page(200, out _);
        var cut = StickerCutout.Cut(page, 200, 200);
        Assert.NotNull(cut);
        // Trimmed to the ring (about 120 across) plus its thin white edge, not the whole page.
        Assert.InRange(cut.Width, 122, 140);
        Assert.Equal(cut.Width, cut.Height);
        var middle = cut.Width / 2;
        Assert.Equal(0, Alpha(cut, 0, 0));                         // outside: clear
        Assert.Equal(255, Alpha(cut, middle, middle));             // the white inside the ring: kept
        var i = (middle * cut.Width + middle) * 4;
        Assert.Equal(255, cut.Bgra[i]);                            // …and still white
        var onRing = (middle * cut.Width + middle + (int)(200 * 0.24)) * 4;
        Assert.Equal((200, 60, 20, 255), (cut.Bgra[onRing], cut.Bgra[onRing + 1], cut.Bgra[onRing + 2], cut.Bgra[onRing + 3]));
    }

    [Fact]
    public void ABlankPageHasNothingToCut()
    {
        var blank = new byte[50 * 50 * 4];
        Array.Fill(blank, (byte)255);
        Assert.Null(StickerCutout.Cut(blank, 50, 50));
    }
}
