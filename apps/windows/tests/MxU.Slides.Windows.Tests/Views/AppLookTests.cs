using System.IO;
using System.Windows.Media;
using System.Xml.Linq;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows.Tests.Views;

// The look of the app's own windows (Themes/Dark.xaml, HOW-IT-WORKS section 66): the palette
// keeps text readable, and the title bars get the right colours (Views/DarkTitleBars.cs).
public class AppLookTests
{
    [Fact]
    public void TitleBarColoursAreSentRedFirst()
    {
        // Win32 wants 0x00BBGGRR; #151412 is red 0x15, green 0x14, blue 0x12.
        Assert.Equal(0x00121415, DarkTitleBars.ColorRef(Color.FromRgb(0x15, 0x14, 0x12)));
        Assert.Equal(0x000000FF, DarkTitleBars.ColorRef(Colors.Red));
        Assert.Equal(0x00FF0000, DarkTitleBars.ColorRef(Colors.Blue));
    }

    [Fact]
    public void TextIsReadableOnEverySurface()
    {
        var palette = Palette();
        // WCAG AA: 4.5:1 for text. The faint grey (hints) is the one most at risk.
        foreach (var text in new[] { "TextColor", "MutedTextColor", "FaintTextColor" })
            foreach (var surface in new[] { "BasePlaneColor", "CardColor", "FieldColor", "ChromeBarColor" })
                Assert.True(Contrast(palette[text], palette[surface]) >= 4.5, $"{text} on {surface}: {Contrast(palette[text], palette[surface]):0.0}:1");
        // Body text on a button, and white on the filled accent button.
        Assert.True(Contrast(palette["TextColor"], palette["HoverColor"]) >= 4.5);
        Assert.True(Contrast(Colors.White, palette["AccentFillColor"]) >= 4.5);
    }

    [Fact]
    public void FocusAndStateColoursStandOut()
    {
        var palette = Palette();
        // WCAG's 3:1 for the parts of a control you need to see: the focus ring, an empty tick box's edge.
        Assert.True(Contrast(palette["AccentColor"], palette["BasePlaneColor"]) >= 3);
        Assert.True(Contrast(palette["AccentColor"], palette["CardColor"]) >= 3);
        Assert.True(Contrast(palette["LiveColor"], palette["CardColor"]) >= 3);
        Assert.True(Contrast(palette["GoodColor"], palette["CardColor"]) >= 3);
        Assert.True(Contrast(palette["WarnColor"], palette["CardColor"]) >= 3);
    }

    /// <summary>The named colours in Themes/Dark.xaml, read from the source file.</summary>
    private static Dictionary<string, Color> Palette()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "MxU.Slides.Windows", "Themes", "Dark.xaml"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var xaml = XDocument.Load(Path.Combine(dir.FullName, "src", "MxU.Slides.Windows", "Themes", "Dark.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        return xaml.Root!.Elements(wpf + "Color").ToDictionary(
            e => (string)e.Attribute(x + "Key")!,
            e => (Color)ColorConverter.ConvertFromString(e.Value.Trim()));
    }

    /// <summary>WCAG's contrast ratio between two colours (1 to 21).</summary>
    private static double Contrast(Color a, Color b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}
