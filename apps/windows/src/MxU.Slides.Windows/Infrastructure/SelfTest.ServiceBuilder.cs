using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using MxU.Slides.Assistant.Builder;
using MxU.Slides.Assistant.Testing;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;
using MxU.Slides.Windows.ViewModels;
using MxU.Slides.Windows.Views;
using MxU.Slides.Windows.Views.ServiceBuilder;

namespace MxU.Slides.Windows.Infrastructure;

/// <summary>
/// The Phase 19 Service builder checks (Views/ServiceBuilder): a made-up carol service's order of
/// programme (a song the library doesn't have, a Yoruba-labelled row, two readings, a named
/// reader, a prayer request that must never leave the PC, announcements and sermon notes) goes
/// through the window. The review table, Design with AI against the stand-in server, lyrics added
/// for the missing song, Build service, the built service in the SERVICE panel, a reading fired
/// with its made background and name strap live, building the same date again (replace, not a
/// second service), the cue sheet and Settings › Service builder. Videos are made small
/// (480 × 270) and the job is stopped once the reading's background is made. Pictures are "sb-…".
/// </summary>
public sealed partial class SelfTest
{
    private const string BuilderProgramme =
        """
        Carol Service – 27 December 2026
        9:55 Countdown
        10:00 Welcome & Opening Prayer – Sis. Bola Ade
        PRAISE & WORSHIP:
        - O Come All Ye Faithful
        - River of Mercy
        Ìjọsìn – Bro. Tunde
        First reading: Isaiah 9:2-7 – Bro. Ade
        Second reading: Luke 2:8-14 (Sis. Kemi)
        Choir ministration (5 min)
        Sermon: The Light Has Come – Pastor Grace
        Ọrẹ
        Announcements
        Prayer requests: Mary Okafor, surgery Tuesday
        Benediction
        """;

    private async Task ServiceBuilderCheck()
    {
        var windows = new List<Window>();
        var services = new List<string>();
        using var server = new FakeAnthropicServer();
        try
        {
            model.ClearAllCommand.Execute(null);
            model.RemoveAssistantKey();
            model.SetMotionLibraryFolder(null);
            var faithful = BuilderSong();
            Check("the toolbar has a Service builder button", window.FindName("ServiceBuilderButton") is Button);

            var builder = ServiceBuilderWindow.Open(window, model);
            windows.Add(builder);
            await Delay(500);
            builder.ProgrammeBox.Text = BuilderProgramme;
            builder.NamesBox.Text = "Preacher: Pastor Grace";
            builder.NotesBox.Text = "The Light Has Come\n\nIsaiah 9:2\nThe people that walked in darkness have seen a great light.\n\nGod comes near\nHe does not wait for us to find the way.";
            builder.AnnouncementsBox.Text = "Watchnight Service\nThursday 31 December, 10pm\n\nNew Year Thanksgiving\nFriday 1 January, 11am";
            builder.DatePicker.SelectedDate = new DateTime(2026, 12, 27);
            builder.StyleBox.SelectedItem = ServiceStyle.Carol;
            await Delay(200);
            Save(builder, "sb-1-programme");

            await builder.DesignNow();
            await Delay(600);
            var design = builder.Design!;
            Check("the programme is designed: walk-in, countdown and opener first, the walk-out last",
                design.Rows.Take(3).Select(r => r.Moment).SequenceEqual([Moment.WalkIn, Moment.Countdown, Moment.Opener]) && design.Rows[^1].Title == "Walk-out");
            Check("the Yoruba row is read as worship, the library song is matched and the new one is missing",
                design.Rows.Any(r => r.Moment == Moment.Worship) && design.Rows.Any(r => r.Content.Key == $"song:{faithful.Id}")
                && design.Missing.Select(r => r.Title).SequenceEqual(["River of Mercy"]));
            if (design.Missing.Select(r => r.Title).SequenceEqual(["River of Mercy"]) is false || !design.Rows.Any(r => r.Content.Key == $"song:{faithful.Id}"))
                report.AppendLine($"NOTE  builder rows: {string.Join(" | ", design.Rows.Select(r => $"{r.Title} [{r.Moment}] {r.Content.Key}"))}; library songs named like these: {string.Join(", ", model.Library.All<Presentation>().Where(p => p.Name.Contains("Faithful", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Mercy", StringComparison.OrdinalIgnoreCase)).Select(p => $"{p.Name} ({p.Folder})"))}");
            var readings = design.Rows.Where(r => r.Moment == Moment.Reading).ToList();
            Check("two readings, the first with Bro. Ade's name strap", readings.Count == 2 && readings[0].Strap?.Name == "Bro. Ade" && readings[0].Content.Key.StartsWith("reading:", StringComparison.Ordinal));
            Check("the prayer request stays out of the design", design.Rows.All(r => !r.Title.Contains("Okafor", StringComparison.Ordinal) && !r.Cue.Contains("Okafor", StringComparison.Ordinal)));
            var ai = Descendants<Button>(builder).FirstOrDefault(b => b.Content as string == "Design with AI");
            Check("with no API key Design with AI is greyed and says why", ai is { IsEnabled: false } && (ai.ToolTip as string)?.Contains("API key", StringComparison.Ordinal) == true);
            Save(builder, "sb-2-review");

            // Design with AI, against the stand-in server: only real choices are kept, and nothing private is sent.
            model.UseAssistantServer(server.Url);
            await model.SaveAssistantKeyAsync(AssistantTestKey, CancellationToken.None);
            var reading = readings[0];
            server.ThenText(JsonSerializer.Serialize(new
            {
                rows = new object[]
                {
                    new { row = reading.Number, content = reading.Content.Key, background = reading.Background.Key, motion = reading.Motion.Key, cue = "Bring the reading up as Bro. Ade reaches the lectern." },
                    new { row = design.Rows[1].Number, content = "song:invented", background = "made:Nowhere", motion = "none", cue = "Start on time." },
                },
            }));
            await builder.DesignWithAiNow();
            var sent = server.Requests.LastOrDefault(r => r.Method == "POST")?.Body ?? "";
            Check("Design with AI keeps a valid suggestion and ignores the invented ones",
                builder.Design!.Rows.First(r => r.Number == reading.Number).Cue.StartsWith("Bring the reading up", StringComparison.Ordinal)
                && builder.Design.Rows[1].Background.Key == design.Rows[1].Background.Key && builder.Status.Contains("changed", StringComparison.Ordinal));
            Check("what is sent has the programme but no prayer request", sent.Contains("Isaiah 9", StringComparison.Ordinal) && !sent.Contains("Okafor", StringComparison.Ordinal));
            model.RemoveAssistantKey();
            model.UseAssistantServer(null);

            // A late answer never overwrites a table designed again meanwhile (review b-ai-sec-3).
            model.UseAssistantServer(server.Url);
            await model.SaveAssistantKeyAsync(AssistantTestKey, CancellationToken.None);
            server.ThenText(JsonSerializer.Serialize(new { rows = new object[] { new { row = reading.Number, content = reading.Content.Key, background = reading.Background.Key, motion = reading.Motion.Key, cue = "A late answer." } } }));
            var late = builder.DesignWithAiNow();
            await builder.DesignNow();
            await late;
            Check("a late AI answer doesn't overwrite the table designed again meanwhile, and typed cues stay",
                builder.Design!.Rows.All(r => r.Cue != "A late answer.") && builder.Status.Contains("changed while", StringComparison.Ordinal)
                && builder.Design.Rows.First(r => r.Number == reading.Number).Cue.StartsWith("Bring the reading up", StringComparison.Ordinal));
            model.RemoveAssistantKey();
            model.UseAssistantServer(null);

            builder.AddLyricsNow("River of Mercy", "Verse 1\nRiver of mercy flowing down\nWashing every heart\n\nChorus\nFlow, river, flow\nCarry us home");
            await Delay(300);
            Check("lyrics given for the missing song fill its row", !builder.Design!.Missing.Any() && builder.Design.Rows.Any(r => r.Title == "River of Mercy" && r.Content.Kind == "new"));

            // Build.
            await builder.BuildNow(replace: false, renderSize: (480, 270));
            var job = builder.Built!;
            services.Add(job.Service.Id);
            Check("building is one step on the Undo menu", model.UndoScope.UndoMenuText == "Undo Build service");
            var service = model.Library.Get<Service>(job.Service.Id)!;
            Check("the service is named and dated", service.Name == "Carol Service · 27 Dec 2026" && service.ServiceDate == "2026-12-27");
            Check("it has a header for each part and a cue note on every row",
                service.Items.Count(i => i.ItemKind == ServiceItemKind.Header) >= 5
                && service.Items.Where(i => i.ItemKind != ServiceItemKind.Header).All(i => i.MxuDescription is { Length: > 0 } && i.MxuNotes?.Any(n => n.Label == "You do") == true));
            Check("the library song is in the service and the new song was made from the lyrics",
                service.Items.Any(i => i.RefId == faithful.Id) && model.Library.All<Presentation>().Any(p => p.Name == "River of Mercy" && p.Folder == MainViewModel.BuilderFolder));
            var stop = Descendants<Button>(builder).FirstOrDefault(b => b.Content as string == "Stop making videos");
            Check("while videos are being made the window has Stop making videos", job.Finished || stop is { IsVisible: true });
            Check("the videos still being made are rows that say so", service.Items.Any(i => i.Name.Contains("(making", StringComparison.Ordinal)) && job.Making.Count > 0);
            var readingItem = service.Items.FirstOrDefault(i => i.Name == reading.Title && i.ItemKind == ServiceItemKind.Presentation);
            var readingDeck = readingItem is null ? null : model.Library.Get<Presentation>(readingItem.RefId);
            var strap = model.Library.All<Overlay>().FirstOrDefault(o => o.Name == "Bro. Ade · Isaiah 9:2–7");
            Check("the reading's slides are KJV and carry Bro. Ade's name strap on the first slide",
                readingDeck is not null && strap is not null && readingDeck.Slides[0].Actions?.Any(a => a.Kind == SlideActionKind.FireOverlay && a.OverlayId == strap.Id) == true
                && TextOfSlides(readingDeck).Contains("darkness", StringComparison.Ordinal));
            Check("a stage message is ready in the Alerts bin", model.Library.All<AlertPreset>().Any(a => a.Target == AlertTarget.Confidence && a.Name.StartsWith("Stage ·", StringComparison.Ordinal)));
            Check("the cue sheet is saved, with the typed cue note, and the service ⋯ menu finds it",
                File.Exists(job.CueSheet) && File.ReadAllText(job.CueSheet).Contains(FourRules.NeverBlack, StringComparison.Ordinal)
                && File.ReadAllText(job.CueSheet).Contains("Note: Bring the reading up", StringComparison.Ordinal) && MainViewModel.CueSheetFor(service) == job.CueSheet);
            // The builder's title cards: the first slide of each card deck and of the sermon.
            var clipped = model.Library.All<Presentation>().Where(p => p.Folder == MainViewModel.BuilderFolder && p.PresentationKind != PresentationKind.Song && p.Slides.Count > 0 && p.Slides[0].ThemeSlideName is not null)
                .Select(p => (p, s: p.Slides[0]))
                .Select(x => (x.p, ids: SlideSceneBuilder.ClippedTextObjectIds(x.s, SlideSceneBuilder.Scene(x.s, model.ThemeById(x.s.ThemeId ?? x.p.ThemeId), x.p), Rendering.TextLayout.OverflowsFrame), x.s))
                .Where(x => x.ids.Count > 0)
                .Select(x => $"{x.p.Name}: {string.Join(", ", x.s.Objects.Where(o => x.ids.Contains(o.Id)).Select(o => $"{o.Name} “{o.Text}” {o.TextStyle?.FontSize}"))}").ToList();
            if (clipped.Count > 0) report.AppendLine($"NOTE  clipped title cards: {string.Join(" | ", clipped)}");
            if (model.Library.All<Presentation>().FirstOrDefault(p => p.Folder == MainViewModel.BuilderFolder && p.Name == "The Light Has Come") is { } sermonDeck)
            {
                var card = sermonDeck.Slides[0];
                await Snapshot("sb-3-sermon-card", SlideSceneBuilder.Scene(card, model.ThemeById(card.ThemeId ?? sermonDeck.ThemeId), sermonDeck));
            }
            Check("every title card's words fit their boxes (the sermon title doesn't run into its kicker)", clipped.Count == 0);
            await Delay(800);
            Save(window, "sb-3-built-service");

            // The reading's background is made (the others too, one by one); then the rest is stopped.
            var deepName = MadeBackgrounds.For(Mood.Deep, ServiceStyle.Carol).Name!;
            await Until(() => job.Making.Contains(deepName), making => !making, 240_000);
            Check("the made background reaches the reading's first slide",
                !job.Making.Contains(deepName) && model.Library.Get<Presentation>(readingDeck!.Id)!.Slides[0].Actions!.Any(a => a.Kind == SlideActionKind.FireMedia));
            model.StopServiceBuildVideos();
            await Task.WhenAny(job.Done, Task.Delay(60_000));
            var stopped = model.Library.Get<Service>(service.Id);
            Check("stopping the videos leaves the service usable, and their rows say “not made”, not “making…”",
                model.ServiceBuildJob is null && stopped is not null && !stopped.Items.Any(i => i.Name.Contains("(making", StringComparison.Ordinal))
                && (job.Making.Count == 0 || stopped.Items.Any(i => i.Name.Contains("(not made:", StringComparison.Ordinal))));

            // One press: the reading comes up with its background and the name strap.
            model.SelectedService = model.Services.FirstOrDefault(s => s.Id == service.Id);
            await Delay(300);
            model.SelectedServiceItem = model.ServiceItems.FirstOrDefault(r => r.Item.Id == readingItem!.Id);
            await Delay(300);
            model.FireNoteSlide(readingDeck!.Id, readingDeck.Slides[0].Id);
            bool Up() => strap is not null && model.IsOverlayLive(strap.Id) && model.Show.LiveMedia.ContainsKey(LayerKind.LoopingVideos);
            await WhenShown(Up, 10);
            await Delay(900);
            Check("one press puts up the reading, its background and the name strap", Up() && AudienceText().Contains("darkness", StringComparison.Ordinal));
            await Snapshot("sb-4-reading-live", model.Show.Scene());
            Save(window, "sb-4-reading-live-window");
            model.ClearAllCommand.Execute(null);

            // The same date again: replace keeps one service (same id); a made background is reused, not made twice.
            var backgrounds = model.Library.All<MediaItem>().Count(m => model.MotionRecipeOf(m) is not null);
            var decks = model.Library.All<Presentation>().Count(p => p.Folder == MainViewModel.BuilderFolder);
            var firstActions = model.Library.Get<Presentation>(readingDeck.Id)!.Slides[0].Actions?.Count ?? 0;
            await builder.BuildNow(replace: true, renderSize: (480, 270));
            var again = builder.Built!;
            Check("building the same date again can replace it: still one service, the same one",
                again.Service.Id == service.Id && model.Library.All<Service>().Count(s => s.ServiceDate == "2026-12-27" && s.Name.StartsWith("Carol Service", StringComparison.Ordinal)) == 1);
            Check("a background made before is reused, not made again", !again.Making.Contains(deepName));
            Check("building again reuses its decks and songs: no new decks, one River of Mercy, no doubled slide actions",
                model.Library.All<Presentation>().Count(p => p.Folder == MainViewModel.BuilderFolder) == decks
                && model.Library.All<Presentation>().Count(p => p.Name == "River of Mercy") == 1
                && (model.Library.Get<Presentation>(readingDeck.Id)!.Slides[0].Actions?.Count ?? 0) == firstActions);
            model.StopServiceBuildVideos();
            await Task.WhenAny(again.Done, Task.Delay(60_000));

            // A build whose videos never finished (the app closed mid-way) says so when the builder opens.
            var left = model.Library.Get<Service>(service.Id)!;
            var leftRow = left.Items.First(i => i.ItemKind != ServiceItemKind.Header);
            var leftName = leftRow.Name;
            leftRow.Name = $"{leftName} (making Made-up Video…)";
            model.Library.Save(left);
            Check("leftover “making…” rows are marked not made", model.MarkUnfinishedBuilds() == 1
                && model.Library.Get<Service>(service.Id)!.Items.Any(i => i.Name.Contains("(not made: Made-up Video", StringComparison.Ordinal)));
            Check("no background was made twice", model.Library.All<MediaItem>().Count(m => model.MotionRecipeOf(m) is not null) <= backgrounds + 1);

            builder.ShowCueSheet();
            await Delay(700);
            Save(builder, "sb-5-cue-sheet");
            var html = File.ReadAllText(again.CueSheet);
            Check("the cue sheet has the four rules, the columns, the reader and the checklist",
                FourRules.All.All(r => html.Contains(r, StringComparison.Ordinal)) && html.Contains("What the room sees", StringComparison.Ordinal)
                && html.Contains("Bro. Ade", StringComparison.Ordinal) && html.Contains("Rehearsal checklist", StringComparison.Ordinal) && !html.Contains("Okafor", StringComparison.Ordinal));

            // Settings › Service builder, with a made-up motion library folder.
            var motionFolder = Path.Combine(Path.GetTempPath(), $"MxU self-test motion {Guid.NewGuid():N}");
            Directory.CreateDirectory(Path.Combine(motionFolder, "Countdowns"));
            File.WriteAllBytes(Path.Combine(motionFolder, "Countdowns", "Made-up Glow Countdown 5 min.mp4"), [0]);
            File.WriteAllBytes(Path.Combine(motionFolder, "Calm Made-up Loop.mp4"), [0]);
            try
            {
                model.SetMotionLibraryFolder(motionFolder);
                var index = await model.MotionLibraryAsync(rescan: true, cancel: CancellationToken.None);
                Check("the motion library is read by file names", index.OfKind(MotionKind.Countdown).Count() == 1 && index.OfKind(MotionKind.Background).Count() == 1);
                var settings = new SettingsWindow(model, model.Outputs!) { Owner = window };
                windows.Add(settings);
                settings.Show();
                await Delay(600);
                settings.ServiceBuilderPanel.BringIntoView();
                await Delay(700);
                Save(settings, "sb-6-settings");
            }
            finally
            {
                model.SetMotionLibraryFolder(null);
                try { Directory.Delete(motionFolder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        finally
        {
            model.ServiceBuildJob?.Cancel();
            model.MotionJob?.Cancel();
            model.OpenerJob?.Cancel();
            foreach (var open in windows) open.Close();
            model.ClearAllCommand.Execute(null);
            model.RemoveAssistantKey();
            model.UseAssistantServer(null);
            foreach (var id in services) model.Library.Delete<Service>(id);
            model.RefreshServices();
        }
    }

    // A made-up library song to match (public-domain words would do too; this one has none).
    private Presentation BuilderSong()
    {
        if (model.Library.All<Presentation>().FirstOrDefault(p => p.Name == "O Come All Ye Faithful") is { } known) return known;
        var song = Core.Lyrics.LyricTextImporter.MakePresentation("O come, all ye faithful\nJoyful and triumphant", "O Come All Ye Faithful", id: Core.Library.LibraryStore.NewId());
        song.PresentationKind = PresentationKind.Song;
        model.Library.Save(song);
        model.RefreshLibrary();
        return song;
    }

    private static string TextOfSlides(Presentation deck) =>
        string.Join("\n", deck.Slides.SelectMany(s => s.Objects).Select(o => o.Text).OfType<string>());
}
