using System.Diagnostics;
using System.Globalization;
using System.Speech.Synthesis;
using System.Windows;
using System.Windows.Input;
using MxU.Slides.Assistant.Spotting;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;
using MxU.Slides.Core.Sermon;
using MxU.Slides.Windows.ViewModels;
using MxU.Slides.Windows.Views;
using MxU.Slides.Windows.Views.Assistant;
using MxU.Slides.Windows.Views.Notes;

namespace MxU.Slides.Windows.Infrastructure;

/// <summary>
/// Phase 22, Follow the sermon, through the real windows (pictures fs-…):
/// <list type="number">
/// <item>The Quote look: full screen and lower third, with a short, a long and a Yoruba line, over
/// black and over a busy motion-background picture, and part of the way through its motion.</item>
/// <item>A made-up five-point note → Make Slides with "Points and quotes as Quote cards" → a
/// sermon read by Windows' voice is played into the real speech worker (Whisper when this PC has
/// the model, else Windows' recognizer) → each point flashes and waits in Next up → Enter shows it.
/// The delay from each point being spoken to its flash is measured.</item>
/// <item>With no notes: a point marked out loud becomes a draft; nothing is shown until Use and Enter.</item>
/// </list>
/// All words are made up.
/// </summary>
public sealed partial class SelfTest
{
    private const string FollowNote =
        "Five things for the road\n"
        + "1. Grace qualifies you; obedience positions you.\n"
        + "2. Your altar determines your capacity.\n"
        + "3. Delay is not denial when God is the author.\n"
        + "4. What you honour, you attract.\n"
        + "5. Encounter always comes before assignment.";

    private async Task FollowSermonCheck()
    {
        var windows = new List<Window>();
        var scratch = Path.Combine(Path.GetTempPath(), $"MxU self-test follow {Guid.NewGuid():N}");
        Directory.CreateDirectory(scratch);
        var (engineBefore, modelBefore, quoteBefore, preacherBefore, previewBefore) =
            (model.Settings.SpeechEngine, model.Settings.WhisperModelPath, model.Settings.MakeSlidesQuoteLook, model.Settings.SermonPreacher, model.PreviewFirst);
        try
        {
            model.ClearAllCommand.Execute(null);
            model.PreviewFirst = false;
            model.Settings.SermonPreacher = "Pastor Ade Bello";
            await QuoteLookPictures();
            await FollowWithNotes(scratch, windows);
            await FollowWithoutNotes(windows);
        }
        finally
        {
            model.StopFollowing();
            model.StopSpotter();
            foreach (var open in windows) open.Close();
            model.Settings.SpeechEngine = engineBefore;
            model.SetWhisperModel(modelBefore);
            model.Settings.MakeSlidesQuoteLook = quoteBefore;
            model.Settings.SermonPreacher = preacherBefore;
            model.PreviewFirst = previewBefore;
            model.Settings.Save();
            model.Cued = null;
            model.ClearAllCommand.Execute(null);
            try { Directory.Delete(scratch, recursive: true); }
            catch (IOException) { }
        }
    }

    // MARK: The Quote look

    private async Task QuoteLookPictures()
    {
        var (worship, _) = await LooksBackdrops();
        var lines = new (string Name, QuoteLine Line)[]
        {
            ("short", new QuoteLine("Grace qualifies you; obedience positions you.", "obedience", "Point one", "Romans 5:2")),
            ("long", new QuoteLine("The enemy will always attack the place where your next level is hidden.", "hidden", "Point two")),
            ("yoruba", new QuoteLine("Ọlọ́run kì í pẹ́, ìfẹ́ Rẹ̀ kò ní ṣàì dé.", "ìfẹ́", "Ọ̀rọ̀ ìyànjú", "Habakkuk 2:3")),
        };
        var deck = new Presentation { Id = "selftest-quote-look", Name = "Quote look", PresentationKind = PresentationKind.Deck, Slides = [] };
        foreach (var layout in new[] { QuoteLayout.Full, QuoteLayout.LowerThird })
            foreach (var (name, line) in lines)
                deck.Slides.Add(QuoteCards.Build(new QuoteCard(line, layout, Preacher: "Pastor Ade Bello"), Core.Library.LibraryStore.NewId));
        model.SavePresentation(deck);
        var i = 0;
        foreach (var layout in new[] { "full", "lower" })
        {
            foreach (var (name, line) in lines)
            {
                var slide = deck.Slides[i++];
                var scene = model.SceneOf(deck, slide);
                var text = TextOf(scene);
                if (name == "yoruba")
                    Check($"Quote card ({layout}): the Yoruba line reaches the screen letter for letter, in a font that has every letter",
                        text.Contains("ìfẹ́", StringComparison.Ordinal) && slide.Objects.Single(o => o.Name == QuoteCards.StatementName).TextStyle!.FontName == QuoteCards.YorubaSafeFont);
                else
                    Check($"Quote card ({layout}, {name}): the statement, the label and the line beneath are drawn",
                        text.Contains(line.Text.Split(' ')[0], StringComparison.Ordinal) && text.Contains("Ade Bello", StringComparison.Ordinal));
                await Snapshot($"fs-1-quote-{layout}-{name}-black", scene);
                await Snapshot($"fs-1-quote-{layout}-{name}-background", Over(model.SceneOf(deck, slide), worship));
            }
        }
        // The motion, part of the way through: the first phrase rising, both phrases, then the gold word in focus.
        model.FireNoteSlide(deck.Id, deck.Slides[0].Id);
        await Delay(300);
        foreach (var t in new[] { 0.45, 0.95, 1.30, 2.50 })
            await SnapshotAt($"fs-2-quote-motion-{t.ToString("0.00", CultureInfo.InvariantCulture)}s", model.ProgramAnimatedScene(), t);
        model.ClearAllCommand.Execute(null);
        model.Library.Delete<Presentation>(deck.Id);
    }

    // MARK: With notes

    private async Task FollowWithNotes(string scratch, List<Window> windows)
    {
        var note = model.PasteNote(FollowNote);
        model.Settings.MakeSlidesQuoteLook = true;
        var make = MakeSlidesWindow.Open(window, model, note);
        windows.Add(make);
        await Delay(900);
        foreach (var options in Descendants<System.Windows.Controls.Expander>(make)) options.IsExpanded = true;
        await Delay(400);
        Check("Make Slides offers “Points and quotes as Quote cards” (ticked here)",
            Descendants<System.Windows.Controls.CheckBox>(make).Any(c => c.Content as string == "Points and quotes as Quote cards" && c.IsChecked == true));
        Save(make, "fs-3-make-slides-quote-look");
        make.MakeNow();
        note = model.Library.Get<NoteDocument>(note.Id)!;
        var deck = model.DeckOf(note);
        var cards = deck?.Slides.Where(s => s.Objects.Any(o => o.Name == QuoteCards.StatementName)).ToList() ?? [];
        Check("Make Slides made a Quote card for each of the five points, labelled Point one to Point five",
            cards.Count == 5 && cards.Select(c => c.Objects.Single(o => o.Name == QuoteCards.KickerName).Text).SequenceEqual(Enumerable.Range(1, 5).Select(QuoteCards.PointKicker)));
        if (deck is null || cards.Count == 0) return;

        var real = WhisperModelOnThisPc();
        if (real is not null) model.SetWhisperModel(real);
        model.Settings.SpeechEngine = real is null ? null : "whisper";
        var wav = Path.Combine(scratch, "five points.wav");
        var said = await Task.Run(() => SpeakFivePoints(wav));
        if (said is null)
        {
            Skip("Following a spoken sermon", "Windows has no text-to-speech voice to make the test sermon with");
            return;
        }

        var panel = BibleWindow.Open(window, model);
        windows.Add(panel);
        await Delay(600);
        var strip = Descendants<FollowSermonStrip>(panel).First();
        var sound = await File.ReadAllBytesAsync(wav);
        var playing = new Stopwatch();
        await model.StartFollowingAsync(feed =>
        {
            playing.Start();
            return new WavAtSpeakingSpeed(sound, feed);
        });
        Check("Follow the sermon found the note's five points and listens with the spotter's own listener",
            model.FollowingSermon && model.FollowPoints.Count == 5 && model.SpotterListening && strip.IsVisible);

        // Each point: wait for its flash, look, press Enter in the main window, check it's live.
        var delays = new List<(int Point, double Seconds)>();
        var shown = new List<int>();
        var falseFlags = 0;
        var seconds = (sound.Length - 44) / 32000.0;
        while (playing.Elapsed.TotalSeconds < seconds + 25 && shown.Count < 5)
        {
            var heard = await Until(() => model.FollowPoints.FirstOrDefault(p => p.State == MainViewModel.FollowState.Heard), p => p is not null, 1000);
            if (heard is null) continue;
            var at = playing.Elapsed.TotalSeconds;
            var number = heard.Point.Number;
            delays.Add((number, at - said[number].TotalSeconds));
            if (at < said[number].TotalSeconds) falseFlags++;
            var cued = model.Cued;
            if (shown.Count == 0)
            {
                Check("a heard point flashes amber with “Point 1 heard · Enter shows it” and waits in Next up, not on the screens",
                    strip.Flashed.StartsWith($"Point {number} heard · Enter shows it", StringComparison.Ordinal) && cued?.SlideId == heard.SlideId
                    && model.LiveSlideIds?.SlideId != heard.SlideId);
                Save(panel, "fs-4-point-heard-flash");
                Save(window, "fs-5-point-waiting-in-next-up");
            }
            Press(Key.Enter); // the operator's Enter
            await Until(() => model.LiveSlideIds?.SlideId, id => id == heard.SlideId, 3000);
            if (model.LiveSlideIds?.SlideId == heard.SlideId) shown.Add(number);
            await Until(() => heard.State, s => s == MainViewModel.FollowState.Shown, 2500);
            if (shown.Count == 1)
            {
                await Delay(1800);
                await SnapshotAt("fs-6-point-shown-quote-look", model.ProgramAnimatedScene(), 2.5);
            }
        }
        var line = string.Join(", ", delays.Select(d => $"point {d.Point} {d.Seconds.ToString("0.0", CultureInfo.InvariantCulture)} s"));
        report.AppendLine($"INFO  Follow the sermon ({model.SpotterEngine}): from each point spoken to its flash: {line}; flagged before it was spoken: {falseFlags}");
        Check($"every point was heard and shown with Enter, in order ({line})", shown.SequenceEqual([1, 2, 3, 4, 5]));
        Check("no point flashed before it was spoken, and each within 15 s of it", falseFlags == 0 && delays.All(d => d.Seconds is > -1 and < 15));
        Save(panel, "fs-7-all-points-shown");
        model.StopFollowing();
        Check("switching Follow off stops the listener it started", !model.FollowingSermon && !model.SpotterListening);
        panel.Close();
    }

    // A made-up five-point sermon in Windows' voice; when each point begins, by bookmark.
    private static Dictionary<int, TimeSpan>? SpeakFivePoints(string wav)
    {
        using var voice = new SpeechSynthesizer();
        if (voice.GetInstalledVoices().Count == 0) return null;
        var said = new Dictionary<int, TimeSpan>();
        voice.Rate = -1;
        voice.SetOutputToWaveFile(wav, SpeechWorker.Format);
        voice.BookmarkReached += (_, e) => said[int.Parse(e.Bookmark, CultureInfo.InvariantCulture)] = e.AudioPosition;
        var prompt = new PromptBuilder();
        prompt.AppendText("Good morning church. It is good to be in the house of God today. Let us look at five things this morning. ");
        prompt.AppendBookmark("1");
        prompt.AppendText("Here is the first one. Grace qualifies you, and obedience positions you. ");
        prompt.AppendText("Many of us wait to feel ready before we move. ");
        prompt.AppendBookmark("2");
        prompt.AppendText("Number two. Your altar determines your capacity. ");
        prompt.AppendText("What you build in private will carry you in public. ");
        prompt.AppendBookmark("3");
        prompt.AppendText("Thirdly, delay is not denial when God is the author. ");
        prompt.AppendText("Some of you have been waiting a long time. ");
        prompt.AppendBookmark("4");
        prompt.AppendText("Fourth point. What you honour, you attract. ");
        prompt.AppendText("Treat what matters with respect. ");
        prompt.AppendBookmark("5");
        prompt.AppendText("And finally, encounter always comes before assignment. Let us pray.");
        voice.Speak(prompt);
        return said;
    }

    // MARK: Without notes

    private async Task FollowWithoutNotes(List<Window> windows)
    {
        // A deck with no notes behind it, and no service: nothing to follow but what the preacher marks.
        model.SelectedServiceItem = null;
        var plain = new Presentation { Id = "selftest-follow-plain", Name = "No notes", PresentationKind = PresentationKind.Deck, Slides = [new Slide { Id = "plain-1", Name = "", Objects = [] }] };
        model.SavePresentation(plain);
        model.Open(plain, null, null);
        var panel = BibleWindow.Open(window, model);
        windows.Add(panel);
        await Delay(500);
        var strip = Descendants<FollowSermonStrip>(panel).First();
        await model.StartFollowingAsync(_ => new Silence());
        await Delay(300);
        var live = model.Show.Live;
        model.FollowHear(new Utterance("Good morning everyone, can you hear me at the back?", TimeSpan.FromSeconds(2), 0.9, false));
        model.FollowHear(new Utterance("Write this down.", TimeSpan.FromSeconds(10), 0.9, false));
        model.FollowHear(new Utterance("You know church, your altar will determine your capacity in this season, amen?", TimeSpan.FromSeconds(13), 0.9, false));
        await Delay(400);
        var draft = model.SermonDrafts.FirstOrDefault();
        Check("with no notes, a point marked out loud becomes one draft card worded as said (everyday talk is not offered)",
            model.FollowPoints.Count == 0 && model.SermonDrafts.Count == 1 && draft?.Line.Text == "Your altar will determine your capacity in this season."
            && draft.Line.Emphasis == "capacity");
        Check("a draft shows nothing by itself: the screens and Next up are as they were", ReferenceEquals(model.Show.Live, live) && model.Cued is null);
        Save(panel, "fs-8-draft-from-a-marked-point");
        if (draft is null) return;
        strip.DraftButtons[draft.Id].Use.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        await Delay(300);
        Check("Use makes the Quote card in today's Sermon points deck and puts it in Next up, still not on the screens",
            model.Cued is { Detail: "Sermon point · Enter shows it" } cue && model.Library.Get<Presentation>(cue.PresentationId!)?.Name.StartsWith("Sermon points · ", StringComparison.Ordinal) == true
            && ReferenceEquals(model.Show.Live, live));
        Press(Key.Enter);
        await Delay(2200);
        Check("Enter shows the card", model.Show.Live?.Slide?.Objects.Any(o => o.Name == QuoteCards.StatementName) == true);
        await SnapshotAt("fs-9-draft-used-and-shown", model.ProgramAnimatedScene(), 2.5);
        model.StopFollowing();
        model.Library.Delete<Presentation>(plain.Id);
    }

    private sealed class Silence : IDisposable
    {
        public void Dispose() { }
    }
}
