using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Json;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Outputs;
using MxU.Slides.Core.Scene;
using MxU.Slides.Windows.Rendering;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Infrastructure;

// Phase 16: the church's house looks, Covenant (hymns, scripture) and Anthem (contemporary songs,
// announcements). Part of the Looks section. It saves pictures of each look's main designs over a
// busy photo and over black, with an English and a Yoruba lyric (made-up words, with tone marks
// and under-dots), the camera designs with a picture in their camera box, the kinetic builds part
// of the way through, the house gallery styles with Yoruba names, and a key feed of each look
// (pictures 66-… to 68-…).
public sealed partial class SelfTest
{
    /// <summary>Made-up lyrics: the same four-line shape in English and Yoruba.</summary>
    private const string HouseEnglish = "Morning light upon the water\nGrace that finds me where I stand\nEvery breath a song of wonder\nHeld forever in Your hand";

    private const string HouseYoruba = "Ọlọ́run mi, ìwọ ni mo gbẹ́kẹ̀lé\nỌwọ́ Rẹ ń ṣọ́ mi ní òru àti ọ̀sán\nẸ jẹ́ ká kọrin ìyìn sí Ọba wa\nÌfẹ́ Rẹ kò ní parí láéláé";

    private const string HouseVerseYoruba = "Olúwa ni olùṣọ́-àgùntàn mi; èmi kì yóò ṣe aláìní. Ó mú mi dùbúlẹ̀ nínú pápá oko tútù.";

    private const string HouseNameYoruba = "Pásítọ̀ Adéṣọlá Ọláníyì";

    /// <summary>The designs whose pictures show a look best, and the words each gets.</summary>
    private static readonly (string Design, bool Lyric)[] HouseShowcase =
    [
        ("Lyrics", true), ("Lyrics (Lower Third)", true), ("Lyrics (Side Third)", true),
        ("Verse + Reference", false), ("Verse + Reference (Lower Third)", false), ("Name + Title", false),
        ("Section Title", false), ("Point", false), ("Quote", false),
    ];

    private async Task HouseLooksCheck(MediaItem worship, MediaItem camera)
    {
        foreach (var pack in StarterPacks.All.Where(p => p.IsHouseLook()))
        {
            var theme = model.Library.Get<Theme>(pack.ThemeId());
            Check($"the {pack.Title()} house look ({pack.ThemeId()}) is in the library and every theme picker", theme is not null
                && model.Themes.Any(t => t.Id == pack.ThemeId())
                && model.Library.Get<Overlay>(pack.OverlayId(StarterPacks.CameraOverlayItem)) is not null);
            if (theme is null) continue;
            var look = Safe(pack.Title());

            // The main designs, in English and Yoruba, over the busy stage photo and over black.
            foreach (var (name, lyric) in HouseShowcase)
            {
                var design = theme.Slides?.FirstOrDefault(s => s.Name == name);
                if (design is null)
                {
                    Check($"{pack.Title()} has a {name} design", false);
                    continue;
                }
                (string Language, string? Words)[] versions = lyric ? [("en", HouseEnglish), ("yo", HouseYoruba)] : [("yo", null)];
                foreach (var (language, words) in versions)
                {
                    var slide = HouseSlide(design, words);
                    var scene = SlideSceneBuilder.Scene(slide, theme, pager: TextLayout.Pager);
                    if (language == "yo")
                    {
                        var text = TextOf(scene);
                        Check($"{pack.Title()} {name}: Yoruba letters reach the screen exactly", text.Contains("ọ", StringComparison.Ordinal) || text.Contains("Ọ", StringComparison.Ordinal));
                    }
                    await Snapshot($"66-house-{look}-{Safe(name)}-{language}-black", scene);
                    await Snapshot($"66-house-{look}-{Safe(name)}-{language}-photo", Over(SlideSceneBuilder.Scene(slide, theme, pager: TextLayout.Pager), camera));
                }
            }

            // The camera designs, with the stand-in camera shot in their camera box.
            var withCamera = WithCameraPicture(theme, camera.Id);
            foreach (var name in StarterPacks.CameraDesigns)
            {
                var design = withCamera.Slides!.Single(s => s.Name == name);
                var scene = SlideSceneBuilder.Scene(HouseSlide(design, null), withCamera, pager: TextLayout.Pager);
                Check($"{pack.Title()} {name}: the camera's picture is drawn inside the design", scene.MediaIds.Contains(camera.Id));
                await Snapshot($"67-camera-{look}-{Safe(name)}", Over(scene, worship));
            }
            // …and as it shows before a camera is picked: the striped placeholder.
            var unpicked = theme.Slides!.Single(s => s.Name == StarterPacks.CameraDesigns[0]);
            await Snapshot($"67-camera-{look}-unassigned", SlideSceneBuilder.Scene(HouseSlide(unpicked, null), theme, pager: TextLayout.Pager));
            var box = MxuJson.Clone(model.Library.Get<Overlay>(pack.OverlayId(StarterPacks.CameraOverlayItem))!);
            foreach (var o in box.Objects.Where(o => o.Fill?.CaptureSourceKind is not null)) o.Fill = new ObjectFill { FillKind = FillKind.Media, MediaId = camera.Id, MediaScaleMode = MediaScaleMode.Fill };
            var timeline = AnimationSequence.PreviewTimeline(box.Objects, box.AnimationOrder);
            await Snapshot($"67-camera-{look}-overlay-box", OverlayPreview.PlayThrough(box, SceneSize.Hd, 0, Math.Max(0, timeline.DismissAt - 0.05), Over(new RenderScene(SceneSize.Hd), worship)));

            // The kinetic lyrics, live, part of the way through (Covenant dissolves line by line, Anthem lifts).
            var song = model.Library.Get<Presentation>(StarterContent.SampleSongId)!;
            var verse = SlideSceneBuilder.ArrangedSlides(song, song.DefaultArrangementId)[1];
            model.Show.Fire(new CueMedia { MediaId = worship.Id, Layer = CueMediaLayer.LoopingVideos }, LayerKind.LoopingVideos);
            model.Show.Fire(verse, song, theme);
            model.RenderOutputs(Rendering.SceneTransition.Cut);
            var lyricItem = model.Show.AnimatedScene().Layers.SelectMany(l => l.Items).FirstOrDefault(i => i.Render.Content is ItemContent.Text t
                && t.Styled.String.Contains("grace", StringComparison.OrdinalIgnoreCase));
            Check($"{pack.Title()}'s lyrics build line by line on Windows", (lyricItem?.AnimationSteps.Count(s => s.Kind == SceneAnimationKind.Enter && s.Ranges is { Count: 1 }) ?? 0) >= 2);
            foreach (var t in new[] { 0.3, 0.8, 1.6 })
                await SnapshotAt($"66-house-{look}-kinetic-{t:0.00}s", model.Show.AnimatedScene(), t);

            // On a key feed (black, for a luma key): no part of the look fills the picture.
            var keyed = KeyFeeds.Apply(SlideSceneBuilder.Scene(HouseSlide(theme.Slides!.Single(s => s.Name == "Lyrics (Lower Third)"), HouseYoruba), theme, pager: TextLayout.Pager),
                KeyFeedMode.Black);
            await Snapshot($"68-keyfeed-{look}-lyrics-lower", keyed);
            var keyedCamera = KeyFeeds.Apply(SlideSceneBuilder.Scene(HouseSlide(withCamera.Slides!.Single(s => s.Name == StarterPacks.CameraDesigns[2]), null), withCamera,
                pager: TextLayout.Pager), KeyFeedMode.Black);
            Check($"{pack.Title()}'s full-screen camera counts as a background on a key feed (only the lower third goes out)", !keyedCamera.MediaIds.Contains(camera.Id));
            await Snapshot($"68-keyfeed-{look}-camera-full", keyedCamera);
            model.ClearAllCommand.Execute(null);
        }

        // The house gallery styles with a Yoruba name and verse typed in.
        foreach (var template in LowerThirdGallery.All.Where(t => t.Style is LowerThirdStyle.Covenant or LowerThirdStyle.Anthem && t.Category is "Speaker" or "Scripture" or "Celebration"))
        {
            var overlay = model.WithLiveText(template.Make());
            foreach (var o in overlay.Objects.Where(o => o.ObjectKind == SlideObjectKind.Text))
                o.Text = o.Name switch { "Name" => HouseNameYoruba, "Verse" => HouseVerseYoruba, "Reference" => "Orin Dáfídì 23:1-2", "Title" => "Olùṣọ́-àgùntàn Àgbà", _ => o.Text };
            KineticText.Reflow(overlay);
            var timeline = AnimationSequence.PreviewTimeline(overlay.Objects, overlay.AnimationOrder);
            await Snapshot($"63-gallery-yoruba-{Safe(template.Category)}-{Safe(template.StyleName)}",
                OverlayPreview.PlayThrough(overlay, SceneSize.Hd, 0, Math.Max(0, timeline.DismissAt - 0.05), Over(new RenderScene(SceneSize.Hd), camera)));
        }
    }

    /// <summary>A slide that uses <paramref name="design"/>: its own sample words, Yoruba ones, or <paramref name="lyric"/> in the first box.</summary>
    private static Slide HouseSlide(Slide design, string? lyric)
    {
        var slide = SampleSlide(design);
        var first = true;
        foreach (var o in slide.Objects)
        {
            o.Text = first && lyric is not null ? lyric : o.Name switch
            {
                "Name" => HouseNameYoruba,
                "Text" when design.Name == StarterPacks.CameraDesigns[2] => HouseNameYoruba,
                "Verse" => HouseVerseYoruba,
                "Reference" => "Orin Dáfídì 23:1-2",
                "Title" => "Olùṣọ́-àgùntàn Àgbà",
                "Section Title" => "Ìjọsìn",
                "Point" => "Ìgbàgbọ́ ni ìdánilójú ohun tí a ń retí",
                "Quote" => "Ẹ máa yọ̀ nínú Olúwa nígbà gbogbo; mo sì tún wí, ẹ máa yọ̀.",
                "Text" => "Ẹ kú àbọ̀ sí ilé Ọlọ́run",
                _ => o.Text,
            };
            first = false;
        }
        return slide;
    }

    /// <summary>A copy of <paramref name="theme"/> whose camera boxes show a library picture instead of a live camera.</summary>
    private static Theme WithCameraPicture(Theme theme, string mediaId)
    {
        var copy = MxuJson.Clone(theme);
        foreach (var o in (copy.Slides ?? []).SelectMany(s => s.Objects).Where(o => o.Fill?.CaptureSourceKind is not null))
            o.Fill = new ObjectFill { FillKind = FillKind.Media, MediaId = mediaId, MediaScaleMode = MediaScaleMode.Fill };
        return copy;
    }
}
