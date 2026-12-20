using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Json;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;

namespace MxU.Slides.Core.Tests.Library;

// The church's two house looks (Phase 16): Covenant (elegant, for hymns and scripture) and Anthem
// (bold, for contemporary songs and announcements), their gallery styles and camera designs.
// Windows-only content, built only from the shared format.
public class HouseLookTests : ScratchFolderTest
{
    private static readonly StarterPack[] House = [StarterPack.Covenant, StarterPack.Anthem];

    public static TheoryData<StarterPack> HousePacks() => [.. House];

    /// <summary>Every object in a look: its designs' and its overlays'.</summary>
    private static IEnumerable<(string Where, SlideObject Object)> Objects(StarterPack pack) =>
        (pack.MakeTheme().Slides ?? []).SelectMany(s => s.Objects.Select(o => ($"{pack}/{s.Name}", o)))
            .Concat(pack.MakeOverlays().SelectMany(v => v.Objects.Select(o => ($"{pack}/overlay {v.Name}", o))));

    private static bool IsCamera(SlideObject o) => o.Fill is { FillKind: FillKind.Media, CaptureSourceKind: CaptureSourceKind.Camera };

    [Fact]
    public void TheHouseLooksKeepTheirIds()
    {
        // The lead assigns hymns and songs to these: they must never change.
        Assert.Equal("pack.covenant.theme", StarterPack.Covenant.ThemeId());
        Assert.Equal("pack.anthem.theme", StarterPack.Anthem.ThemeId());
        Assert.Equal("Covenant", StarterPack.Covenant.MakeTheme().Name);
        Assert.Equal("Anthem", StarterPack.Anthem.MakeTheme().Name);
        Assert.True(StarterPack.Covenant.IsWorshipLook() && StarterPack.Anthem.IsWorshipLook());
        Assert.Equal([StarterPack.Covenant, StarterPack.Anthem], StarterPacks.All.Where(p => p.IsHouseLook()));
        Assert.Equal("pack.covenant.theme.cameraPip", StarterPack.Covenant.MakeTheme().Slides!.Single(s => s.Name == StarterPacks.CameraDesigns[0]).Id);
        Assert.Equal("pack.anthem.overlay.camera", StarterPack.Anthem.MakeOverlays().Single(o => o.Name == "Camera Box").Id);
    }

    [Theory]
    [MemberData(nameof(HousePacks))]
    public void AHouseLookHasEveryDesignTheOtherWorshipLooksHave(StarterPack pack)
    {
        var names = pack.MakeTheme().Slides!.Select(s => s.Name).ToHashSet();
        foreach (var other in new[] { StarterPack.Arena, StarterPack.Broadcast, StarterPack.ModernSerif, StarterPack.MinimalSans })
            Assert.Superset(other.MakeTheme().Slides!.Select(s => s.Name).ToHashSet(), names);
        Assert.Superset(StarterPacks.CameraDesigns.ToHashSet(), names);

        var overlays = pack.MakeOverlays().Select(o => o.Id.Split('.').Last()).ToHashSet();
        Assert.Superset(new HashSet<string>([.. StarterPacks.OverlayItems, StarterPacks.CameraOverlayItem]), overlays);
        Assert.Contains(pack.KineticBuilds(), b => b.Placeholder.Name == "Lyrics");
    }

    [Theory]
    [MemberData(nameof(HousePacks))]
    public void EveryWordIsInAFontWithYorubasLetters(StarterPack pack)
    {
        // Montserrat is the bundled family with ẹ ọ ṣ (DM Serif Display, Bebas Neue and Poppins
        // have none). Only fixed glyphs may use another: the quotation mark and the clock's digits.
        foreach (var (where, o) in Objects(pack).Where(e => e.Object.ObjectKind == SlideObjectKind.Text))
        {
            var font = o.TextStyle?.FontName ?? "";
            if (o.Name == "Quote Mark" || o.TextLink?.Source == TextSourceKind.Timer) continue;
            Assert.True(font.StartsWith("Montserrat-", StringComparison.Ordinal), $"{where}/{o.Name}: {font}");
        }
    }

    [Theory]
    [MemberData(nameof(HousePacks))]
    public void TextBoxesLeaveRoomForToneMarksAndUnderDots(StarterPack pack)
    {
        // Montserrat's line (ascent + descent) is about 1.22 × its size: a box shorter than that
        // would clip a capital's tone mark or a letter's under-dot. Words that wrap onto more lines
        // (lyrics, verses, points) never sit tighter than 1.04 lines apart.
        foreach (var (where, o) in Objects(pack).Where(e => e.Object.ObjectKind == SlideObjectKind.Text && e.Object.TextLink is null && e.Object.Name != "Quote Mark"))
        {
            var style = o.TextStyle!;
            Assert.True(o.Height >= style.FontSize * 1.2, $"{where}/{o.Name}: {o.Height} tall for {style.FontSize}pt");
            if (o.Text.Contains('\n') || o.Text.Length > 40)
                Assert.True((style.LineHeightMultiple ?? 1) >= 1.04, $"{where}/{o.Name}: line height {style.LineHeightMultiple}");
        }
    }

    [Theory]
    [MemberData(nameof(HousePacks))]
    public void NothingSitsOffTheCanvasAndNothingButACameraCoversIt(StarterPack pack)
    {
        foreach (var (where, o) in Objects(pack))
        {
            var (x, y, w, h) = (o.X ?? 0, o.Y ?? 0, o.Width ?? 0, o.Height ?? 0);
            Assert.True(x >= 0 && y >= 0 && x + w <= 1920 && y + h <= 1080, $"{where}/{o.Name} at {x},{y} {w}×{h}");
            // A key feed would take a shape over the whole canvas for a background (or dim the camera
            // with it, on an overlay); only the full-screen camera may cover it.
            if (o.ObjectKind == SlideObjectKind.Shape && !IsCamera(o))
                Assert.False(w >= 1900 && h >= 1060, $"{where}/{o.Name} covers the whole canvas");
        }
    }

    [Theory]
    [MemberData(nameof(HousePacks))]
    public void TheCameraDesignsFrameALiveCamera(StarterPack pack)
    {
        var theme = pack.MakeTheme();
        foreach (var name in StarterPacks.CameraDesigns)
        {
            var design = theme.Slides!.Single(s => s.Name == name);
            Assert.Equal("Full Slide", design.Folder);
            var camera = Assert.Single(design.Objects, IsCamera);
            Assert.Equal("", camera.Fill!.CaptureSourceId); // no camera chosen yet: the placeholder until one is picked
            Assert.Equal(MediaScaleMode.Fill, camera.Fill.MediaScaleMode);
            Assert.Equal(SlideObjectKind.Text, design.Objects.First(o => o.ObjectKind == SlideObjectKind.Text).ObjectKind);
            Assert.Contains(design.Objects, o => o.ObjectKind == SlideObjectKind.Text && o.Name == "Text");
            // Like a photo, the picture stays until the next slide: nothing leaves on a click.
            Assert.DoesNotContain(design.Objects.SelectMany(o => o.AnimationSteps ?? []), s => s.Kind == AnimationKind.Out);
        }
        var pip = theme.Slides!.Single(s => s.Name == StarterPacks.CameraDesigns[0]).Objects.Single(IsCamera);
        Assert.True(pip.ShapeKind == ShapeKind.RoundedRectangle && pip.CornerRadius > 0 && pip.Stroke is { Width: > 0 } && pip.Shadow is not null,
            "the picture-in-picture camera has rounded corners, a border and a shadow");
        Assert.Equal(16.0 / 9, pip.Width!.Value / pip.Height!.Value, 2);
        var split = theme.Slides!.Single(s => s.Name == StarterPacks.CameraDesigns[1]).Objects.Single(IsCamera);
        Assert.True(split.Width < 1900, "the split camera leaves room for words");
        var full = theme.Slides!.Single(s => s.Name == StarterPacks.CameraDesigns[2]).Objects.Single(IsCamera);
        Assert.True(full is { X: 0, Y: 0, Width: 1920, Height: 1080 }, "the full camera fills the screen");

        var box = pack.MakeOverlays().Single(o => o.Name == "Camera Box");
        Assert.Single(box.Objects, IsCamera);
        Assert.Empty(AnimationEditing.OverlayWarnings(box));
    }

    [Theory]
    [MemberData(nameof(HousePacks))]
    public void AHouseLookIsOnlySharedFormatContent(StarterPack pack)
    {
        // Round-trips through the documents' JSON unchanged: nothing the Mac wouldn't read.
        var theme = pack.MakeTheme();
        var json = MxuJson.Serialize(theme);
        Assert.Equal(json, MxuJson.Serialize(MxuJson.Deserialize<Theme>(json)));
        Assert.DoesNotContain("kinetic", json, StringComparison.OrdinalIgnoreCase);
        foreach (var overlay in pack.MakeOverlays())
        {
            var o = MxuJson.Serialize(overlay);
            Assert.Equal(o, MxuJson.Serialize(MxuJson.Deserialize<Overlay>(o)));
        }
    }

    [Fact]
    public void TheGalleryHasACovenantAndAnAnthemDesignForEveryCategory()
    {
        foreach (var style in new[] { LowerThirdStyle.Covenant, LowerThirdStyle.Anthem })
        {
            var mine = LowerThirdGallery.All.Where(t => t.Style == style).ToList();
            Assert.Equal(LowerThirdGallery.Categories.ToHashSet(), mine.Select(t => t.Category).ToHashSet());
            Assert.Equal(LowerThirdGallery.Categories.Length, mine.Count);
            foreach (var t in mine)
            {
                Assert.EndsWith(style == LowerThirdStyle.Covenant ? ".covenant" : ".anthem", t.Id, StringComparison.Ordinal);
                foreach (var o in t.Make().Objects)
                {
                    if (o.ObjectKind == SlideObjectKind.Text)
                    {
                        var font = o.TextStyle!.FontName!;
                        var digitsOnly = o.Text.All(ch => char.IsDigit(ch) || ch == ':');
                        Assert.True(font.StartsWith("Montserrat-", StringComparison.Ordinal) || digitsOnly && font == "BebasNeue-Regular", $"{t.Id}/{o.Name}: {font}");
                    }
                    else
                    {
                        Assert.False((o.Width ?? 0) >= 1900 && (o.Height ?? 0) >= 1060, $"{t.Id}/{o.Name} covers the whole canvas");
                    }
                }
            }
        }
        // The older designs keep their ids (overlays added from them name them nowhere, but the self-test and docs do).
        Assert.Contains(LowerThirdGallery.All, t => t.Id == "gallery.speaker.broadcast");
        Assert.Equal(["Clean", "Broadcast", "Glass", "Editorial", "Covenant", "Anthem"], LowerThirdGallery.StyleNames);
    }

    [Fact]
    public void AnOlderLibraryGainsTheHouseLooks()
    {
        var library = NewLibrary();
        LibrarySeeder.Seed(library, new DateOnly(2026, 12, 2));
        // A library from before Phase 16: no house looks, no camera boxes.
        foreach (var pack in House)
        {
            library.Delete<Theme>(pack.ThemeId());
            foreach (var overlay in pack.MakeOverlays()) library.Delete<Overlay>(overlay.Id);
        }
        var arena = library.Get<Theme>(StarterPack.Arena.ThemeId())!;
        arena.Name = "Arena (ours)";
        library.Save(arena);

        var reopened = NewLibrary();
        LibrarySeeder.RefreshStarterPacks(reopened);
        foreach (var pack in House)
        {
            var theme = reopened.Get<Theme>(pack.ThemeId());
            Assert.NotNull(theme);
            Assert.NotNull(reopened.Get<Overlay>(pack.OverlayId(StarterPacks.CameraOverlayItem)));
            var lyric = theme.Slides!.Single(s => s.Name == "Lyrics").Objects.First(o => o.ObjectKind == SlideObjectKind.Text);
            Assert.Equal(KineticSplit.Lines, new KineticExtras(reopened.Extras).For(lyric)?.Split);
        }
        Assert.Equal("Arena (ours)", reopened.Get<Theme>(StarterPack.Arena.ThemeId())!.Name); // nothing else touched
    }

    private static TextStyle VerseStyle(Theme theme, string design = "Verse + Reference") =>
        theme.Slides!.Single(s => s.Name == design).Objects.Single(o => o.Name == "Verse").TextStyle!;

    [Theory]
    [MemberData(nameof(HousePacks))]
    public void VersesAreSizedForTheRoomsTvInEveryDesign(StarterPack pack)
    {
        // Seen live on the church's 75-inch TV (2026-12-04): a verse must be readable from the back in
        // all three designs, not only full screen. 1 pt is about 0.86 mm there; capitals are 0.7 of the size.
        var theme = pack.MakeTheme();
        Assert.Equal(84, VerseStyle(theme).FontSize);
        Assert.Equal(60, VerseStyle(theme, "Verse + Reference (Lower Third)").FontSize);
        Assert.Equal(50, VerseStyle(theme, "Verse + Reference (Side Third)").FontSize);
        foreach (var design in new[] { "Verse + Reference", "Verse + Reference (Lower Third)", "Verse + Reference (Side Third)" })
            Assert.DoesNotContain("Regular", VerseStyle(theme, design).FontName); // a thin weight fades at 30 m
        // The thirds turn the page rather than shrink far.
        Assert.True(VerseStyle(theme, "Verse + Reference (Lower Third)").PageOnClick);
        Assert.True(VerseStyle(theme, "Verse + Reference (Side Third)").PageOnClick);
    }

    [Fact]
    public void OnlyTheHouseLooksLyricsKeepShortLinesWhole()
    {
        foreach (var pack in StarterPacks.All)
        {
            var lyrics = pack.MakeTheme().Slides!.Single(s => s.Name == "Lyrics").Objects.First(o => o.ObjectKind == SlideObjectKind.Text).TextStyle!;
            Assert.Equal(pack.IsHouseLook() ? true : null, lyrics.KeepLinesWhole);
            Assert.Equal(pack.IsHouseLook() ? StarterPacks.HouseWholeLineFloor : 0, StarterPacks.WholeLineFloorFor(pack.ThemeId()));
        }
        Assert.Equal(0, StarterPacks.WholeLineFloorFor(null));
        Assert.Equal(0, StarterPacks.WholeLineFloorFor("some-theme-of-yours"));
    }

    private const string HouseLooksList = "windows-house-looks.txt";

    [Fact]
    public void ANewerBuildsHouseDesignsReachALibraryThatNeverEditedThem()
    {
        var library = new LibraryStore(PathFor("library"));
        LibrarySeeder.Seed(library);
        var id = StarterPack.Covenant.ThemeId();
        var list = Path.Combine(library.Root, HouseLooksList);

        // A library from before the list existed, holding an older build's smaller verse.
        var older = StarterPack.Covenant.MakeTheme();
        VerseStyle(older).FontSize = 56;
        library.Save(older);
        File.Delete(list);
        LibrarySeeder.RefreshStarterPacks(library);
        Assert.Equal(84, VerseStyle(library.Get<Theme>(id)!).FontSize);
        Assert.Equal(StarterPacks.HouseLookRevision.ToString(), File.ReadAllLines(list)[0]);

        // Up to date: nothing is rewritten at the next launch.
        var stamp = File.GetLastWriteTimeUtc(list);
        LibrarySeeder.RefreshStarterPacks(library);
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(list));

        // An older design the app itself saved (its fingerprint is on the list) is replaced by a newer revision…
        library.Save(older);
        File.WriteAllText(list, $"1\n{id} {LibrarySeeder.Fingerprint(library.Get<Theme>(id)!)}\n");
        LibrarySeeder.RefreshStarterPacks(library);
        Assert.Equal(84, VerseStyle(library.Get<Theme>(id)!).FontSize);
    }

    [Fact]
    public void AHouseDesignEditedByHandIsNeverReplaced()
    {
        var library = new LibraryStore(PathFor("library"));
        LibrarySeeder.Seed(library);
        var id = StarterPack.Anthem.ThemeId();
        var list = Path.Combine(library.Root, HouseLooksList);

        var mine = MxuJson.Clone(library.Get<Theme>(id)!);
        VerseStyle(mine).FontSize = 70;
        library.Save(mine);
        var lines = File.ReadAllLines(list);
        lines[0] = "1"; // as if a newer build opened this library
        File.WriteAllLines(list, lines);
        LibrarySeeder.RefreshStarterPacks(library);

        Assert.Equal(70, VerseStyle(library.Get<Theme>(id)!).FontSize);
        // …and it stays "edited" for the revisions after that one too.
        lines = File.ReadAllLines(list);
        lines[0] = "1";
        File.WriteAllLines(list, lines);
        LibrarySeeder.RefreshStarterPacks(library);
        Assert.Equal(70, VerseStyle(library.Get<Theme>(id)!).FontSize);
        // The other look, untouched, is still the build's own.
        Assert.True(MxuJson.StructurallyEqual(VerseStyle(StarterPack.Covenant.MakeTheme()), VerseStyle(library.Get<Theme>(StarterPack.Covenant.ThemeId())!)));
    }

    [Theory]
    [MemberData(nameof(HousePacks))]
    public void ALyricOrVerseSlideTakesOnePressOfNext(StarterPack pack)
    {
        // Seen live (2026-12-04): each press first played the words' exit and left a blank screen;
        // a second press was needed to reach the next slide. The house looks' word designs have no builds.
        var designs = pack.MakeTheme().Slides!.Where(s => s.Name.StartsWith("Lyrics", StringComparison.Ordinal) || s.Name.StartsWith("Verse", StringComparison.Ordinal)).ToList();
        Assert.True(designs.Count >= 6, $"{pack}: only {designs.Count} lyric and verse designs");
        foreach (var design in designs)
        {
            Assert.True(AnimationSequence.AdvanceCount(design.Objects, design.AnimationOrder) == 0, $"{pack}/{design.Name} takes extra presses");
            // …and nothing on it leaves by itself (the reference line once faded out right after it came in).
            Assert.DoesNotContain(design.Objects.SelectMany(o => o.AnimationSteps ?? []), st => st.Kind == AnimationKind.Out);
        }
    }

    [Theory]
    [MemberData(nameof(AllPacks))]
    public void EveryLooksLyricAndVerseSlidesTakeOnePressOfNext(StarterPack pack)
    {
        // Seen in volunteer training (2026-12-20): the Mac's looks (Clean Geometric, the default, and the
        // rest) also blanked the screen on the first press. Windows drops those exits in every look.
        var designs = pack.MakeTheme().Slides!.Where(s => s.Name.StartsWith("Lyrics", StringComparison.Ordinal) || s.Name.StartsWith("Verse", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(designs);
        foreach (var design in designs)
        {
            Assert.True(AnimationSequence.AdvanceCount(design.Objects, design.AnimationOrder) == 0, $"{pack}/{design.Name} takes extra presses");
            Assert.DoesNotContain(design.Objects.SelectMany(o => o.AnimationSteps ?? []), st => st.Kind == AnimationKind.Out);
            // The words still arrive with the look's motion.
            Assert.Contains(design.Objects.SelectMany(o => o.AnimationSteps ?? []), st => st.Kind == AnimationKind.In);
        }
        // Overlays keep their exits: they leave when they are taken down.
        Assert.All(pack.MakeOverlays().Where(o => o.Id.EndsWith(".scriptureVerse", StringComparison.Ordinal)),
            o => Assert.Contains(o.Objects.SelectMany(x => x.AnimationSteps ?? []), st => st.Kind == AnimationKind.Out));
    }

    public static TheoryData<StarterPack> AllPacks() => [.. StarterPacks.All];

    [Theory]
    [MemberData(nameof(HousePacks))]
    public void TheFullScreenVerseBoxStaysClearOfALiveTag(StarterPack pack)
    {
        // Seen on the church TV (2026-12-04): a verse in two languages filled its box, and its first line sat
        // right under the LIVE tag in the corner. The box now starts lower; five lines of the verse still fit.
        var theme = pack.MakeTheme();
        var verse = theme.Slides!.Single(s => s.Name == "Verse + Reference").Objects.Single(o => o.Name == "Verse");
        var box = SlideSceneBuilder.Frame(verse);
        Assert.Equal((StarterPacks.HouseVerseTop, StarterPacks.HouseVerseBottom), (box.Y, box.Bottom));
        foreach (var id in new[] { "live.bug", "live.clock", "live.covenant", "live.anthem" })
        {
            var tag = LowerThirdGallery.All.First(t => t.Id == $"gallery.{id}").Make();
            var drawn = OverlayCollisions.VisibleRects(tag);
            Assert.NotEmpty(drawn);
            Assert.All(drawn, r => Assert.True(r.Bottom + 30 <= box.Y, $"{id}: the tag ends at {r.Bottom}, the verse box starts at {box.Y}"));
        }
        var style = SlideSceneBuilder.StyledTextFor(verse, theme, verse);
        Assert.True(5 * style.FontSize * style.LineHeightMultiple <= box.Height);
    }
}
