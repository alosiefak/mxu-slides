using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using MxU.Slides.Core.Countdown;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;
using MxU.Slides.Windows.Infrastructure;
using MxU.Slides.Windows.Outputs;
using MxU.Slides.Windows.Rendering;

namespace MxU.Slides.Windows.ViewModels;

/// <summary>What the countdown is doing, for the bar across the top and its window.</summary>
public enum CountdownState { Off, Ready, Running, Over, TakenOff }

/// <summary>
/// The midnight countdown (Phase 28, Windows only): a film that must reach zero at an exact time.
/// "Get ready" saves the plan; from then on the film starts by itself, joins at the right place if
/// the app was opened late, and is kept on the PC's clock. The rules are Core's
/// (<see cref="CountdownPlan"/>, <see cref="CountdownRun"/>); this file reads the clocks and the
/// player, and carries out what they say.
/// <para>
/// The operator always wins: Stop, a Clear, or putting a slide or another video up takes the
/// countdown off, and it doesn't come back until someone presses Put it back. Practice runs the
/// same code against a pretend deadline and never touches the saved plan.
/// </para>
/// </summary>
public sealed partial class MainViewModel
{
    private DispatcherTimer? countdownTimer;
    private CountdownRun? countdownRun;
    private bool countdownFilmUp, countdownCardUp;
    private double countdownRetryAt;
    private string countdownWords = "";
    private DateTimeOffset countdownAwakeCheck;

    /// <summary>The PC's clock; the self-test hands in its own.</summary>
    internal Func<DateTimeOffset> CountdownNow { get; set; } = () => DateTimeOffset.Now;

    /// <summary>Raised when the state or the words on the bar change.</summary>
    public event Action? CountdownChanged;

    public CountdownPlan MidnightPlan => Settings.Countdown ?? new CountdownPlan();

    public CountdownState CountdownState { get; private set; }

    /// <summary>A practice is on the screens: the saved plan is untouched.</summary>
    public bool CountdownPractising { get; private set; }

    /// <summary>The last reading while running, for the window, the bar and the self-test.</summary>
    public CountdownMoment CountdownMoment { get; private set; }

    /// <summary>The app is showing the time itself because the film is missing or stuck.</summary>
    public bool CountdownCovering => countdownCardUp;

    public MediaItem? CountdownFilm => Library.Get<MediaItem>(MidnightPlan.MediaId) is { MediaKind: MediaKind.Video } film ? film : null;

    /// <summary>Picks up a countdown that was ready when the app closed. Called once the screens are up, so a late start shows at once.</summary>
    internal void InitializeCountdown()
    {
        if (Outputs is { } outputs) outputs.AlsoAwake = () => CountdownNeedsAwake || TriviaNeedsAwake;
        if (!MidnightPlan.Armed) return;
        // Opened after it was all over (the next morning): there is nothing left to do.
        if (MidnightPlan.At(CountdownNow(), CountdownFilm?.DurationSeconds).Phase == CountdownPhase.Finished) SaveCountdown(MidnightPlan with { Armed = false });
        else StartCountdown(MidnightPlan.Deadline, practice: false);
    }

    private void SaveCountdown(CountdownPlan plan)
    {
        Settings.Countdown = plan;
        Settings.Save();
    }

    /// <summary>Changes the film, the time or the zero point. A countdown that was waiting goes on waiting, for the new time.</summary>
    public void SetCountdown(CountdownPlan plan)
    {
        SaveCountdown(plan with { Armed = plan.Armed && CountdownProblem(plan) is null });
        if (CountdownPractising) return;
        if (MidnightPlan.Armed) StartCountdown(MidnightPlan.Deadline, practice: false);
        else if (CountdownState != CountdownState.Off) EndCountdown(CountdownState.Off);
        else CountdownChanged?.Invoke();
    }

    /// <summary>What stops this plan from being got ready, in plain words; null when it can go.</summary>
    public string? CountdownProblem(CountdownPlan plan)
    {
        if (Library.Get<MediaItem>(plan.MediaId) is not { MediaKind: MediaKind.Video } film) return "Choose the countdown film first.";
        if (film.PlayRate is { } rate && Math.Abs(rate - 1) > 0.001) return "This film's speed was changed in the media editor. Set it back to 1× so its seconds are real seconds.";
        if (film.InPoint is > 0 || film.OutPoint is not null) return "This film has been trimmed in the media editor. Take the trim off so the countdown is whole.";
        if (plan.ZeroAt < 1 || film.DurationSeconds is { } length && plan.ZeroAt > length + 0.1) return "The film is shorter than the time you gave for reaching zero.";
        return plan.At(CountdownNow(), film.DurationSeconds).SecondsLeft <= 0 ? "That time has already passed. Choose a later one." : null;
    }

    /// <summary>"Get ready for midnight": saves the plan and waits (or joins, if it should be running already).</summary>
    public bool ArmCountdown()
    {
        if (CountdownProblem(MidnightPlan) is { } problem)
        {
            Problem = problem;
            return false;
        }
        SaveCountdown(MidnightPlan with { Armed = true });
        Log.Info($"Countdown: ready for {MidnightPlan.Deadline:O}");
        StartCountdown(MidnightPlan.Deadline, practice: false);
        return true;
    }

    /// <summary>Practises the last <paramref name="secondsLeft"/> seconds on the screens, labelled as practice.</summary>
    public bool PractiseCountdown(double secondsLeft)
    {
        if (CountdownFilm is null)
        {
            Problem = "Choose the countdown film first.";
            return false;
        }
        if (CountdownState == CountdownState.Running && !CountdownPractising)
        {
            Problem = "The real countdown is running. Practice has to wait.";
            return false;
        }
        Log.Info($"Countdown: practice from {secondsLeft:0} s left");
        StartCountdown(CountdownNow().AddSeconds(secondsLeft), practice: true);
        return true;
    }

    /// <summary>Stop: takes the countdown off the screens and stops waiting. Stopping a practice goes back to waiting for the real one.</summary>
    [RelayCommand]
    public void StopCountdown()
    {
        Log.Info("Countdown: stopped by the operator");
        if (CountdownPractising) EndPractice();
        else LetGoOfCountdown(CountdownState is CountdownState.Running ? CountdownState.TakenOff : CountdownState.Off);
    }

    /// <summary>Puts away the bar left after the countdown was taken off or ended.</summary>
    public void DismissCountdown() => LetGoOfCountdown(CountdownState.Off, takeDown: CountdownState != CountdownState.Over);

    private void LetGoOfCountdown(CountdownState then, bool takeDown = true)
    {
        if (MidnightPlan.Armed) SaveCountdown(MidnightPlan with { Armed = false });
        EndCountdown(then, takeDown);
    }

    private void StartCountdown(DateTimeOffset deadline, bool practice)
    {
        TakeCountdownDown();
        CountdownPractising = practice;
        countdownRetryAt = 0;
        countdownRun = new CountdownRun(deadline, MidnightPlan.ZeroAt);
        CountdownState = CountdownState.Ready;
        countdownTimer ??= NewCountdownTimer();
        countdownTimer.Start();
        TickCountdown();
    }

    private DispatcherTimer NewCountdownTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) => TickCountdown();
        return timer;
    }

    private void EndCountdown(CountdownState then, bool takeDown = true)
    {
        countdownTimer?.Stop();
        countdownRun = null;
        if (takeDown) TakeCountdownDown();
        countdownFilmUp = countdownCardUp = CountdownPractising = false;
        CountdownState = then;
        Outputs?.RefreshKeepAwake();
        CountdownChanged?.Invoke();
    }

    private void EndPractice()
    {
        EndCountdown(CountdownState.Off);
        if (MidnightPlan.Armed) StartCountdown(MidnightPlan.Deadline, practice: false);
    }

    /// <summary>Takes off only what the countdown itself put up; anything the operator has shown since stays.</summary>
    private void TakeCountdownDown()
    {
        var changed = false;
        if (countdownFilmUp && CountdownFilmIsLive)
        {
            Show.Clear(LayerKind.Videos);
            changed = true;
        }
        foreach (var id in new[] { CountdownCard.CardId, CountdownCard.PracticeId })
        {
            if (Show.LiveOverlays.All(o => o.Id != id)) continue;
            Show.DismissOverlay(id);
            changed = true;
        }
        countdownFilmUp = countdownCardUp = false;
        if (!changed) return;
        if (Show.Live is null) (LiveTitle, LiveDetail) = (Show.IsEmpty ? "Nothing live" : "Media only", "");
        RenderOutputs(DefaultTransition());
        MarkLiveTiles();
    }

    private bool CountdownFilmIsLive => Show.LiveMedia.TryGetValue(LayerKind.Videos, out var live) && live.MediaId == MidnightPlan.MediaId;

    /// <summary>What the film's player says; not usable when the file is gone or Windows can't play it.</summary>
    private FilmReading ReadCountdownFilm()
    {
        if (CountdownFilm is not { } film || Library.BlobPath(film) is not { } path || !System.IO.File.Exists(path)) return default;
        if (!countdownFilmUp && ShowState.HostClock() < countdownRetryAt) return default; // its failed player is still closing
        if (LivePlayerKey(film.Id) is not { } key) return new FilmReading(true, null, false, film.DurationSeconds);
        if (Media.IsVideoFailed(key)) return default;
        return Media.Transport(key) is { } at
            ? new FilmReading(true, at.Position.TotalSeconds, at.Playing, at.Duration?.TotalSeconds ?? film.DurationSeconds)
            : new FilmReading(true, null, true, film.DurationSeconds);
    }

    private void TickCountdown()
    {
        if (countdownRun is not { } run) return;
        var now = CountdownNow();
        // The real one comes due while someone is practising: practice gives way.
        if (CountdownPractising && MidnightPlan.Armed && MidnightPlan.At(now, null).Phase != CountdownPhase.Waiting)
        {
            EndPractice();
            return;
        }
        if (run.Begun && CountdownWasTakenOff())
        {
            Log.Info("Countdown: something else was put up or it was cleared, so it lets go");
            if (CountdownPractising) EndPractice();
            else LetGoOfCountdown(CountdownState.TakenOff);
            return;
        }
        var film = ReadCountdownFilm();
        var step = run.Tick(now, ShowState.HostClock(), film);
        CountdownMoment = step.Moment;
        if (now >= countdownAwakeCheck)
        {
            countdownAwakeCheck = now.AddMinutes(1);
            Outputs?.RefreshKeepAwake();
        }
        if (step.Begin) BeginCountdown(film.Usable);
        else if (run.Begun && film.Usable && !countdownFilmUp && step.Moment.Phase != CountdownPhase.Finished)
        {
            // It was missing or had failed, and is back: under the card until it runs on time.
            FireCountdownFilm();
            RenderOutputs(SceneTransition.Cut);
        }
        if (LivePlayerKey(MidnightPlan.MediaId ?? "") is { } key)
        {
            if (step.SeekTo is { } to)
            {
                Log.Info($"Countdown: film at {film.Position:0.00} s, moved to {to:0.00} s");
                Media.Seek(key, TimeSpan.FromSeconds(to));
            }
            if (step.Play)
            {
                Media.Play(key);
                endedPlayers.Remove(key);
            }
        }
        ShowCountdownCard(step.ShowCard, step.Moment);
        RetryCountdownFilm();
        var state = step.Moment.Phase switch
        {
            CountdownPhase.Waiting => CountdownState.Ready,
            CountdownPhase.Finished => CountdownState.Over,
            _ => CountdownState.Running,
        };
        // Over: the last frame stays up, there is nothing more to keep on time, and it won't run again.
        if (state == CountdownState.Over && !CountdownPractising && MidnightPlan.Armed) SaveCountdown(MidnightPlan with { Armed = false });
        var words = $"{state}{CountdownStatus(step.Moment, state)}";
        if (words == countdownWords && state == CountdownState) return;
        countdownWords = words;
        CountdownState = state;
        CountdownChanged?.Invoke();
    }

    /// <summary>The operator has moved on: a slide is up, or what the countdown put up is gone.</summary>
    private bool CountdownWasTakenOff() =>
        Show.Live is not null && Show.SlideDismissAt is null
        || (countdownFilmUp ? !CountdownFilmIsLive : countdownCardUp && Show.LiveOverlays.All(o => o.Id != CountdownCard.CardId));

    private void BeginCountdown(bool usable)
    {
        Log.Info($"Countdown: begins{(CountdownPractising ? " (practice)" : "")}, film {(usable ? "ready" : "missing")}");
        SettlePending();
        timeline?.Stop();
        AutoAdvance.CancelMedia();
        // Words or a name strap left up would sit over the film. Music, alerts and cameras are left alone.
        if (Show.Live is not null) ClearSlideCommand.Execute(null);
        if (Show.LiveOverlays.Count > 0) ClearOverlaysCommand.Execute(null);
        if (CountdownPractising) Show.Fire(CountdownCard.Practice());
        if (usable) FireCountdownFilm();
        RenderOutputs(DefaultTransition());
        MarkLiveTiles();
    }

    private void FireCountdownFilm()
    {
        if (CountdownFilm is not { } item) return;
        // The same film may be up already, put there by hand; a fresh cue holds its last frame instead of fading away.
        if (Show.LiveMedia.ContainsKey(LayerKind.Videos)) Show.Clear(LayerKind.Videos);
        Show.Fire(new CueMedia { MediaId = item.Id, Layer = CueMediaLayer.Videos, Classification = MediaClassification.Foreground, Loops = false }, LayerKind.Videos);
        countdownFilmUp = true;
        countdownRetryAt = ShowState.HostClock() + 5;
        LiveTitle = item.Name;
        LiveDetail = CountdownPractising ? "Countdown practice" : "Countdown";
    }

    /// <summary>
    /// Windows gave up on the film: with the card covering, it is taken down (its player closes
    /// after a second and a half) and then put up afresh by the tick, at most every five seconds.
    /// </summary>
    private void RetryCountdownFilm()
    {
        var host = ShowState.HostClock();
        if (!countdownFilmUp || !countdownCardUp || host < countdownRetryAt) return;
        if (LivePlayerKey(MidnightPlan.MediaId ?? "") is not { } key || !Media.IsVideoFailed(key)) return;
        Log.Info("Countdown: the film failed, trying it again");
        Show.Clear(LayerKind.Videos);
        countdownFilmUp = false;
        countdownRetryAt = host + 2.5;
        RenderOutputs(SceneTransition.Cut);
    }

    private void ShowCountdownCard(bool wanted, CountdownMoment moment)
    {
        if (!wanted)
        {
            if (!countdownCardUp) return;
            countdownCardUp = false;
            Show.DismissOverlay(CountdownCard.CardId);
            RenderOutputs(SceneTransition.Cut, refreshOnly: true);
            return;
        }
        var (big, small) = CountdownCard.Words(MidnightPlan, moment);
        if (countdownCardUp && Show.LiveOverlays.FirstOrDefault(o => o.Id == CountdownCard.CardId) is { } up && up.Objects.Any(o => o.Id == "time" && o.Text == big)) return;
        if (!countdownCardUp) Log.Warn("Countdown: the film is missing or stuck, so the app shows the time itself");
        countdownCardUp = true;
        var card = CountdownCard.Card(big, small, moment.SecondsLeft <= 10);
        if (Show.LiveOverlays.Any(o => o.Id == card.Id)) Show.OverlayEdited(card);
        else Show.Fire(card);
        RenderOutputs(SceneTransition.Cut, refreshOnly: true);
    }

    /// <summary>The bar's line.</summary>
    public string CountdownStatus() => CountdownStatus(CountdownMoment, CountdownState);

    private string CountdownStatus(CountdownMoment moment, CountdownState state)
    {
        var plan = MidnightPlan;
        var starts = CountdownText.Wall(plan.Deadline.AddSeconds(-plan.ZeroAt), plan.ZoneInfo);
        var dark = Outputs is { } outputs && !outputs.IsShowing(OutputRole.Audience) ? " The church screen is OFF: turn it on." : "";
        var late = countdownCardUp ? " The film isn't playing, so the app is showing the time itself." : "";
        return state switch
        {
            CountdownState.Ready => $"It starts by itself at {starts}, in {CountdownText.Wait(moment.UntilStart)}. Keep this app open.{dark}",
            CountdownState.Running when moment.SecondsLeft > 0 => $"{CountdownText.Clock(moment.SecondsLeft)} to go.{late}{dark}",
            CountdownState.Running => $"Zero has come.{late}{dark}",
            CountdownState.Over => "It has finished. Its last picture stays up until you show something else.",
            CountdownState.TakenOff => "It is off the screens and won't come back by itself.",
            _ => "",
        };
    }

    /// <summary>Within twelve hours of a countdown that is ready, the PC must not go to sleep (see OutputManager).</summary>
    internal bool CountdownNeedsAwake =>
        CountdownPractising || MidnightPlan.Armed && MidnightPlan.At(CountdownNow(), null).UntilStart < 12 * 3600;

    /// <summary>How far the film is ahead of the clock, in seconds; null while it isn't open (for the self-test).</summary>
    internal double? CountdownDrift => countdownRun is { } run && LivePlayerKey(MidnightPlan.MediaId ?? "") is { } key && Media.Transport(key) is { } at
        ? at.Position.TotalSeconds - CountdownPlan.At((run.Deadline - CountdownNow()).TotalSeconds, MidnightPlan.ZeroAt, CountdownFilm?.DurationSeconds).Position
        : null;

    /// <summary>As if the app had just closed: everything in memory is gone, what is saved stays (for the self-test).</summary>
    internal void ForgetCountdown() => EndCountdown(CountdownState.Off);

    [RelayCommand]
    private void OpenCountdown()
    {
        if (System.Windows.Application.Current?.MainWindow is { } owner) Views.CountdownWindow.Open(owner, this);
    }
}
