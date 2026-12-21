using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using MxU.Slides.Assistant;
using MxU.Slides.Assistant.Following;
using MxU.Slides.Assistant.Spotting;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Notes;
using MxU.Slides.Core.Scene;
using MxU.Slides.Core.Sermon;
using MxU.Slides.Windows.Infrastructure;

namespace MxU.Slides.Windows.ViewModels;

/// <summary>
/// Phase 22, <b>Follow the sermon</b> (Windows only). It listens with the scripture spotter's own
/// listener (the same speech worker, recognizer, sound input and channel: never a second
/// microphone stream) and does one of two things:
/// <list type="bullet">
/// <item><b>With the preacher's notes</b> (a note whose slides Make Slides built, in this service
/// or open): when a point or quote is heard (Following/PointMatcher.cs, on this PC, no AI), its
/// slide is put in <b>Next up</b> with an amber outline and "Point 2 heard · Enter shows it".
/// Enter, Space or Take shows it, exactly as a click would. With <see cref="FollowAutoShow"/> on
/// (experimental, off by default) a sure match goes up by itself, unless a video, song or
/// scripture is on the screens or a point went up by itself in the last 20 seconds.</item>
/// <item><b>Without notes</b>: points the preacher marks out loud ("my second point", "write this
/// down"…, Following/PointMarkers.cs) become draft Quote cards in a side list. <b>Use</b> makes
/// the card and puts it in Next up; nothing is shown until a person presses Use and then Enter.</item>
/// </list>
/// A heard point never replaces something the operator cued themselves. Nothing here is saved
/// except the cards a person chooses to Use (in an ordinary deck, "Sermon points · date").
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>A point from the notes and how far it has got.</summary>
    public sealed record FollowPoint(SermonPoint Point, string PresentationId, string SlideId)
    {
        public FollowState State { get; set; }
    }

    public enum FollowState { Waiting, Heard, Shown }

    /// <summary>A point the preacher marked out loud, worded for a card, waiting for Use, Edit or Dismiss.</summary>
    public sealed record SermonDraft(string Id, MarkedPoint Heard)
    {
        public required QuoteLine Line { get; set; }

        /// <summary>"As said" or "Distilled": which wording the card has now.</summary>
        public string Wording { get; set; } = "As said";
    }

    private PointMatcher? followMatcher;
    private PointMarkers? followMarkers;
    private DispatcherTimer? followClock;
    private bool followStartedListening;
    private ShowCue? heardCue;
    private DateTimeOffset heardCueAt;
    private DateTimeOffset? lastShownByItself;

    /// <summary>True while Follow the sermon is on.</summary>
    public bool FollowingSermon { get; private set; }

    /// <summary>Raised when a point is heard or shown, a draft comes or goes, or the switch changes.</summary>
    public event Action? FollowSermonChanged;

    /// <summary>Raised with the words for the amber flash ("Point 2 heard · Enter shows it").</summary>
    public event Action<string>? FollowSermonHeard;

    /// <summary>The notes' points, in order (empty without notes).</summary>
    public ObservableCollection<FollowPoint> FollowPoints { get; } = [];

    /// <summary>Points the preacher marked out loud, newest first.</summary>
    public ObservableCollection<SermonDraft> SermonDrafts { get; } = [];

    /// <summary>What Follow the sermon is doing, in a line.</summary>
    public string FollowStatus { get; private set; } = "";

    /// <summary>The name of the note being followed, or null without notes.</summary>
    public string? FollowNoteName { get; private set; }

    /// <summary>Experimental: a sure match is shown by itself (this PC's setting; off by default).</summary>
    public bool FollowAutoShow
    {
        get => Settings.FollowAutoShow;
        set
        {
            if (Settings.FollowAutoShow == value) return;
            Settings.FollowAutoShow = value;
            Settings.Save();
            FollowSermonChanged?.Invoke();
        }
    }

    /// <summary>
    /// Starts following: finds the notes' points, and starts the spotter's listener if it isn't
    /// already listening. <paramref name="testSound"/> is the self-test's stand-in for the sound card.
    /// </summary>
    public async Task StartFollowingAsync(Func<Action<float[][], int, int>, IDisposable>? testSound = null)
    {
        StopFollowing();
        scriptureBibleForFollow ??= await AssistantBible();
        FollowingSermon = true;
        var points = LoadFollowPoints();
        followMatcher = points.Count > 0 ? new PointMatcher([.. points.Select(p => p.Point)]) : null;
        followMarkers = new PointMarkers();
        FollowStatus = points.Count > 0
            ? $"Following “{FollowNoteName}”: {points.Count} point{(points.Count == 1 ? "" : "s")} from the notes"
            : "No notes with points in this service: listening for points the preacher marks out loud";
        Log.Info($"Follow the sermon on: {FollowStatus}");
        followClock = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => FollowTick(), Application.Current.Dispatcher);
        FollowSermonChanged?.Invoke();
        if (!SpotterListening)
        {
            followStartedListening = true;
            await StartSpotterAsync(testSound);
        }
    }

    /// <summary>Stops following (and the listener, if following started it). A heard point waiting in Next up is taken away.</summary>
    public void StopFollowing()
    {
        if (!FollowingSermon) return;
        FollowingSermon = false;
        followClock?.Stop();
        followClock = null;
        followMatcher = null;
        followMarkers = null;
        if (heardCue is not null && ReferenceEquals(Cued, heardCue)) Cued = null;
        heardCue = null;
        if (followStartedListening && SpotterListening) StopSpotter();
        followStartedListening = false;
        FollowStatus = "";
        Log.Info("Follow the sermon off");
        FollowSermonChanged?.Invoke();
    }

    // The notes' points and quotes: from a note whose deck is in this service (or is open), in the
    // deck's order. A Quote card's own words are its statement; any other slide's are all its text.
    private List<FollowPoint> LoadFollowPoints()
    {
        FollowPoints.Clear();
        FollowNoteName = null;
        var inService = ServiceItems.Where(r => r.Item.ItemKind == ServiceItemKind.Presentation).Select(r => r.Item.RefId).ToList();
        var note = Notes.Where(n => n.PresentationId is { } id && (inService.Contains(id) || id == CurrentPresentation?.Id))
            .OrderBy(n => n.PresentationId == CurrentPresentation?.Id ? 0 : 1).FirstOrDefault();
        if (note is null || DeckOf(note) is not { } deck || note.Body is not { } body) return [];
        var types = NoteSlideBuilder.Groups(body).ToDictionary(g => g.Id, g => SlideKinds.Parse(g.Type?.ToLowerInvariant()));
        var wanted = (note.MadePassages ?? []).Where(p => types.GetValueOrDefault(p.GroupId) is SlideKind.Points or SlideKind.Quote)
            .SelectMany(p => p.Slides.Select(s => s.SlideId)).ToHashSet(StringComparer.Ordinal);
        foreach (var slide in deck.Slides.Where(s => wanted.Contains(s.Id)))
        {
            var text = SlideWords(slide);
            if (text.Length == 0) continue;
            FollowPoints.Add(new FollowPoint(new SermonPoint(FollowPoints.Count + 1, text, slide.Id), deck.Id, slide.Id));
        }
        FollowNoteName = note.Name;
        return [.. FollowPoints];
    }

    private static string SlideWords(Slide slide)
    {
        var texts = slide.Objects.Where(o => o.ObjectKind == SlideObjectKind.Text).ToList();
        if (texts.FirstOrDefault(o => o.Name == QuoteCards.StatementName) is { } statement) return statement.Text.Replace('\n', ' ').Trim();
        return string.Join(' ', texts.Select(o => o.Text.Replace('\n', ' '))).Trim();
    }

    /// <summary>A sentence the recognizer heard (called from the spotter's listener, on the UI thread).</summary>
    internal void FollowHear(Utterance heard)
    {
        if (!FollowingSermon || heard.FromGrammar || heard.Text.Trim().Length == 0) return;
        if (followMatcher?.Hear(heard.Text, heard.At) is { } point) OnPointHeard(point);
        else if (followMatcher is null && followMarkers?.Hear(heard.Text, heard.At) is { } marked) OnPointMarked(marked);
    }

    // MARK: With notes

    private void OnPointHeard(PointHeard heard)
    {
        if (FollowPoints.FirstOrDefault(p => p.Point.Key == heard.Point.Key) is not { } point) return;
        point.State = FollowState.Heard;
        var (show, why) = AutoShow.Decide(FollowAutoShow, heard, DateTimeOffset.Now, lastShownByItself, LiveKind());
        Log.Info($"Follow the sermon: point {heard.Point.Number} heard at {heard.At.TotalSeconds:0.0} s, confidence {heard.Confidence.ToString("0.00", CultureInfo.InvariantCulture)} ({heard.Why})"
            + (show ? ", shown by itself" : why is null ? "" : $", not shown by itself: {why}"));
        if (show)
        {
            lastShownByItself = DateTimeOffset.Now;
            FireNoteSlide(point.PresentationId, point.SlideId);
            point.State = FollowState.Shown;
            FollowSermonHeard?.Invoke($"Point {heard.Point.Number} heard · shown by itself");
            FollowSermonChanged?.Invoke();
            return;
        }
        var flash = CueHeard(point.PresentationId, point.SlideId, $"Point {heard.Point.Number} heard · Enter shows it", why);
        FollowSermonHeard?.Invoke(flash);
        FollowSermonChanged?.Invoke();
    }

    /// <summary>
    /// Puts a heard slide in Next up, unless the operator has cued something of their own (then
    /// the strip says so and they choose). Returns the words for the flash.
    /// </summary>
    private string CueHeard(string presentationId, string slideId, string detail, string? waitingBecause = null)
    {
        if (Library.Get<Presentation>(presentationId) is not { } deck) return detail;
        var here = CurrentPresentation?.Id == deck.Id;
        var arrangement = here ? SelectedArrangement?.Id : null;
        var arranged = SlideSceneBuilder.ArrangedSlides(deck, arrangement);
        var index = arranged.FindIndex(s => s.Id == slideId);
        if (index < 0) return detail;
        var line = waitingBecause is null ? detail : $"{detail} (not shown by itself: {waitingBecause})";
        if (Cued is not null && !ReferenceEquals(Cued, heardCue))
        {
            Notice = $"{detail.Split(" · ")[0]}: your own cue is waiting, so it wasn't put in Next up.";
            return $"{detail.Split(" · ")[0]} · your own cue is waiting";
        }
        heardCue = new ShowCue(deck.Name, line, Core.Animation.AnimatedScene.From(SceneOf(deck, arranged[index])),
            PresentationId: deck.Id, ArrangementId: arrangement, Occurrence: index, ItemId: here ? CurrentContextItemId : null, SlideId: slideId);
        heardCueAt = DateTimeOffset.Now;
        Cued = heardCue;
        Notice = detail;
        return detail;
    }

    // What is on the screens, as auto-show's guards see it.
    private LiveNow LiveKind()
    {
        if (Show.LiveMedia.ContainsKey(LayerKind.Videos)) return LiveNow.Video;
        if (scripture?.IsLive == true) return LiveNow.Scripture;
        if (Live is { } live && Library.Get<Presentation>(live.PresentationId) is { PresentationKind: PresentationKind.Song }) return LiveNow.Song;
        return Show.Live is null ? LiveNow.Nothing : LiveNow.Slides;
    }

    // Once a second: a point that has reached the screens (by Enter, a click, anything) is marked
    // shown; a heard point left waiting for two minutes is taken out of Next up again.
    private void FollowTick()
    {
        if (!FollowingSermon) return;
        var changed = false;
        if (LiveSlideIds is { } live)
        {
            foreach (var point in FollowPoints.Where(p => p.State != FollowState.Shown && p.PresentationId == live.PresentationId && p.SlideId == live.SlideId))
            {
                point.State = FollowState.Shown;
                followMatcher?.Done(point.Point.Key);
                changed = true;
            }
        }
        if (heardCue is not null && ReferenceEquals(Cued, heardCue) && DateTimeOffset.Now - heardCueAt > TimeSpan.FromMinutes(2))
        {
            Cued = null;
            heardCue = null;
            changed = true;
        }
        if (changed) FollowSermonChanged?.Invoke();
    }

    // MARK: Without notes: drafts

    private void OnPointMarked(MarkedPoint marked)
    {
        var bible = scriptureBibleForFollow;
        var line = AsSaid.Trim(marked.Heard, bible, marked.Number is { } n ? QuoteCards.PointKicker(n) : null);
        if (line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 3) return;
        // A passage the spotter heard just now goes beneath, when the preacher didn't say one with the point.
        if (line.Reference is null && Spots.FirstOrDefault() is { } spot && DateTimeOffset.Now - spot.When < TimeSpan.FromMinutes(3))
            line = line with { Reference = spot.Display };
        SermonDrafts.Insert(0, new SermonDraft(LibraryStore.NewId(), marked) { Line = line });
        while (SermonDrafts.Count > 12) SermonDrafts.RemoveAt(SermonDrafts.Count - 1);
        Log.Info($"Follow the sermon: a point marked out loud (\"{marked.Marker}\") at {marked.At.TotalSeconds:0.0} s, offered as a draft");
        FollowSermonHeard?.Invoke($"A point marked (“{marked.Marker}”) · Use puts it in Next up");
        FollowSermonChanged?.Invoke();
    }

    // The Bible the spotter reads, for finding a reference said with a point (loaded when following starts).
    private Core.Scripture.Bible? scriptureBibleForFollow;

    /// <summary>
    /// Makes a draft's Quote card in today's "Sermon points" deck and puts it in Next up. It is
    /// shown when the operator presses Enter (or Take): never by itself.
    /// </summary>
    public void UseDraft(SermonDraft draft)
    {
        var deck = SermonPointsDeck();
        var card = new QuoteCard(draft.Line, Settings.QuoteLowerThird ? QuoteLayout.LowerThird : QuoteLayout.Full, Settings.QuoteStill, Settings.SermonPreacher);
        var slide = QuoteCards.Build(card, LibraryStore.NewId);
        deck.Slides.Add(slide);
        SavePresentation(deck);
        SermonDrafts.Remove(draft);
        heardCue = null; // Use is the operator's own choice: what it cues is theirs, and replaces what waited
        var arranged = SlideSceneBuilder.ArrangedSlides(deck, null);
        Cued = new ShowCue(deck.Name, "Sermon point · Enter shows it", Core.Animation.AnimatedScene.From(SceneOf(deck, slide)),
            PresentationId: deck.Id, Occurrence: arranged.FindIndex(s => s.Id == slide.Id), SlideId: slide.Id);
        Notice = "The point is in Next up: Enter shows it.";
        FollowSermonChanged?.Invoke();
    }

    /// <summary>Takes a draft out of the list.</summary>
    public void DismissDraft(SermonDraft draft)
    {
        SermonDrafts.Remove(draft);
        FollowSermonChanged?.Invoke();
    }

    /// <summary>The operator's own wording for a draft.</summary>
    public void EditDraft(SermonDraft draft, QuoteLine line)
    {
        draft.Line = line;
        draft.Wording = "Edited";
        FollowSermonChanged?.Invoke();
    }

    /// <summary>
    /// Distil (opt-in): asks the assistant to word this one point in the house style. Only the
    /// point's text is sent. Returns words for the operator: what it cost, or why it didn't.
    /// </summary>
    public async Task<string> DistilDraftAsync(SermonDraft draft, CancellationToken cancel)
    {
        if (AssistantUnavailable is { } off) return off;
        if (PointDistil.Request(draft.Heard.Heard, out var refused) is not { } request) return refused!;
        try
        {
            var reply = await Assistant.Ask(request, cancel);
            if (PointDistil.Read(reply.Json, draft.Heard.Heard, draft.Line.Kicker, out var why) is not { } line) return why!;
            draft.Line = line with { Reference = line.Reference ?? draft.Line.Reference };
            draft.Wording = "Distilled";
            FollowSermonChanged?.Invoke();
            return reply.CostLine;
        }
        catch (AssistantException e)
        {
            return e.Message;
        }
    }

    /// <summary>Today's "Sermon points" deck, made the first time a card is used.</summary>
    private Presentation SermonPointsDeck()
    {
        var name = $"Sermon points · {DateTime.Now.ToString("d MMM yyyy", CultureInfo.GetCultureInfo("en-GB"))}";
        if (Library.All<Presentation>().FirstOrDefault(p => p.Name == name && p.Origin?.Detail == FollowOrigin) is { } existing)
            return Core.Json.MxuJson.Clone(existing);
        return new Presentation
        {
            Id = LibraryStore.NewId(), Name = name, PresentationKind = PresentationKind.Deck, ThemeId = NotesThemeId, Slides = [],
            Origin = new PresentationOrigin { Source = PresentationOriginSource.MadeHere, Detail = FollowOrigin, CreatedAt = Now() },
        };
    }

    private const string FollowOrigin = "Follow the sermon";

    // MARK: Make Slides' Quote look

    /// <summary>
    /// Make Slides with the Quote look ticked: each point and quote becomes a Quote card (a list
    /// of points, one card per point), labelled "Point one", "Point two"… Other slides are as before.
    /// </summary>
    private static void AsQuoteCards(NoteSlideBuilder.Built built, IReadOnlyList<MarkedGroup> groups, string? preacher)
    {
        var types = groups.ToDictionary(g => g.Id, g => SlideKinds.Parse(g.Type?.ToLowerInvariant()));
        var result = new List<Slide>();
        var number = 0;
        foreach (var slide in built.Slides)
        {
            var group = built.GroupBySlideId.GetValueOrDefault(slide.Id);
            var kind = group is null ? null : types.GetValueOrDefault(group);
            if (kind is not (SlideKind.Points or SlideKind.Quote))
            {
                result.Add(slide);
                continue;
            }
            var lines = slide.Objects.Where(o => o.ObjectKind == SlideObjectKind.Text).SelectMany(o => o.Text.Split('\n'))
                .Select(l => System.Text.RegularExpressions.Regex.Replace(l, @"^\s*(?:[•\-*–]|\d+[.)])\s*", "").Trim()).Where(l => l.Length > 0).ToList();
            if (kind == SlideKind.Quote) lines = [string.Join(' ', lines)];
            var first = true;
            foreach (var text in lines.Where(l => l.Length > 0))
            {
                var kicker = kind == SlideKind.Points ? QuoteCards.PointKicker(++number) : null;
                var card = QuoteCards.Build(new QuoteCard(new QuoteLine(text, AsSaid.EmphasisOf(text), kicker), Preacher: preacher), LibraryStore.NewId);
                // The first card keeps the made slide's id, so the note still knows it as its slide.
                if (first) card.Id = slide.Id;
                else built.GroupBySlideId[card.Id] = group!;
                card.SectionId = slide.SectionId;
                card.Notes = slide.Notes;
                card.Actions = slide.Actions;
                first = false;
                result.Add(card);
            }
        }
        built.Slides = result;
    }
}
