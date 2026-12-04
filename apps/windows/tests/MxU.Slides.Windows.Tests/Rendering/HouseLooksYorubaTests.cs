using System.Globalization;
using System.Windows;
using System.Windows.Media;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;
using MxU.Slides.Windows.Rendering;

namespace MxU.Slides.Windows.Tests.Rendering;

// The house looks (Covenant and Anthem, Phase 16) with Yoruba words, laid out the way the screens
// draw them: every letter comes from the design's own font (no stand-in font's letter in the middle
// of a word), and a line's tone marks never touch the under-dots of the line above.
public class HouseLooksYorubaTests
{
    /// <summary>A made-up Yoruba lyric: tone marks, under-dots, both together, and capitals with marks at the start of lines.</summary>
    private const string Yoruba = "Ọlọ́run mi, ìwọ ni mo gbẹ́kẹ̀lé\nỌwọ́ Rẹ ń ṣọ́ mi ní òru àti ọ̀sán\nẸ jẹ́ ká kọrin ìyìn sí Ọba wa\nÌfẹ́ Rẹ kò ní parí láéláé";

    /// <summary>
    /// The app loads its bundled fonts from the library's fonts folder at launch; a test has no
    /// library, so it puts them in a scratch one the same way (without them, WPF would quietly
    /// stand Segoe UI in for Montserrat and every check here would pass for the wrong reason).
    /// </summary>
    private static void LoadBundledFonts()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MxU house looks fonts " + Environment.ProcessId);
        System.IO.Directory.CreateDirectory(root);
        BundledFonts.AddTo(root, BundledFonts.ShippedFolder);
        FontMap.ActivateStored(root);
    }

    private static void OnWpfThread(Action work)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                LoadBundledFonts();
                work();
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromMinutes(2)), "layout didn't finish in two minutes");
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    /// <summary>A slide that uses <paramref name="design"/> with Yoruba in every box people type into.</summary>
    private static Slide YorubaSlide(Slide design) => new()
    {
        Id = $"yoruba-{design.Id}", Name = design.Name, ThemeSlideName = design.Name,
        Objects = [.. design.Objects.Where(o => o.ObjectKind == SlideObjectKind.Text && o.TextLink is null && o.Name != "Quote Mark")
            .Select(o => new SlideObject { Id = $"yoruba-{o.Id}", ObjectKind = SlideObjectKind.Text, Name = o.Name, Text = Yoruba })],
    };

    public static TheoryData<string> HousePacks() => [.. StarterPacks.All.Where(p => p.IsHouseLook()).Select(p => p.Raw())];

    [Theory]
    [MemberData(nameof(HousePacks))]
    public void YorubaLettersComeFromTheDesignsOwnFontAndClearTheLineAbove(string raw)
    {
        var pack = StarterPacks.All.Single(p => p.Raw() == raw);
        OnWpfThread(() =>
        {
            var theme = pack.MakeTheme();
            var checkedLines = 0;
            foreach (var design in theme.Slides!)
            {
                var scene = SlideSceneBuilder.Scene(YorubaSlide(design), theme);
                foreach (var item in scene.Layers.SelectMany(l => l.Items))
                {
                    if (item.Content is not ItemContent.Text { Styled: var styled } || !styled.String.Contains('Ọ')
                        && !styled.String.Contains('ọ')) continue;

                    // Every character is in the font itself, so WPF never borrows another font's letter.
                    Assert.True(FontMap.Resolve(styled.FontName).Typeface.TryGetGlyphTypeface(out var glyphs), $"{design.Name}: {styled.FontName} has no glyphs");
                    // …and it really is the bundled face, not a system font standing in for a missing one.
                    Assert.Equal(styled.FontName.Split('-')[0], glyphs.FamilyNames.Values.First().Replace(" ", ""));
                    var missing = styled.String.Where(ch => !char.IsWhiteSpace(ch) && !glyphs.CharacterToGlyphMap.ContainsKey(ch)).Distinct().ToList();
                    Assert.True(missing.Count == 0, $"{pack}/{design.Name}: {styled.FontName} lacks {string.Join(" ", missing.Select(c => $"U+{(int)c:X4}"))}");

                    // Each line's ink (tone marks above, under-dots below) stays clear of the next line's.
                    var layout = TextLayout.Build(styled, item.Frame, 1.0);
                    for (var i = 0; i + 1 < layout.Lines.Count; i++)
                    {
                        var upper = Ink(layout.Lines[i]);
                        var lower = Ink(layout.Lines[i + 1]);
                        if (upper.IsEmpty || lower.IsEmpty) continue;
                        Assert.True(upper.Bottom <= lower.Top + 0.5,
                            $"{pack}/{design.Name}: line {i + 1}'s under-dots ({upper.Bottom:0.0}) reach line {i + 2}'s tone marks ({lower.Top:0.0})");
                        checkedLines++;
                    }
                }
            }
            Assert.True(checkedLines >= 10, $"{pack}: only {checkedLines} line pairs checked");
        });
    }

    /// <summary>Where a laid-out line really puts ink: the outline of every glyph, marks included.</summary>
    private static Rect Ink(TextLayout.Line line)
    {
        var bounds = Rect.Empty;
        foreach (var (piece, offset) in line.Glyphs ?? [(line.Text, 0.0)])
        {
            var geometry = piece.BuildGeometry(new Point(line.X + offset, line.Y));
            if (!geometry.Bounds.IsEmpty) bounds.Union(geometry.Bounds);
        }
        return bounds;
    }

    [Fact]
    public void TheHouseGalleryStylesTypeYorubaInTheirOwnFonts()
    {
        OnWpfThread(() =>
        {
            foreach (var template in LowerThirdGallery.All.Where(t => t.Style is LowerThirdStyle.Covenant or LowerThirdStyle.Anthem))
                foreach (var o in template.Make().Objects.Where(o => o.ObjectKind == SlideObjectKind.Text && o.TextLink is null))
                {
                    var font = o.TextStyle!.FontName!;
                    // Digits-only fields (a date's day) may use Bebas Neue's even figures.
                    if (o.Text.All(ch => char.IsDigit(ch) || ch == ':')) continue;
                    Assert.True(FontMap.Resolve(font).Typeface.TryGetGlyphTypeface(out var glyphs), font);
                    Assert.Equal(font.Split('-')[0], glyphs.FamilyNames.Values.First().Replace(" ", ""));
                    var missing = Yoruba.Where(ch => !char.IsWhiteSpace(ch) && !glyphs.CharacterToGlyphMap.ContainsKey(ch)).Distinct().ToList();
                    Assert.True(missing.Count == 0, $"{template.Id}/{o.Name}: {font} lacks {string.Join(" ", missing.Select(c => ((int)c).ToString("X4", CultureInfo.InvariantCulture)))}");
                }
        });
    }

    /// <summary>The look's Lyrics design laid out with these words, as the screen draws it.</summary>
    private static TextLayout LyricLayout(StarterPack pack, string words)
    {
        var theme = pack.MakeTheme();
        var design = theme.Slides!.Single(s => s.Name == "Lyrics");
        var box = design.Objects.First(o => o.ObjectKind == SlideObjectKind.Text);
        var slide = new Slide
        {
            Id = "whole-lines", Name = "Lyrics", ThemeSlideName = "Lyrics",
            Objects = [new SlideObject { Id = "whole-lines-text", ObjectKind = SlideObjectKind.Text, Name = box.Name, Text = words }],
        };
        var item = SlideSceneBuilder.Scene(slide, theme).Layers.SelectMany(l => l.Items)
            .Single(i => i.Content is ItemContent.Text { Styled: var s } && s.String.Length > 0 && string.Equals(s.String, words, StringComparison.OrdinalIgnoreCase));
        return TextLayout.Build(((ItemContent.Text)item.Content).Styled, item.Frame, 1.0);
    }

    [Theory]
    [MemberData(nameof(HousePacks))]
    public void AShortHymnLineShrinksALittleRatherThanBreakInTwo(string raw)
    {
        // Seen live (2026-12-04): "Thy kingdom come, O God," broke into "Thy kingdom / come, O God," at full size.
        var pack = StarterPacks.All.Single(p => p.Raw() == raw);
        OnWpfThread(() =>
        {
            var hymn = LyricLayout(pack, "Thy kingdom come, O God,\nThy rule, O Christ, begin;");
            var whole = hymn.Lines.Count == 2 && hymn.FontScale >= StarterPacks.HouseWholeLineFloor - 0.001 && !hymn.Overflows;
            var wrapped = hymn.Lines.Count > 2 && hymn.FontScale > 0.999;
            Assert.True(whole || wrapped, $"{pack}: {hymn.Lines.Count} lines at {hymn.FontScale:0.000} is neither whole lines nor full size");
            if (pack == StarterPack.Covenant) Assert.True(whole, $"Covenant: {hymn.Lines.Count} lines at {hymn.FontScale:0.000}");

            // Two short lines stay at full size: nothing shrinks that doesn't need to.
            var shortLines = LyricLayout(pack, "Amen, amen\nO Lord");
            Assert.Equal(2, shortLines.Lines.Count);
            Assert.True(shortLines.FontScale > 0.999);

            // A line far too long to keep whole wraps at full size, as before; it never turns small.
            var longLine = LyricLayout(pack, "All I have needed Thy hand hath provided;");
            Assert.True(longLine.Lines.Count >= 2);
            Assert.True(longLine.FontScale > 0.999, $"{pack}: a long line shrank to {longLine.FontScale:0.000}");
            Assert.False(longLine.Overflows);
        });
    }
}
