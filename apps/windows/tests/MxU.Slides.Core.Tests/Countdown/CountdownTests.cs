using MxU.Slides.Core.Countdown;
using MxU.Slides.Core.Scene;

namespace MxU.Slides.Core.Tests.Countdown;

// The countdown film that reaches zero at an exact time (Core/Countdown). Windows only.
public class CountdownTests
{
    private static readonly DateTimeOffset Midnight = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>A pretend evening: a wall clock, a clock that only goes forward, and a film that plays along.</summary>
    private sealed class Evening(DateTimeOffset now, double seekTakes = 0)
    {
        public DateTimeOffset Now = now;
        public double Host = 1000;
        public double? Position;
        public bool Playing, Usable = true, Frozen;
        public CountdownRun Run = new(Midnight, 300);
        public CountdownStep Last;
        public List<double> Seeks = [];
        public int Begins;

        public CountdownStep Pass(double seconds)
        {
            for (var t = 0.0; t < seconds - 1e-9; t += 0.1)
            {
                Now = Now.AddSeconds(0.1);
                Host += 0.1;
                if (Position is { } at && Playing && !Frozen) Position = Math.Min(320, at + 0.1);
                if (Position >= 320) Playing = false;
                Last = Run.Tick(Now, Host, new FilmReading(Usable, Position, Playing, 320));
                if (Last.Begin)
                {
                    Begins++;
                    if (Usable) (Position, Playing) = (0, true);
                }
                if (Last.SeekTo is { } to)
                {
                    Seeks.Add(to);
                    Position = to - seekTakes;
                }
                if (Last.Play) Playing = true;
            }
            return Last;
        }

        public double Off => Math.Abs((Position ?? -99) - Last.Moment.Position);
    }

    private static Evening At(double secondsLeft, double seekTakes = 0) => new(Midnight.AddSeconds(-secondsLeft), seekTakes);

    [Fact]
    public void ItLandsOnMidnightInLondonWhateverThePcsZone()
    {
        Assert.Equal(Midnight, new CountdownPlan().Deadline);
        Assert.Equal(new DateTimeOffset(2027, 7, 1, 18, 0, 0, TimeSpan.Zero), new CountdownPlan(LandsOn: new DateTime(2027, 7, 1, 19, 0, 0)).Deadline);
        // 1:30 AM on the night the clocks go forward doesn't exist: it is taken as 2:30.
        Assert.Equal(new DateTimeOffset(2027, 3, 28, 1, 30, 0, TimeSpan.Zero), new CountdownPlan(LandsOn: new DateTime(2027, 3, 28, 1, 30, 0)).Deadline.ToUniversalTime());
    }

    [Theory]
    [InlineData(301, CountdownPhase.Waiting, 0, 301)]
    [InlineData(300, CountdownPhase.Playing, 0, 300)]
    [InlineData(10, CountdownPhase.Playing, 290, 10)]
    [InlineData(0, CountdownPhase.AfterZero, 300, 0)]
    [InlineData(-5, CountdownPhase.AfterZero, 305, 0)]
    [InlineData(-20, CountdownPhase.Finished, 320, 0)]
    [InlineData(-9999, CountdownPhase.Finished, 320, 0)]
    public void EachMomentHasItsPlaceInTheFilm(double left, CountdownPhase phase, double position, double shown)
    {
        var moment = CountdownPlan.At(left, 300, 320);
        Assert.Equal((phase, position, shown), (moment.Phase, moment.Position, moment.SecondsLeft));
    }

    [Fact]
    public void ItWaitsThenBeginsOnceOnTheSecond()
    {
        var evening = At(303);
        Assert.False(evening.Pass(2.8).Begin);
        Assert.Equal(0, evening.Begins);
        evening.Pass(5);
        Assert.Equal(1, evening.Begins);
        Assert.True(evening.Off < CountdownRun.Tolerance);
        Assert.False(evening.Last.ShowCard);
    }

    [Theory]
    [InlineData(150)]
    [InlineData(4)]
    [InlineData(-8)]
    public void OpenedLateItJoinsAtTheRightPlace(double left)
    {
        var evening = At(left, seekTakes: 0.15);
        evening.Pass(1);
        Assert.Equal(1, evening.Begins);
        Assert.True(evening.Off <= CountdownRun.Tolerance, $"{evening.Off} s out");
    }

    [Fact]
    public void OpenedAfterItIsOverThereIsNothingToPlay()
    {
        Assert.Equal(CountdownPhase.Finished, new CountdownPlan().At(Midnight.AddMinutes(5), 320).Phase);
    }

    [Fact]
    public void APauseOrASleepComesRight()
    {
        var evening = At(200);
        evening.Pass(5);
        evening.Playing = false; // paused on the transport strip
        evening.Pass(4);
        Assert.True(evening.Playing && evening.Off <= CountdownRun.Tolerance);

        evening.Now = evening.Now.AddSeconds(60); // the lid was shut for a minute
        evening.Host += 60;
        evening.Pass(3);
        Assert.True(evening.Off <= CountdownRun.Tolerance);
        Assert.Equal(1, evening.Begins);
        Assert.False(evening.Last.ShowCard);
    }

    [Fact]
    public void ACorrectedClockMovesTheFilmBeforeZero()
    {
        var evening = At(100);
        evening.Pass(3);
        evening.Now = evening.Now.AddSeconds(-7);
        evening.Pass(3);
        Assert.True(evening.Off <= CountdownRun.Tolerance);
        Assert.InRange(evening.Last.Moment.SecondsLeft, 100, 102);
    }

    [Fact]
    public void MidnightComesOnceEvenIfTheClockIsPutBack()
    {
        var evening = At(2);
        evening.Pass(4);
        Assert.Equal(CountdownPhase.AfterZero, evening.Last.Moment.Phase);
        evening.Now = evening.Now.AddSeconds(-30);
        evening.Seeks.Clear();
        for (var i = 0; i < 100; i++) Assert.Equal(0, evening.Pass(0.1).Moment.SecondsLeft);
        Assert.Empty(evening.Seeks);
        evening.Pass(10);
        Assert.Equal(CountdownPhase.Finished, evening.Last.Moment.Phase);
    }

    [Fact]
    public void AFilmOnTimeIsLeftAlone()
    {
        var evening = At(300);
        evening.Pass(2);
        evening.Seeks.Clear();
        evening.Pass(330);
        Assert.Empty(evening.Seeks);
        Assert.Equal(320, evening.Position);
        Assert.False(evening.Playing); // held on its last frame, not started again
    }

    [Fact]
    public void AFilmThatEndsAMomentEarlyIsLeftOnItsLastFrame()
    {
        var evening = At(-15);
        evening.Pass(3);
        evening.Seeks.Clear();
        evening.Position += 0.15;
        evening.Pass(5);
        Assert.Empty(evening.Seeks);
        Assert.False(evening.Playing);
    }

    [Fact]
    public void AFilmLeftAtItsEndFromBeforeIsPutBack()
    {
        var evening = At(150);
        evening.Pass(0.1);
        (evening.Position, evening.Playing) = (320, false);
        evening.Pass(3);
        Assert.True(evening.Playing && evening.Off <= CountdownRun.Tolerance);
    }

    [Fact]
    public void ItLearnsHowLongAMoveTakesInsteadOfMovingForEver()
    {
        var evening = At(200, seekTakes: 0.35);
        evening.Pass(30);
        Assert.InRange(evening.Seeks.Count, 1, 3);
        Assert.True(evening.Off <= CountdownRun.Tolerance);
    }

    [Fact]
    public void AMoveNeverShowsTheYearEarly()
    {
        var evening = At(120, seekTakes: 0.5);
        evening.Pass(118);
        evening.Playing = false;
        evening.Seeks.Clear();
        evening.Pass(1.8);
        Assert.NotEmpty(evening.Seeks);
        Assert.All(evening.Seeks, to => Assert.True(to < 300));
    }

    [Fact]
    public void AMissingFilmIsCoveredByTheAppsOwnTime()
    {
        var evening = At(60);
        evening.Usable = false;
        Assert.True(evening.Pass(1).ShowCard);
        Assert.True(evening.Pass(70).ShowCard);
        Assert.Equal(1, evening.Begins);
    }

    [Fact]
    public void AStuckFilmIsCoveredThenGetsTheScreenBack()
    {
        var evening = At(100);
        evening.Pass(3);
        evening.Frozen = true;
        // It is moved again and again, but never plays on by itself: stop the moves counting as playing.
        var covered = false;
        for (var i = 0; i < 40; i++) covered |= evening.Pass(0.1).ShowCard;
        Assert.True(covered);
        evening.Frozen = false;
        Assert.False(evening.Pass(4).ShowCard);
        Assert.True(evening.Off <= CountdownRun.Tolerance);
    }

    [Fact]
    public void AFilmThatNeverOpensIsCovered()
    {
        var run = new CountdownRun(Midnight, 300);
        CountdownStep step = default;
        for (var t = 0.0; t < 3; t += 0.1) step = run.Tick(Midnight.AddSeconds(-50 + t), t, new FilmReading(true, null, true, null));
        Assert.True(step.ShowCard);
    }

    [Theory]
    [InlineData(253, "4:13")]
    [InlineData(299.2, "5:00")]
    [InlineData(10.3, "0:11")]
    [InlineData(10, "10")]
    [InlineData(0.1, "1")]
    [InlineData(0, "0:00")]
    [InlineData(-4, "0:00")]
    [InlineData(3723, "1:02:03")]
    public void TheAppsOwnTimeReadsLikeTheFilm(double left, string expected) => Assert.Equal(expected, CountdownText.Clock(left));

    [Fact]
    public void WaitsAndTimesAreInPlainWords()
    {
        Assert.Equal("1 day 2 hours", CountdownText.Wait(86400 + 7200));
        Assert.Equal("2 minutes", CountdownText.Wait(120));
        Assert.Equal("1 second", CountdownText.Wait(0.4));
        Assert.Equal("11:55:00 PM", CountdownText.Wall(Midnight.AddMinutes(-5), new CountdownPlan().ZoneInfo));
    }

    [Fact]
    public void TheCardCountsThenShowsTheYear()
    {
        var plan = new CountdownPlan();
        Assert.Equal(("7", ""), CountdownCard.Words(plan, CountdownPlan.At(7, 300, 320)));
        Assert.Equal(("2027", "HAPPY NEW YEAR"), CountdownCard.Words(plan, CountdownPlan.At(-1, 300, 320)));
        Assert.Equal("0:00", CountdownCard.Words(plan with { LandsOn = new DateTime(2027, 1, 3, 10, 30, 0) }, CountdownPlan.At(-1, 300, 320)).Big);
        var show = new ShowState();
        show.Fire(CountdownCard.Card("2027", "HAPPY NEW YEAR", true));
        show.Fire(CountdownCard.Practice());
        Assert.NotEmpty(show.AnimatedScene(SceneSize.Hd).AllItems);
    }

    [Fact]
    public void ThePlanSurvivesASave()
    {
        var plan = new CountdownPlan("film", new DateTime(2028, 1, 1), 60, true);
        Assert.Equal(plan, System.Text.Json.JsonSerializer.Deserialize<CountdownPlan>(System.Text.Json.JsonSerializer.Serialize(plan)));
    }
}
