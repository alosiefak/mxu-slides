using System.Text.RegularExpressions;
using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Scene;
using MxU.Slides.Core.Scripture;
using MxU.Slides.Core.Trivia;

namespace MxU.Slides.Core.Tests.Trivia;

// The Bible trivia countdown (Core/Trivia). Windows only.
public partial class TriviaTests
{
    [GeneratedRegex("[^a-z ]")]
    private static partial Regex NotWords();

    private static string Plain(string text) => string.Join(' ', NotWords().Replace(text.ToLowerInvariant(), "").Split(' ', StringSplitOptions.RemoveEmptyEntries));

    [Fact]
    public void EveryBuiltInVerseIsInTheKingJamesText()
    {
        var kjv = BibleCatalog.BuiltIn.Load("kjv");
        var wrong = new List<string>();
        foreach (var q in TriviaQuestions.BuiltIn)
        {
            var span = PassageReference.Parse(q.Reference)!.Spans[0];
            var words = kjv[new VerseRef(span.Book, span.FirstChapter, span.FirstVerse ?? 1)] ?? "";
            if (!Plain(words).Contains(Plain(q.Verse))) wrong.Add($"{q.Reference}: “{q.Verse}” / “{words}”");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void EveryBuiltInQuestionHasFourDifferentAnswersAndTheRightOneMovesAbout()
    {
        Assert.All(TriviaQuestions.BuiltIn, q => Assert.Equal(4, q.Choices.Distinct(StringComparer.OrdinalIgnoreCase).Count()));
        Assert.Equal(TriviaQuestions.BuiltIn.Count, TriviaQuestions.BuiltIn.Select(q => q.Question).Distinct().Count());
        Assert.All(Enumerable.Range(0, 4), place => Assert.InRange(TriviaQuestions.BuiltIn.Count(q => q.Right == place), 5, 15));
    }

    [Fact]
    public void TenMinutesIsTwentyQuestionsThenAMinuteThenTheWelcome()
    {
        var plan = new TriviaPlan();
        Assert.Equal(20, plan.Questions);
        Assert.Equal(TriviaPhase.Waiting, plan.At(601).Phase);
        Assert.Equal((TriviaPhase.Questions, 0), (plan.At(600).Phase, plan.At(600).Question));
        Assert.Equal((TriviaPhase.Questions, 19), (plan.At(60.1).Phase, plan.At(60.1).Question));
        Assert.Equal(TriviaPhase.LastMinute, plan.At(60).Phase);
        Assert.Equal(TriviaPhase.LastMinute, plan.At(0.1).Phase);
        Assert.Equal(TriviaPhase.Welcome, plan.At(0).Phase);
        Assert.Equal(TriviaPhase.Welcome, plan.At(-500).Phase);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(17)]
    public void TheQuestionsFillTheTimeExactly(int minutes)
    {
        var plan = new TriviaPlan(minutes);
        Assert.Equal(minutes * 60 - 60, plan.Questions * plan.Turn, 6);
        var middle = plan.At(plan.Length - plan.Turn * 0.5);
        Assert.Equal(0, middle.Question);
        Assert.Equal(plan.Turn * 0.5, middle.IntoQuestion, 6);
    }

    [Fact]
    public void TheNextRunCarriesOnWhereTheLastStopped()
    {
        var first = TriviaQuestions.Pick([], 0, 20);
        var second = TriviaQuestions.Pick([], 20, 20);
        Assert.Empty(first.Select(q => q.Question).Intersect(second.Select(q => q.Question)));
        Assert.Equal(first[0], TriviaQuestions.Pick([], TriviaQuestions.BuiltIn.Count, 1)[0]);
    }

    [Fact]
    public void AChurchsOwnQuestionsAreReadFromPlainText()
    {
        var (questions, problems) = TriviaQuestions.Read(
            "Who is our pastor?\n* Pastor John\nPastor Paul\n\nWho built the ark?\nMoses\n*Noah\nGenesis 6:22\n\nNo star here\nOne\nTwo", _ => "Thus did Noah");
        Assert.Equal(2, questions.Count);
        Assert.Equal((0, "Pastor John", ""), (questions[0].Right, questions[0].Choices[0], questions[0].Reference));
        Assert.Equal((1, "Noah", "Genesis 6:22", "Thus did Noah"), (questions[1].Right, questions[1].Choices[1], questions[1].Reference, questions[1].Verse));
        Assert.Contains("No star here", Assert.Single(problems));
        Assert.Equal("Who is our pastor?", TriviaQuestions.Pick(questions, 0, 5)[0].Question);
    }

    [Fact]
    public void AQuestionsTurnPlaysFromWhenItWasPutUp()
    {
        var plan = new TriviaPlan();
        var question = TriviaQuestions.BuiltIn[0];
        var show = new ShowState();
        show.Fire(TriviaCards.Question(TriviaLook.All[0], plan, 0, question), 100);
        var wrong = Enumerable.Range(0, 4).First(i => i != question.Right);
        HashSet<string> SeenAt(double into) => AnimationEvaluator.Resolve(show.AnimatedScene(), 100 + into).Layers.SelectMany(l => l.Items)
            .Where(i => i.Item.Render.Opacity > 0.5).Select(i => i.Item.Id.Split($"question-0-")[^1]).ToHashSet();

        var thinking = SeenAt(8);
        Assert.Superset(new HashSet<string> { "question", "choice-0", "choice-1", "choice-2", "choice-3", "time-line" }, thinking);
        Assert.DoesNotContain("verse", thinking);
        Assert.DoesNotContain("right", thinking);
        var answered = SeenAt(plan.RevealAt + 4);
        Assert.Superset(new HashSet<string> { "question", $"choice-{question.Right}", "right", "reference", "verse" }, answered);
        Assert.DoesNotContain($"choice-{wrong}", answered);
        Assert.Empty(SeenAt(plan.Turn));
    }
}
