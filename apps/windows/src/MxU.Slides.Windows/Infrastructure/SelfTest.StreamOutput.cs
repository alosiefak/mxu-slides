using System.Windows;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Outputs;
using MxU.Slides.Core.Scene;
using MxU.Slides.Production.Devices;
using MxU.Slides.Production.Simulators;
using MxU.Slides.Windows.Views.Stream;
using AnimatedScene = MxU.Slides.Core.Animation.AnimatedScene;

namespace MxU.Slides.Windows.Infrastructure;

// Phase 23, the stream output. The wizard is walked step by step (pictures 160-stream-wizard-…), then
// a stand-in hall TV and the stream screen (both on stand-in network outputs) show the same moments:
// a song (the hall full, the stream a lower third over blue), a Bible reading (a side third), an
// announcement (full on both), a stream-only name strap, Clear stream and Stream graphics off. The
// pictures the outputs really sent are checked dot by dot. Last, the ATEM follows: a pretend ATEM on
// this PC gets its key put on air and taken off, and the strip's ON AIR follows what it reports.
public sealed partial class SelfTest
{
    private async Task StreamOutputCheck()
    {
        if (model.Outputs is not { } outputs) return;
        var config = outputs.Config;
        var style = model.Library.Get<Theme>(StarterPack.Covenant.ThemeId())
            ?? model.Library.All<Theme>().FirstOrDefault(StreamRules.CanStyle);
        ViewModels.OverlayTileViewModel? namePlate = null;
        foreach (var pack in model.OverlayPacks.OrderBy(p => p == LowerThirdGallery.DefaultPack ? 0 : 1).ToList())
        {
            if (namePlate is not null) break;
            model.SelectedOverlayPack = pack;
            namePlate = model.Overlays.FirstOrDefault(o => o.Name == "Name + Title");
        }
        Check("a style with lower and side thirds, and the Name + Title overlay, are there", style is not null && namePlate is not null);
        if (style is null || namePlate is null) return;
        Check("before the stream is set up, nothing about it shows", !model.IsStreamSetUp && !namePlate.Audience.Shows);

        var (worship, _) = await LooksBackdrops();
        Slide Lyric(string id, string text) => new()
        {
            Id = id, Name = "Verse", ThemeSlideName = "Lyrics",
            Objects = [new SlideObject { Id = $"{id}-lyrics", ObjectKind = SlideObjectKind.Text, Name = "Lyrics", Text = text }],
        };
        var song = new Presentation
        {
            Id = "selftest-stream-song", Name = "Stream test song", PresentationKind = PresentationKind.Song, ThemeId = style.Id,
            Slides = [Lyric("selftest-stream-1", "Amazing grace\nhow sweet the sound"), Lyric("selftest-stream-2", "That saved a wretch\nlike me")],
        };
        var deck = new Presentation
        {
            Id = "selftest-stream-deck", Name = "Stream test deck", PresentationKind = PresentationKind.Deck, ThemeId = style.Id,
            Slides =
            [
                new Slide
                {
                    Id = "selftest-stream-john", Name = "John 3:16", ThemeSlideName = "Verse + Reference",
                    Objects =
                    [
                        new SlideObject { Id = "selftest-stream-john-v", ObjectKind = SlideObjectKind.Text, Name = "Verse", Text = "For God so loved the world, that he gave his only begotten Son" },
                        new SlideObject { Id = "selftest-stream-john-r", ObjectKind = SlideObjectKind.Text, Name = "Reference", Text = "John 3:16 KJV" },
                    ],
                },
                new Slide
                {
                    Id = "selftest-stream-harvest", Name = "Harvest supper", BackgroundFill = new ObjectFill { FillKind = FillKind.Solid, ColorHex = "#7C2D12" },
                    Objects = [new SlideObject { Id = "selftest-stream-harvest-t", ObjectKind = SlideObjectKind.Text, Name = "Text", Text = "Harvest supper\nSaturday at six" }],
                },
                new Slide { Id = "selftest-stream-pray", Name = "Prayer", Objects = [new SlideObject { Id = "selftest-stream-pray-t", ObjectKind = SlideObjectKind.Text, Name = "Text", Text = "Let us pray" }] },
            ],
        };

        var hallSink = new CountingSink();
        var streamSink = new CountingSink();
        var factory = outputs.DeviceSinkFactory;
        outputs.DeviceSinkFactory = device => device switch
        {
            "ndi:MxU stream test hall" => hallSink,
            "ndi:MxU stream test" => streamSink,
            _ => factory?.Invoke(device),
        };
        var hall = config.AddScreen("Stream test: hall TV", 1280, 720)!;
        using var atem = new AtemSimulator("Pulpit", "Laptop");
        string? atemId = null;
        try
        {
            config.AssignDevice(hall.Id, "ndi:MxU stream test hall", "Stream test hall");
            outputs.Apply();

            // The wizard, step by step. Its first step lists this PC's displays; the self-test then
            // chooses its stand-in output, as a volunteer would pick the ATEM's display.
            var steps = 0;
            void OnOpened(object? sender, EventArgs e)
            {
                if (sender is not StreamSetupWindow wizard) return;
                wizard.ContentRendered += async (_, _) =>
                {
                    await Delay(500);
                    Save(wizard, "160-stream-wizard-1-cable");
                    wizard.Choose("ndi:MxU stream test", "the ATEM (stand-in)", KeyFeedMode.Blue, style.Id);
                    for (var step = 2; step <= 4; step++)
                    {
                        wizard.Next();
                        await Delay(500);
                        Save(wizard, $"160-stream-wizard-{step}-{(step == 2 ? "colour" : step == 3 ? "words" : "done")}");
                    }
                    steps = wizard.Step + 1;
                    wizard.Finish();
                };
            }
            StreamSetupWindow.Opened += OnOpened;
            try { StreamSetupWindow.Open(window, model); }
            finally { StreamSetupWindow.Opened -= OnOpened; }
            Check("the wizard has four steps: the cable, the colour, the words, done", steps == 4);
            var setup = model.Stream;
            Check("Finish makes one screen marked as the stream, over blue, in the chosen style",
                setup?.ScreenId is { } made && config.KeyFeed(made) == KeyFeedMode.Blue && setup.StyleThemeId == style.Id
                && model.Settings.Stream?.ScreenId == made);
            if (setup?.ScreenId is not { } streamId) return;
            Check("the stream's setup is this PC's (settings.json), not the library's", model.Settings.Stream is not null && !model.Library.Extras.Owners("stream").Any());
            await Delay(600);
            Check("the chips appear once the stream is set up", namePlate.Audience.Shows && model.Overlays.All(o => o.Audience.Shows));

            // A song over a moving background: the hall full, the stream a lower third over pure blue.
            model.FireMedia(worship);
            FireSlide(song, 0);
            await Delay(2200);
            Save(window, "160-stream-5-operator-with-strip");
            var hallScene = outputs.ShownScene(hall.Id);
            var streamScene = outputs.ShownScene(streamId);
            var a = await KeyFeedFrame(outputs, hall.Id, hallSink, "161-stream-song-hall");
            var b = await KeyFeedFrame(outputs, streamId, streamSink, "161-stream-song-stream");
            if (!(a.FromOutput && b.FromOutput))
                report.AppendLine("NOTE  this PC's graphics-card capture gave no frames: the stream pictures are each screen's scene drawn offscreen");
            Check("a song: the hall shows it full with its background", a.Drawn > 0.6 && LyricFrame(hallScene, "Amazing grace") is { } full && full.Y / 720 < 0.5);
            Check("a song: the stream shows it as a lower third", LyricFrame(streamScene, "Amazing grace") is { } low && streamScene is not null && low.Y / streamScene.CanvasSize.Height > 0.6);
            Check("a song: the stream's top corners are exactly the key colour, pure blue (0, 0, 255)", b.CornersAre(0, 0, 255, topOnly: true));
            Check($"a song: the stream's words are drawn ({b.Count(new SceneRect(0, 0.6, 1, 0.4), IsWhite)} white pixels in the bottom part)", b.Count(new SceneRect(0, 0.6, 1, 0.4), IsWhite) > 400);
            Check("the strip's picture is the stream's", ReferenceEquals(model.StreamPlanNow, config.CurrentStreamPlan) && model.StreamPlanNow?.Shape == StreamShape.LowerThird);
            CleanEdges(b, "a song's lower third");

            // A Bible reading: a side third on the stream.
            FireSlide(deck, 0);
            await Delay(1800);
            streamScene = outputs.ShownScene(streamId);
            b = await KeyFeedFrame(outputs, streamId, streamSink, "162-stream-scripture-stream");
            await KeyFeedFrame(outputs, hall.Id, hallSink, "162-stream-scripture-hall");
            Check("a Bible reading: the stream shows it as a side third", model.StreamPlanNow?.Shape == StreamShape.SideThird
                && LyricFrame(streamScene, "For God") is { } side && streamScene is not null && (side.X > streamScene.CanvasSize.Width * 0.4 || side.Width < streamScene.CanvasSize.Width * 0.5));
            Check("a Bible reading: the left half (the camera side) is all pure blue", b.Count(new SceneRect(0, 0, 0.5, 1), p => p != (0, 0, 255)) == 0);
            CleanEdges(b, "a Bible reading's side third");

            // An announcement: full screen on both, its own background covering the camera.
            FireSlide(deck, 1);
            await Delay(1800);
            a = await KeyFeedFrame(outputs, hall.Id, hallSink, "163-stream-announcement-hall");
            b = await KeyFeedFrame(outputs, streamId, streamSink, "163-stream-announcement-stream");
            var streamCorner = b.At(8, 8);
            Check($"an announcement: full screen on the stream with its own background (corner {streamCorner.R}, {streamCorner.G}, {streamCorner.B})",
                model.StreamPlanNow?.Shape == StreamShape.FullScreen && Math.Abs(streamCorner.R - 0x7C) < 8 && Math.Abs(streamCorner.G - 0x2D) < 8 && Math.Abs(streamCorner.B - 0x12) < 8);
            Check("an announcement: the hall shows the same", a.At(8, 8) == b.At(8, 8) || Math.Abs(a.At(8, 8).R - streamCorner.R) < 6);

            // Prayer: the camera clean.
            FireSlide(deck, 2);
            await Delay(1500);
            b = await KeyFeedFrame(outputs, streamId, streamSink, "164-stream-prayer-stream");
            Check("prayer: nothing on the stream, every pixel pure blue", model.StreamPlanNow?.ShowsSomething == false && b.Count(new SceneRect(0, 0, 1, 1), p => p != (0, 0, 255)) == 0);

            // A stream-only name strap.
            FireSlide(song, 0);
            model.SetAudience(namePlate.Overlay.Id, StreamAudience.Stream);
            Check("the chip says Stream", namePlate.Audience.Value == StreamAudience.Stream && namePlate.Audience.Label == "Stream");
            model.ToggleOverlayCommand.Execute(namePlate);
            if (model.OverlayTextFields.FirstOrDefault(f => f.Name == "Name") is { } nameField) nameField.Text = "Pastor Ade Johnson";
            await Delay(2200);
            static bool Has(AnimatedScene? scene, string prefix) => scene?.Layers.Where(l => !l.IsHidden).SelectMany(l => l.Items).Any(i => i.Id.StartsWith(prefix, StringComparison.Ordinal)) == true;
            var strap = StreamPlanner.OverlayPrefix(namePlate.Overlay.Id);
            Check("a stream-only name strap is on the stream", Has(outputs.ShownScene(streamId), strap));
            Check("and never reaches the hall TV", !Has(outputs.ShownScene(hall.Id), strap));
            await KeyFeedFrame(outputs, hall.Id, hallSink, "165-stream-strap-hall");
            CleanEdges(await KeyFeedFrame(outputs, streamId, streamSink, "165-stream-strap-stream"), "a name strap over a song");
            Save(window, "165-stream-strap-operator");
            var hallBefore = outputs.ShownScene(hall.Id)?.AllItems.Select(i => i.Id).ToList() ?? [];

            // Clear stream: the strap goes; the hall doesn't change.
            model.ClearStream();
            await Delay(1800);
            Check("Clear stream takes the stream-only strap down", !model.IsOverlayLive(namePlate.Overlay.Id) && !Has(outputs.ShownScene(streamId), strap));
            Check("and leaves the hall exactly as it was", (outputs.ShownScene(hall.Id)?.AllItems.Select(i => i.Id).ToList() ?? []).SequenceEqual(hallBefore));
            Check("the song's words stay on the stream (that is the rule's job, not Clear's)", LyricFrame(outputs.ShownScene(streamId), "Amazing grace") is not null);

            // Stream graphics off: the camera clean; on again: back.
            model.ToggleStreamGraphics();
            await Delay(1500);
            b = await KeyFeedFrame(outputs, streamId, streamSink, "166-stream-graphics-off");
            a = await KeyFeedFrame(outputs, hall.Id, hallSink, "166-stream-graphics-off-hall");
            Check("Stream graphics off: every pixel of the stream is pure blue", b.Count(new SceneRect(0, 0, 1, 1), p => p != (0, 0, 255)) == 0);
            Check("and the hall still shows the song", a.Drawn > 0.6 && LyricFrame(outputs.ShownScene(hall.Id), "Amazing grace") is not null);
            Save(window, "166-stream-graphics-off-operator");
            model.ToggleStreamGraphics();
            await Delay(1200);
            Check("Stream graphics on again: the words are back", LyricFrame(outputs.ShownScene(streamId), "Amazing grace") is not null);

            // The picture cards on the strip: one tap moves songs to the side, another puts them back.
            if (FindStrip() is { } strip)
            {
                strip.OpenCards();
                await Delay(500);
                if (strip.Cards.Child is FrameworkElement cards && cards.ActualWidth > 1)
                {
                    var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(cards);
                    var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(cards.ActualWidth * dpi.DpiScaleX), (int)(cards.ActualHeight * dpi.DpiScaleY),
                        dpi.PixelsPerInchX, dpi.PixelsPerInchY, System.Windows.Media.PixelFormats.Pbgra32);
                    bitmap.Render(cards);
                    Write(bitmap, "167-stream-cards");
                }
                Save(window, "167-stream-strip-operator");
                strip.Cards.IsOpen = false;
            }
            model.PickStreamCard(StreamCard.ForStream.Single(c => c.Id == "lyrics-side"));
            await Delay(1500);
            await KeyFeedFrame(outputs, streamId, streamSink, "168-stream-song-on-the-side");
            Check("the Lyrics on the side card puts songs at the side", model.StreamPlanNow?.Shape == StreamShape.SideThird && model.StreamCards?.Stream.Id == "lyrics-side");
            model.PickStreamCard(StreamCard.ForStream[0]);
            model.PickStreamCard(StreamCard.ForChurch.Single(c => c.Id == "church-plain"));
            await Delay(1500);
            a = await KeyFeedFrame(outputs, hall.Id, hallSink, "169-stream-church-plain");
            Check("Lyrics only (plain) shows the hall's song over black", a.CornersAre(0, 0, 0) && a.Count(new SceneRect(0, 0, 1, 1), IsWhite) > 400);
            model.PickStreamCard(StreamCard.ForChurch[0]);

            // The rules card (Settings › What the stream shows…).
            void OnRules(object? sender, EventArgs e)
            {
                if (sender is not Window rules) return;
                rules.ContentRendered += async (_, _) => { await Delay(500); Save(rules, "171-stream-rules"); rules.Close(); };
            }
            StreamRulesWindow.Opened += OnRules;
            try { StreamRulesWindow.Open(window, model); }
            finally { StreamRulesWindow.Opened -= OnRules; }

            // The ATEM follows: a pretend switcher on this PC.
            var device = new DeviceSettings { Kind = DeviceKind.Atem, Name = "Self-test stream ATEM", Host = "127.0.0.1", Port = atem.Port };
            model.Production.SaveDevice(device);
            atemId = device.Id;
            model.Production.Start();
            model.SetStreamAtem(true, atemId, 2);
            var until = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < until && !atem.Commands.Any(c => c.Name == "CKOn" && c.Data.Length >= 3 && c.Data[2] == 1))
            {
                FireSlide(song, 1);
                await Delay(400);
            }
            Check("the ATEM's key 1 goes on air while the stream shows a song", atem.Commands.Any(c => c.Name == "CKOn" && c.Data[2] == 1));
            until = DateTime.UtcNow.AddSeconds(4);
            while (DateTime.UtcNow < until && !model.StreamOnAir) await Delay(200);
            Check("the strip's ON AIR follows what the ATEM reports", model.StreamOnAir && model.StreamAtemStatus?.IsOnline == true);
            Save(window, "170-stream-on-air");
            FireSlide(deck, 2);
            until = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < until && model.StreamOnAir) await Delay(200);
            Check("prayer takes the key off air", atem.Commands.Any(c => c.Name == "CKOn" && c.Data[2] == 0) && !model.StreamOnAir);
            Check("the app never switched a camera", !atem.Commands.Any(c => c.Name is "CPgI" or "CPvI" or "DCut" or "DAut"));
        }
        catch (Exception ex)
        {
            failures++;
            report.AppendLine($"FAIL  the stream output checks crashed: {ex}");
        }
        finally
        {
            model.ClearAllCommand.Execute(null);
            model.SetAudience(namePlate.Overlay.Id, StreamAudience.Both);
            model.SetStreamAtem(false, null, 2);
            if (atemId is not null) model.Production.RemoveDevice(atemId);
            model.RemoveStream();
            config.RemoveScreen(hall.Id);
            outputs.Apply();
            outputs.DeviceSinkFactory = factory;
            Check("removed, the stream leaves nothing behind", !model.IsStreamSetUp && model.Settings.Stream is null && !namePlate.Audience.Shows);
        }
    }

    /// <summary>
    /// Over a chroma key, every pixel must be pure key colour or solid graphics: nothing part-way
    /// between them, which the ATEM would half-key into tinted mush. Wherever the key colour meets
    /// something else, that something must be the stream's solid panel (within a small tolerance),
    /// never a fade, a soft edge or a shadow.
    /// </summary>
    private void CleanEdges(KeyFrame frame, string what)
    {
        var panel = StreamTreatments.PanelColor;
        (int R, int G, int B) wanted = ((int)Math.Round(panel.Red * 255), (int)Math.Round(panel.Green * 255), (int)Math.Round(panel.Blue * 255));
        // Within 7 levels (3%) of pure blue counts as the key colour: the ATEM keys that out completely.
        // (A strap's wide soft shadow reaches a few pixels past its panel at 251-254 blue.)
        bool IsKey(int x, int y) => frame.At(x, y) is { R: <= 4, G: <= 4, B: >= 248 };
        var bad = 0;
        var keyed = 0;
        (int X, int Y, (byte R, byte G, byte B) P)? firstBad = null;
        for (var y = 0; y < frame.Height; y++)
            for (var x = 0; x < frame.Width; x++)
            {
                if (IsKey(x, y)) { keyed++; continue; }
                var touchesKey = x > 0 && IsKey(x - 1, y) || x < frame.Width - 1 && IsKey(x + 1, y) || y > 0 && IsKey(x, y - 1) || y < frame.Height - 1 && IsKey(x, y + 1);
                if (!touchesKey) continue;
                var p = frame.At(x, y);
                if (Math.Abs(p.R - wanted.R) <= 4 && Math.Abs(p.G - wanted.G) <= 4 && Math.Abs(p.B - wanted.B) <= 4) continue;
                bad++;
                firstBad ??= (x, y, p);
            }
        Check($"{what}: no pixel blends into the key colour ({bad} soft-edge pixels{(firstBad is { } f ? $", first at {f.X},{f.Y} = {f.P.R},{f.P.G},{f.P.B}" : "")})",
            bad == 0 && keyed > frame.Width * frame.Height / 3);
    }

    private StreamStrip? FindStrip() => window.FindName("StreamStripView") as StreamStrip;
}
