using MxU.Slides.Core.Countdown;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;

namespace MxU.Slides.Core.Trivia;

/// <summary>Flat colours for the cards: the ground, the words, the accent, and the quieter words.</summary>
public sealed record TriviaLook(string Id, string Name, string Ground, string Words, string Accent, string Quiet)
{
    public static readonly IReadOnlyList<TriviaLook> All =
    [
        new("plum", "Plum and gold", "#3B0A28FF", "#F6EEE2FF", "#E3B866FF", "#F6EEE2C8"),
        new("ivory", "Ivory and magenta", "#F1E9DDFF", "#4A0A32FF", "#B00E4EFF", "#4A0A32C8"),
        new("night", "Night and gold", "#0E1118FF", "#FFFFFFFF", "#E3B866FF", "#FFFFFFC0"),
    ];

    public static TriviaLook Find(string? id) => All.FirstOrDefault(l => l.Id == id) ?? All[0];
}

/// <summary>
/// The trivia countdown's pictures: ordinary overlays held only in memory, so every output draws
/// them and Clear takes them off. A question is one overlay whose whole turn (arriving, the wrong
/// answers going, the verse, leaving) is timed from the moment it was put up, so one put up part-way
/// through is simply part-way through.
/// </summary>
public static class TriviaCards
{
    public const string Prefix = "bible-trivia-";
    public const string BackId = Prefix + "back", ClockId = Prefix + "clock", FinalId = Prefix + "final", PracticeId = Prefix + "practice";
    private const string Serif = "DMSerifDisplay-Regular", Semi = "Montserrat-SemiBold", Bold = "Montserrat-Bold";

    public static string QuestionId(int index) => $"{Prefix}question-{index}";

    /// <summary>The ground: flat colour, or a looping video under a veil of that colour.</summary>
    public static Overlay Back(TriviaLook look, string? videoId)
    {
        var objects = new List<SlideObject> { Plate("ground", 0, 0, 1920, 1080, look.Ground) };
        if (videoId is not null)
        {
            objects.Add(new SlideObject
            {
                Id = "video", Name = "Background", ObjectKind = SlideObjectKind.Media, MediaId = videoId, MediaScaleMode = MediaScaleMode.Fill,
                Loops = true, X = 0, Y = 0, Width = 1920, Height = 1080,
            });
            var veil = Plate("veil", 0, 0, 1920, 1080, look.Ground);
            veil.Opacity = 0.62;
            objects.Add(veil);
        }
        return new Overlay { Id = BackId, Name = "Bible trivia", Objects = objects, Layer = LayerKind.Overlays.Raw() };
    }

    public static Overlay Clock(TriviaLook look, double secondsLeft, string church)
    {
        var objects = new List<SlideObject>
        {
            Text("clock-label", "SERVICE BEGINS IN", 1220, 48, 600, 40, 28, Semi, look.Quiet, TextHorizontalAlignment.Right, tracking: 3),
            Text("clock", CountdownText.Clock(secondsLeft), 1220, 84, 600, 104, 92, Bold, look.Accent, TextHorizontalAlignment.Right),
        };
        if (church.Trim() is { Length: > 0 } name) objects.Add(Text("church", name, 100, 62, 1000, 60, 38, Semi, look.Quiet, TextHorizontalAlignment.Left));
        return new Overlay { Id = ClockId, Name = "Time left", Objects = objects, Layer = LayerKind.Overlays.Raw() };
    }

    public static Overlay Question(TriviaLook look, TriviaPlan plan, int index, TriviaQuestion question)
    {
        var objects = new List<SlideObject>();
        var steps = new List<(double At, SlideObject Object, AnimationStep Step)>();
        var leaves = plan.Turn - 0.7;
        var reveal = plan.RevealAt;

        void Put(SlideObject o, double arrives, double? goes = null, double rise = 26, double takes = 0.6)
        {
            objects.Add(o);
            steps.Add((arrives, o, new AnimationStep { Id = o.Id + "-in", Kind = AnimationKind.In, Animation = StepAnimation.Move, WithFade = true, OffsetY = rise, OffsetX = 0, DurationSeconds = takes, Ramp = AnimationRamp.Out }));
            steps.Add((goes ?? leaves, o, new AnimationStep { Id = o.Id + "-out", Kind = AnimationKind.Out, Animation = StepAnimation.Fade, DurationSeconds = 0.55, Ramp = AnimationRamp.Both }));
        }

        var asked = Text("question", question.Question, 150, 215, 1620, 270, 100, Serif, look.Words, TextHorizontalAlignment.Center);
        Fit(asked, 60);
        Put(asked, 0.1, takes: 0.8);

        // Two columns, moved in when the answers are short so that the pair sits in the middle of the screen.
        var longest = question.Choices.Max(c => c.Length);
        var (left, right) = longest <= 12 ? (430, 1090) : longest <= 18 ? (320, 1050) : (190, 990);
        for (var i = 0; i < question.Choices.Count; i++)
        {
            var (x, y) = (i % 2 == 0 ? left : right, 530 + i / 2 * 128);
            var arrives = 0.7 + i * 0.16;
            double? goes = i == question.Right ? null : reveal + i * 0.12;
            Put(Text($"letter-{i}", $"{(char)('A' + i)}", x, y, 80, 104, 54, Bold, look.Accent, TextHorizontalAlignment.Left), arrives, goes);
            var answer = Text($"choice-{i}", question.Choices[i], x + 84, y, 670, 104, 60, Semi, look.Words, TextHorizontalAlignment.Left);
            Fit(answer, 40);
            Put(answer, arrives, goes);
            if (i != question.Right) continue;
            // The right answer turns to the accent colour where it stands: the same words over themselves.
            var lit = Text("right", question.Choices[i], x + 84, y, 670, 104, 60, Semi, look.Accent, TextHorizontalAlignment.Left);
            Fit(lit, 40);
            Put(lit, reveal + 0.35, rise: 0, takes: 0.5);
        }

        // A thin line that runs out while there is still time to think.
        var line = Plate("time-line", 190, 810, 1540, 4, look.Accent);
        objects.Add(line);
        steps.Add((0.5, line, new AnimationStep { Id = "time-line-in", Kind = AnimationKind.In, Animation = StepAnimation.Wipe, Edge = AnimationEdge.Left, DurationSeconds = 0.7, Ramp = AnimationRamp.Out }));
        steps.Add((1.4, line, new AnimationStep { Id = "time-line-out", Kind = AnimationKind.Out, Animation = StepAnimation.Wipe, Edge = AnimationEdge.Left, DurationSeconds = reveal - 1.4, Ramp = AnimationRamp.None }));

        if (question.Reference.Length > 0)
            Put(Text("reference", question.Reference, 190, 818, 1540, 58, 42, Bold, look.Accent, TextHorizontalAlignment.Center), reveal + 0.9);
        if (question.Verse.Length > 0)
        {
            var verse = Text("verse", question.Verse, 190, 880, 1540, 150, 50, Serif, look.Words, TextHorizontalAlignment.Center);
            Fit(verse, 36);
            Put(verse, reveal + 1.1);
        }
        return new Overlay
        {
            Id = QuestionId(index), Name = $"Question {index + 1}", Objects = objects, AnimationOrder = Timed(steps), Layer = LayerKind.Overlays.Raw(),
        };
    }

    /// <summary>The last minute (the time on its own), then the welcome at zero.</summary>
    public static Overlay Final(TriviaLook look, double secondsLeft, string church, string welcome)
    {
        var words = welcome.Trim() is { Length: > 0 } typed ? typed : "Welcome to church";
        var objects = new List<SlideObject>();
        var zero = secondsLeft <= 0;
        var greeting = zero
            ? Text("welcome", words, 120, 330, 1680, 330, 230, Serif, look.Words, TextHorizontalAlignment.Center)
            : Text("welcome", words, 120, 90, 1680, 170, 124, Serif, look.Words, TextHorizontalAlignment.Center);
        Fit(greeting, 70);
        objects.Add(greeting);
        if (!zero)
        {
            objects.Add(Text("final-label", "SERVICE BEGINS IN", 120, 280, 1680, 60, 40, Semi, look.Quiet, TextHorizontalAlignment.Center, tracking: 6));
            objects.Add(Text("final-clock", CountdownText.Clock(secondsLeft), 0, 330, 1920, 600, 500, Bold, look.Accent, TextHorizontalAlignment.Center));
        }
        if (church.Trim() is { Length: > 0 } name)
            objects.Add(Text("final-church", name, 120, zero ? 690 : 950, 1680, 80, zero ? 60 : 44, Semi, zero ? look.Accent : look.Quiet, TextHorizontalAlignment.Center));
        return new Overlay { Id = FinalId, Name = "Welcome", Objects = objects, Layer = LayerKind.Overlays.Raw() };
    }

    public static Overlay Practice()
    {
        var label = CountdownCard.Practice();
        label.Id = PracticeId;
        foreach (var o in label.Objects) o.Y += 1080 - 74; // along the bottom: the top has the clock
        return label;
    }

    /// <summary>
    /// Puts steps with times of their own into the engine's order. There, a "with previous" step's
    /// delay counts from the step before it, so each gets the gap since the last one.
    /// </summary>
    private static List<string> Timed(List<(double At, SlideObject Object, AnimationStep Step)> steps)
    {
        var last = 0.0;
        var order = new List<string>();
        foreach (var (at, o, step) in steps.OrderBy(s => s.At))
        {
            step.Trigger = AnimationTrigger.WithPrevious;
            step.DelaySeconds = at - last;
            last = at;
            (o.AnimationSteps ??= []).Add(step);
            order.Add(step.Id);
        }
        return order;
    }

    private static SlideObject Plate(string id, double x, double y, double width, double height, string color) => new()
    {
        Id = id, Name = id, ObjectKind = SlideObjectKind.Shape, ShapeKind = ShapeKind.Rectangle, X = x, Y = y, Width = width, Height = height,
        Fill = new ObjectFill { FillKind = FillKind.Solid, ColorHex = color },
    };

    private static void Fit(SlideObject o, double smallest)
    {
        o.TextStyle!.AutoShrink = true;
        o.TextStyle.MinFontSize = smallest;
        o.TextStyle.BalancedWrap = true;
    }

    private static SlideObject Text(string id, string text, double x, double y, double width, double height, double size, string font, string color, TextHorizontalAlignment align, double tracking = 0) => new()
    {
        Id = id, Name = id, ObjectKind = SlideObjectKind.Text, Text = text, X = x, Y = y, Width = width, Height = height,
        TextStyle = new TextStyle
        {
            FontName = font, FontSize = size, ColorHex = color, TabularFigures = true, Tracking = tracking == 0 ? null : tracking,
            HorizontalAlignment = align, VerticalAlignment = TextVerticalAlignment.Middle,
        },
    };
}
