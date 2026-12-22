namespace MxU.Slides.Core.Countdown;

/// <summary>What the film's player is doing now. <see cref="Usable"/>: the file is there and hasn't failed. <see cref="Position"/> is null until it has opened.</summary>
public readonly record struct FilmReading(bool Usable, double? Position, bool Playing, double? Length);

/// <summary>What to do after a tick: put the film up, move it, set it playing, and whether the app's own time must be on the screen.</summary>
public readonly record struct CountdownStep(CountdownMoment Moment, bool Begin, double? SeekTo, bool Play, bool ShowCard);

/// <summary>
/// Keeps a countdown film on the clock. Call <see cref="Tick"/> about ten times a second: each time
/// it works out from the deadline where the film ought to be, so starting late, restarting the app,
/// a pause, a sleep or a corrected PC clock are all the same case and all come right the same way.
/// <para>
/// If the film is missing, won't open or stops moving, <see cref="CountdownStep.ShowCard"/> asks the
/// app to show the time itself; the film gets the screen back once it is moving and on time again.
/// Once zero has come it stays come: a clock put back a second later doesn't count down again.
/// </para>
/// Pure logic: the app hands in the clocks and carries out the steps.
/// </summary>
public sealed class CountdownRun(DateTimeOffset deadline, double zeroAt)
{
    /// <summary>How far the film may be from the clock before it is moved.</summary>
    public const double Tolerance = 0.2;

    /// <summary>The least time between two moves, so a slow PC isn't sent back and forth.</summary>
    public const double SeekEvery = 2;

    /// <summary>A film that hasn't opened, or hasn't moved, for this long is covered by the app's own time.</summary>
    public const double StallAfter = 1.5;

    /// <summary>How long it must run well before it gets the screen back.</summary>
    public const double HealthyFor = 0.8;

    private double? begunAt, zeroHost, lastSeek, healthySince, lastPosition;
    private double lastMoved, lead, lastTick;
    private bool card, settled;

    public DateTimeOffset Deadline => deadline;

    /// <summary>The film has been put on the screen (or would have been, were it there).</summary>
    public bool Begun => begunAt is not null;

    /// <param name="now">The wall clock.</param>
    /// <param name="host">A clock that only goes forward, in seconds.</param>
    public CountdownStep Tick(DateTimeOffset now, double host, FilmReading film)
    {
        var left = (deadline - now).TotalSeconds;
        if (zeroHost is { } zero) left = Math.Min(left, -(host - zero));
        else if (left <= 0) zeroHost = host + left;
        var moment = CountdownPlan.At(left, zeroAt, film.Length);
        if (moment.Phase == CountdownPhase.Waiting) return new CountdownStep(moment, false, null, false, false);

        var gap = host - lastTick;
        lastTick = host;
        var begin = begunAt is null;
        if (begin)
        {
            begunAt = lastMoved = host;
            card = !film.Usable;
            return new CountdownStep(moment, true, null, false, card);
        }

        if (moment.Phase == CountdownPhase.Finished) return new CountdownStep(moment, false, null, false, card);
        if (!film.Usable)
        {
            card = true;
            healthySince = null;
            return new CountdownStep(moment, false, null, false, true);
        }
        // The app itself was held up (or the PC slept): that is no evidence against the film.
        if (gap > 1) lastMoved = host;

        double? seek = null;
        var play = false;
        if (film.Position is { } at)
        {
            if (lastPosition is not { } before || Math.Abs(at - before) > 0.01) lastMoved = host;
            lastPosition = at;
            var behind = moment.Position - at;
            var resting = lastSeek is { } last && host - last < SeekEvery;
            // One second after a move, what is still missing is how long a move takes here: aim that much ahead next time.
            if (!settled && lastSeek is { } moved && host - moved >= 1)
            {
                settled = true;
                if (Math.Abs(behind) < 1) lead = Math.Clamp(lead + behind, 0, 0.6);
            }
            // It reached its end a moment before the clock did: that is where it belongs.
            var atEnd = !film.Playing && film.Length is { } length && at >= length - 0.25 && Math.Abs(behind) < 1;
            if (!resting && !atEnd && (Math.Abs(behind) > Tolerance || !film.Playing))
            {
                seek = moment.Position + lead;
                // Never past zero before it is zero: the year must not show early.
                if (moment.SecondsLeft > 0) seek = Math.Min(seek.Value, Math.Max(moment.Position, zeroAt - 0.05));
                play = true;
                lastSeek = host;
                settled = false;
            }
            var well = film.Playing && host - lastMoved < 0.5 && Math.Abs(behind) < 0.5;
            healthySince = well ? healthySince ?? host : null;
        }
        else healthySince = null;

        if (host - lastMoved > StallAfter) card = true;
        else if (card && healthySince is { } since && host - since >= HealthyFor) card = false;
        return new CountdownStep(moment, false, seek, play, card);
    }
}
