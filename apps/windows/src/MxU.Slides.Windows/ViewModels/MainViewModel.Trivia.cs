using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using MxU.Slides.Core.Countdown;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;
using MxU.Slides.Core.Scripture;
using MxU.Slides.Core.Trivia;
using MxU.Slides.Windows.Infrastructure;
using MxU.Slides.Windows.Outputs;
using MxU.Slides.Windows.Rendering;

namespace MxU.Slides.Windows.ViewModels;

/// <summary>
/// The Bible trivia countdown (Phase 29, Windows only): questions, a full-screen last minute, a
/// welcome, and (if chosen) the church's opener at zero. What is shown is worked out from the
/// seconds left (<see cref="TriviaPlan"/>); this file reads the clock and puts the cards up.
/// The operator always wins: a slide, a Clear or Stop takes it off, and it stays off.
/// </summary>
public sealed partial class MainViewModel
{
    private DispatcherTimer? triviaTimer;
    private DateTimeOffset? triviaDeadline;
    private IReadOnlyList<TriviaQuestion> triviaQuestions = [];
    private string triviaShown = "", triviaWords = "", triviaClock = "";

    /// <summary>The PC's clock; the self-test hands in its own.</summary>
    internal Func<DateTimeOffset> TriviaNow { get; set; } = () => DateTimeOffset.Now;

    public event Action? TriviaChanged;

    public TriviaSettings TriviaChoices => Settings.Trivia ?? new TriviaSettings();

    public CountdownState TriviaState { get; private set; }
    public bool TriviaPractising { get; private set; }
    public TriviaMoment TriviaMoment { get; private set; }
    public TriviaPlan TriviaPlan => new(TriviaChoices.Minutes);

    internal bool TriviaNeedsAwake => TriviaPractising || TriviaState is CountdownState.Ready or CountdownState.Running;

    /// <summary>The next time the clock says the service's time: today, or tomorrow once it has passed.</summary>
    public DateTimeOffset NextTriviaService
    {
        get
        {
            var now = TriviaNow().LocalDateTime;
            var at = now.Date + TriviaChoices.ServiceAt;
            return new DateTimeOffset(at > now ? at : at.AddDays(1));
        }
    }

    /// <summary>Carries on with one that was ready or running when the app closed.</summary>
    internal void InitializeTrivia()
    {
        if (TriviaChoices.Deadline is not { } deadline) return;
        if (deadline <= TriviaNow()) SaveTrivia(TriviaChoices with { Deadline = null });
        else StartTrivia(deadline, practice: false);
    }

    private void SaveTrivia(TriviaSettings choices)
    {
        Settings.Trivia = choices;
        Settings.Save();
    }

    /// <summary>Changes a choice. One that is waiting goes on waiting, for the new time; one on the screens is redrawn.</summary>
    public void SetTrivia(TriviaSettings choices)
    {
        var moved = choices.ServiceAt != TriviaChoices.ServiceAt || choices.Minutes != TriviaChoices.Minutes;
        SaveTrivia(choices);
        if (TriviaState == CountdownState.Ready && !TriviaPractising && moved) ArmTrivia();
        else TriviaChanged?.Invoke();
    }

    /// <summary>Waits for the service time and starts by itself (at once, part-way, when it should be running already).</summary>
    public void ArmTrivia() => BeginTrivia(NextTriviaService);

    /// <summary>Starts now: the whole length from this moment.</summary>
    public void StartTriviaNow() => BeginTrivia(TriviaNow().AddSeconds(TriviaPlan.Length));

    private void BeginTrivia(DateTimeOffset deadline)
    {
        SaveTrivia(TriviaChoices with { Deadline = deadline });
        Log.Info($"Trivia: ready for {deadline:O}");
        StartTrivia(deadline, practice: false);
    }

    /// <summary>Shows a part of it with a PRACTICE label; what is saved doesn't change.</summary>
    public void PractiseTrivia(double secondsLeft)
    {
        if (TriviaState == CountdownState.Running && !TriviaPractising) Problem = "The trivia countdown is running. Practice has to wait.";
        else StartTrivia(TriviaNow().AddSeconds(secondsLeft), practice: true);
    }

    private void StartTrivia(DateTimeOffset deadline, bool practice)
    {
        TakeTriviaDown();
        TriviaPractising = practice;
        triviaDeadline = deadline;
        triviaQuestions = [];
        TriviaState = CountdownState.Ready;
        triviaTimer ??= NewTriviaTimer();
        triviaTimer.Start();
        TickTrivia();
        Outputs?.RefreshKeepAwake();
    }

    private DispatcherTimer NewTriviaTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) => TickTrivia();
        return timer;
    }

    [RelayCommand]
    public void StopTrivia()
    {
        Log.Info("Trivia: stopped by the operator");
        FinishTrivia(TriviaState == CountdownState.Running && !TriviaPractising ? CountdownState.TakenOff : CountdownState.Off, takeDown: true);
    }

    /// <summary>Puts the bar away; the welcome stays up until something else is shown.</summary>
    public void DismissTrivia() => FinishTrivia(CountdownState.Off, takeDown: false);

    /// <summary>After Stop or a Clear: back on, at the right place, if there is still time.</summary>
    public void PutTriviaBack()
    {
        if (triviaDeadline is { } deadline && deadline > TriviaNow()) BeginTrivia(deadline);
    }

    public bool TriviaCanGoBack => TriviaState == CountdownState.TakenOff && triviaDeadline > TriviaNow();

    private void FinishTrivia(CountdownState then, bool takeDown)
    {
        triviaTimer?.Stop();
        if (takeDown) TakeTriviaDown();
        var practice = TriviaPractising;
        TriviaPractising = false;
        TriviaState = then;
        triviaShown = triviaClock = triviaWords = "";
        // A real one that was waiting while someone practised carries on waiting.
        if (practice && TriviaChoices.Deadline is { } waiting && waiting > TriviaNow())
        {
            StartTrivia(waiting, practice: false);
            return;
        }
        if (!practice && TriviaChoices.Deadline is not null) SaveTrivia(TriviaChoices with { Deadline = null });
        Outputs?.RefreshKeepAwake();
        TriviaChanged?.Invoke();
    }

    private void TakeTriviaDown()
    {
        var ours = Show.LiveOverlays.Where(o => o.Id.StartsWith(TriviaCards.Prefix, StringComparison.Ordinal)).Select(o => o.Id).ToList();
        foreach (var id in ours) Show.DismissOverlay(id);
        triviaShown = triviaClock = "";
        if (ours.Count == 0) return;
        if (Show.Live is null) (LiveTitle, LiveDetail) = (Show.IsEmpty ? "Nothing live" : "Media only", "");
        RenderOutputs(DefaultTransition());
        MarkLiveTiles();
    }

    private bool TriviaIsUp(string id) => Show.LiveOverlays.Any(o => o.Id == id);

    private void TickTrivia()
    {
        if (triviaDeadline is not { } deadline) return;
        var now = TriviaNow();
        if (TriviaPractising && TriviaChoices.Deadline is { } real && TriviaPlan.At((real - now).TotalSeconds).Phase != TriviaPhase.Waiting)
        {
            FinishTrivia(CountdownState.Off, takeDown: true); // the real one has come due: practice gives way
            return;
        }
        // The operator has moved on: a slide is up, or the cards were cleared.
        if (triviaShown.Length > 0 && (Show.Live is not null && Show.SlideDismissAt is null || !TriviaIsUp(TriviaCards.BackId)))
        {
            Log.Info("Trivia: something else was put up or it was cleared, so it lets go");
            FinishTrivia(TriviaPractising || TriviaState == CountdownState.Over ? CountdownState.Off : CountdownState.TakenOff, takeDown: true);
            return;
        }
        var moment = TriviaMoment = TriviaPlan.At((deadline - now).TotalSeconds);
        if (moment.Phase != TriviaPhase.Waiting && !DrawTrivia(moment)) return;
        var state = moment.Phase switch
        {
            TriviaPhase.Waiting => CountdownState.Ready,
            TriviaPhase.Welcome => CountdownState.Over,
            _ => CountdownState.Running,
        };
        if (state == CountdownState.Over && !TriviaPractising && TriviaChoices.Deadline is not null) SaveTrivia(TriviaChoices with { Deadline = null });
        TriviaState = state;
        var words = state + TriviaStatus();
        if (words == triviaWords) return;
        triviaWords = words;
        TriviaChanged?.Invoke();
    }

    /// <summary>Puts up what this moment needs and takes down what it doesn't. False once the opener has taken over.</summary>
    private bool DrawTrivia(TriviaMoment moment)
    {
        var choices = TriviaChoices;
        var look = TriviaLook.Find(choices.Look);
        var first = triviaShown.Length == 0;
        if (first) BringTriviaUp(look);
        var part = moment.Phase == TriviaPhase.Questions ? TriviaCards.QuestionId(moment.Question) : moment.Phase.ToString();
        if (moment.Phase == TriviaPhase.Welcome && part != triviaShown && PlayTriviaOpener()) return false;
        var clock = CountdownText.Clock(moment.SecondsLeft);
        if (part == triviaShown && clock == triviaClock) return true;
        var newPart = part != triviaShown;
        var arrived = triviaShown;
        (triviaShown, triviaClock) = (part, clock);
        if (moment.Phase == TriviaPhase.Questions)
        {
            if (newPart)
            {
                if (arrived.StartsWith(TriviaCards.Prefix, StringComparison.Ordinal)) Show.DismissOverlay(arrived);
                Show.Fire(TriviaCards.Question(look, TriviaPlan, moment.Question, triviaQuestions[moment.Question]), ShowState.HostClock() - moment.IntoQuestion);
            }
            PutUp(TriviaCards.Clock(look, moment.SecondsLeft, choices.Church));
        }
        else
        {
            if (arrived.StartsWith(TriviaCards.Prefix, StringComparison.Ordinal)) Show.DismissOverlay(arrived);
            if (TriviaIsUp(TriviaCards.ClockId)) Show.DismissOverlay(TriviaCards.ClockId);
            PutUp(TriviaCards.Final(look, moment.SecondsLeft, choices.Church, choices.Welcome));
        }
        // A change of part dissolves; a second going by only redraws the digits.
        if (newPart && (first || moment.Phase != TriviaPhase.Questions)) RenderOutputs(new SceneTransition(TransitionStyle.Dissolve, 0.6));
        else RenderOutputs(SceneTransition.Cut, refreshOnly: !newPart);
        return true;

        void PutUp(Overlay card)
        {
            if (TriviaIsUp(card.Id)) Show.OverlayEdited(card);
            else Show.Fire(card);
        }
    }

    private void BringTriviaUp(TriviaLook look)
    {
        Log.Info($"Trivia: begins{(TriviaPractising ? " (practice)" : "")}");
        SettlePending();
        timeline?.Stop();
        AutoAdvance.CancelMedia();
        if (Show.Live is not null) ClearSlideCommand.Execute(null);
        if (Show.LiveOverlays.Count > 0) ClearOverlaysCommand.Execute(null);
        var plan = TriviaPlan;
        var own = OwnTrivia(TriviaChoices.Own).Questions;
        triviaQuestions = TriviaQuestions.Pick(own, TriviaChoices.NextQuestion, plan.Questions);
        Show.Fire(TriviaCards.Back(look, Library.Get<MediaItem>(TriviaChoices.BackgroundId)?.Id));
        if (TriviaPractising) Show.Fire(TriviaCards.Practice());
        LiveTitle = "Bible trivia";
        LiveDetail = TriviaPractising ? "Practice" : "Countdown to the service";
    }

    /// <summary>The church's own questions, with each verse looked up in the KJV built into the app.</summary>
    internal static (IReadOnlyList<TriviaQuestion> Questions, IReadOnlyList<string> Problems) OwnTrivia(string text) => TriviaQuestions.Read(text, reference =>
        PassageReference.Parse(reference) is { Spans: [var span, ..] }
            ? BibleCatalog.BuiltIn.Load("kjv")[new VerseRef(span.Book, span.FirstChapter, span.FirstVerse ?? 1)]
            : null);

    /// <summary>At zero: the chosen opener takes the screens from the cards. False when there is none (the welcome shows).</summary>
    private bool PlayTriviaOpener()
    {
        NoteTriviaUsed();
        if (Library.Get<MediaItem>(TriviaChoices.ThenPlayId) is not { MediaKind: MediaKind.Video } film
            || Library.BlobPath(film) is not { } path || !System.IO.File.Exists(path)) return false;
        Log.Info("Trivia: zero, the opener plays");
        foreach (var id in Show.LiveOverlays.Where(o => o.Id.StartsWith(TriviaCards.Prefix, StringComparison.Ordinal)).Select(o => o.Id).ToList()) Show.DismissOverlay(id);
        Show.Fire(new CueMedia { MediaId = film.Id, Layer = CueMediaLayer.Videos, Classification = MediaClassification.Foreground, Loops = false }, LayerKind.Videos);
        (LiveTitle, LiveDetail) = (film.Name, "Opener");
        RenderOutputs(new SceneTransition(TransitionStyle.Dissolve, 0.6));
        MarkLiveTiles();
        FinishTrivia(CountdownState.Off, takeDown: false);
        return true;
    }

    /// <summary>A real run that got to the end moves the built-in questions on, so next week's are new.</summary>
    private void NoteTriviaUsed()
    {
        if (TriviaPractising) return;
        var own = Math.Min(OwnTrivia(TriviaChoices.Own).Questions.Count, TriviaPlan.Questions);
        SaveTrivia(TriviaChoices with { NextQuestion = (TriviaChoices.NextQuestion + TriviaPlan.Questions - own) % TriviaQuestions.BuiltIn.Count });
    }

    public string TriviaStatus()
    {
        var dark = Outputs is { } outputs && !outputs.IsShowing(OutputRole.Audience) ? " The church screen is OFF: turn it on." : "";
        var moment = TriviaMoment;
        return TriviaState switch
        {
            CountdownState.Ready when triviaDeadline is { } at =>
                $"It starts by itself at {at.AddSeconds(-TriviaPlan.Length).LocalDateTime:h:mm tt}, in {CountdownText.Wait(moment.UntilStart)}. Keep this app open.{dark}",
            CountdownState.Running when moment.Phase == TriviaPhase.Questions => $"{CountdownText.Clock(moment.SecondsLeft)} to go. Question {moment.Question + 1} of {TriviaPlan.Questions}.{dark}",
            CountdownState.Running => $"{CountdownText.Clock(moment.SecondsLeft)} to go: the last minute.{dark}",
            CountdownState.Over => "It has finished. The welcome stays up until you show something else.",
            CountdownState.TakenOff => "It is off the screens and won't come back by itself.",
            _ => "",
        };
    }

    [RelayCommand]
    private void OpenTrivia()
    {
        if (System.Windows.Application.Current?.MainWindow is { } owner) Views.TriviaWindow.Open(owner, this);
    }
}
