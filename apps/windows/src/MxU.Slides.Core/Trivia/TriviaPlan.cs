namespace MxU.Slides.Core.Trivia;

public enum TriviaPhase { Waiting, Questions, LastMinute, Welcome }

/// <summary>One reading of the clock: which part it is in, which question, and how far into that question's turn.</summary>
public readonly record struct TriviaMoment(TriviaPhase Phase, double SecondsLeft, double UntilStart, int Question, double IntoQuestion);

/// <summary>
/// The Bible trivia countdown (Windows only): questions until a minute is left, then the time on its
/// own, then the welcome. Everything is worked out from the seconds left, so opening the app late,
/// a pause or a slow PC all land on the right question at the right place in it.
/// </summary>
public sealed record TriviaPlan(int Minutes = 10, double SecondsEach = 27)
{
    public const double FinalSeconds = 60;

    /// <summary>The wrong answers go this far through a question's turn; the verse follows.</summary>
    public const double RevealShare = 0.58;

    public double Length => Math.Clamp(Minutes, 2, 60) * 60.0;

    /// <summary>How many questions fit; the turn is stretched a little so they fill the time exactly.</summary>
    public int Questions => Math.Max(1, (int)Math.Round((Length - FinalSeconds) / Math.Clamp(SecondsEach, 12, 90)));

    public double Turn => (Length - FinalSeconds) / Questions;

    public double RevealAt => Turn * RevealShare;

    public TriviaMoment At(double left)
    {
        if (left > Length) return new TriviaMoment(TriviaPhase.Waiting, left, left - Length, 0, 0);
        if (left <= 0) return new TriviaMoment(TriviaPhase.Welcome, 0, 0, Questions, 0);
        if (left <= FinalSeconds) return new TriviaMoment(TriviaPhase.LastMinute, left, 0, Questions, 0);
        var gone = Length - left;
        var index = Math.Min(Questions - 1, (int)(gone / Turn));
        return new TriviaMoment(TriviaPhase.Questions, left, 0, index, gone - index * Turn);
    }
}
