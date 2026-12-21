using System.Globalization;
using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Model;

namespace MxU.Slides.Core.Sermon;

/// <summary>
/// One sermon point, worded for a card: the line itself, the ONE word the look lights in gold, and
/// a short label above it ("Point two", or a theme). <paramref name="Reference"/> is a Bible
/// reference the preacher said with it, shown small beneath. Every field can be edited by the operator.
/// </summary>
public sealed record QuoteLine(string Text, string? Emphasis = null, string? Kicker = null, string? Reference = null);

/// <summary>Full screen (over a motion background or black), or a band across the bottom (also for the switcher's key feed).</summary>
public enum QuoteLayout { Full, LowerThird }

/// <summary>What one Quote card shows. <paramref name="Preacher"/> and the line's reference make the small line beneath.</summary>
public sealed record QuoteCard(QuoteLine Line, QuoteLayout Layout = QuoteLayout.Full, bool Still = false, string? Preacher = null);

/// <summary>
/// Phase 22, the <b>Quote</b> look for sermon points: a large serif statement with generous space,
/// at most three lines, the emphasis word in the church's gold, a thin gold rule under a small-caps
/// label, and the preacher and the passage small beneath. It moves like the house looks (HOW-IT-WORKS
/// section 65): each phrase rises in softly, the emphasis word comes into focus last, and a soft
/// light drifts slowly behind. All in about 1.2 seconds, then it holds; the slide transition takes it
/// away. <see cref="QuoteCard.Still"/> makes the same card with no motion at all.
/// <para>
/// The card is an ordinary slide built only from what the shared format already has (text, shapes,
/// style runs, ranged animation steps), so a Mac opens it and shows it the same. It needs no theme:
/// it is marked <see cref="Slide.Unthemed"/>, and has no background of its own, so whatever is behind
/// the slides (the church's motion background, or black) shows through.
/// </para>
/// Pure: the same card always gives the same slide (ids come from the caller). Windows-only design.
/// </summary>
public static class QuoteCards
{
    /// <summary>The serif for the statement (bundled; see Library/BundledFonts.cs).</summary>
    public const string SerifFont = "DMSerifDisplay-Regular";

    /// <summary>
    /// For a statement with Yoruba's under-dotted letters, which the serif doesn't have: Windows would
    /// borrow them from another font mid-word (section 65), so the whole statement is set in Montserrat.
    /// </summary>
    public const string YorubaSafeFont = "Montserrat-SemiBold";

    public const string SmallFont = "Montserrat-SemiBold";
    public const string FooterFont = "Montserrat-Regular";

    // The Covenant look's colours (StarterPacks.Worship.cs): warm ivory, muted gold, a deep plate.
    public const string Ink = "#FBF5EAFF";
    public const string Soft = "#FBF5EABF";
    public const string Gold = "#CDAE72FF";
    private const string Plate = "#110D09";
    private const string ShadowColour = "#000000C7";

    /// <summary>The names of the card's objects (the self-test and the tests find them by name).</summary>
    public const string StatementName = "Statement", KickerName = "Kicker", RuleName = "Rule", FooterName = "Footer", LightName = "Light", PlateName = "Plate";

    /// <summary>The design's name, in the slide's name, so a person can see what the card is.</summary>
    public const string DesignName = "Quote";

    /// <summary>
    /// Letters the serif has no glyph for (checked against the font file in QuoteCardTests): the
    /// under-dotted vowels and s of Yoruba, the combining dot below, and n with a grave accent.
    /// </summary>
    public static bool SerifLacks(string text) =>
        text.Any(c => c is '\u0323' or '\u01F8' or '\u01F9' or '\u1E62' or '\u1E63' || c is >= '\u1EB8' and <= '\u1ECD');

    /// <summary>The statement's font: the serif, unless the words need letters it lacks.</summary>
    public static string StatementFont(string text) => SerifLacks(text) ? YorubaSafeFont : SerifFont;

    /// <summary>A label for a numbered point: "Point two".</summary>
    public static string PointKicker(int number) => $"Point {NumberWord(number)}";

    private static string NumberWord(int n) => n switch
    {
        1 => "one", 2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six", 7 => "seven", 8 => "eight", 9 => "nine", 10 => "ten",
        _ => n.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>The small line beneath: "Pastor Ade Bello · Romans 8:28", either part alone, or null.</summary>
    public static string? Footer(string? preacher, string? reference)
    {
        var parts = new[] { preacher, reference }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()).ToList();
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    // MARK: Phrases

    /// <summary>
    /// The statement cut into lines that each rise in as one phrase: at a clause's own punctuation
    /// when the clauses are of a sensible length ("Grace qualifies you;" / "obedience positions you."),
    /// otherwise into the most even lines. Never more than <paramref name="most"/> lines.
    /// </summary>
    public static List<string> Phrases(string text, int most = 3)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return [];
        var length = string.Join(' ', words).Length;
        // One line is enough for a short line; a long one takes as many as it needs, up to the most.
        var wanted = Math.Clamp(length <= 30 || words.Length <= 3 ? 1 : length <= 60 ? 2 : 3, 1, most);
        if (length > 30 && most >= 2 && Clauses(words) is { Count: >= 2 } clauses && clauses.Count <= most
            && clauses.All(c => c.Length <= Math.Max(34, length / clauses.Count + 10)))
            return clauses;
        return Balanced(words, wanted);
    }

    // Lines that end where a clause does (after ; : , or a dash).
    private static List<string>? Clauses(string[] words)
    {
        var lines = new List<string>();
        var current = new List<string>();
        foreach (var word in words)
        {
            current.Add(word);
            if (word.EndsWith(';') || word.EndsWith(':') || word.EndsWith(',') || word is "—" or "–")
            {
                lines.Add(string.Join(' ', current));
                current.Clear();
            }
        }
        if (current.Count > 0) lines.Add(string.Join(' ', current));
        // A clause of one or two words is a fragment, not a phrase: no good as a line of its own.
        return lines.Any(l => l.Split(' ').Length < 2) ? null : lines;
    }

    // The words in that many lines, with the longest line as short as can be (ties: longer lines first).
    private static List<string> Balanced(string[] words, int lines)
    {
        if (lines <= 1 || words.Length < lines) return [string.Join(' ', words)];
        List<string>? best = null;
        var bestLongest = int.MaxValue;
        void Try(List<string> candidate)
        {
            var longest = candidate.Max(l => l.Length);
            if (longest < bestLongest)
            {
                bestLongest = longest;
                best = candidate;
            }
        }
        for (var a = 1; a < words.Length; a++)
        {
            if (lines == 2)
            {
                Try([string.Join(' ', words[..a]), string.Join(' ', words[a..])]);
                continue;
            }
            for (var b = a + 1; b < words.Length; b++)
                Try([string.Join(' ', words[..a]), string.Join(' ', words[a..b]), string.Join(' ', words[b..])]);
        }
        return best!;
    }

    // MARK: Size

    /// <summary>How wide an average letter of the font is, as a share of its size (measured for these two fonts).</summary>
    private static double LetterWidth(string font) => font == SerifFont ? 0.47 : 0.6;

    /// <summary>
    /// The statement's size: as big as the box allows for its longest line and its number of lines,
    /// within the look's range (never small: section 70's back-of-the-hall rule). The box also
    /// shrinks its text if a line is wider than guessed, so nothing is ever cut off.
    /// </summary>
    public static double StatementSize(IReadOnlyList<string> lines, string font, QuoteLayout layout)
    {
        var (width, height, smallest, largest) = layout == QuoteLayout.Full ? (1600.0, 460.0, 72.0, 124.0) : (1640.0, 180.0, 54.0, 80.0);
        var longest = Math.Max(1, lines.Count == 0 ? 1 : lines.Max(l => new StringInfo(l).LengthInTextElements));
        var byWidth = width / (LetterWidth(font) * longest);
        var byHeight = height / (Math.Max(1, lines.Count) * LineHeight);
        return Math.Round(Math.Clamp(Math.Min(byWidth, byHeight), smallest, largest));
    }

    /// <summary>The statement's line spacing: roomy, and never under 1.04 (Yoruba's tone marks need it, section 65).</summary>
    public const double LineHeight = 1.12;

    // MARK: The slide

    /// <summary>The card as a slide.</summary>
    public static Slide Build(QuoteCard card, Func<string> newId)
    {
        var full = card.Layout == QuoteLayout.Full;
        var text = card.Line.Text.Trim();
        var lines = Phrases(text, full ? 3 : 2);
        var statementText = string.Join('\n', lines);
        var font = StatementFont(statementText);
        var size = StatementSize(lines, font, card.Layout);
        var footer = Footer(card.Preacher, card.Line.Reference);
        var kicker = string.IsNullOrWhiteSpace(card.Line.Kicker) ? null : card.Line.Kicker.Trim();
        var emphasis = EmphasisRange(statementText, card.Line.Emphasis);

        var objects = new List<SlideObject>();
        var order = new List<string>();
        void Add(SlideObject o)
        {
            objects.Add(o);
            if (card.Still) o.AnimationSteps = null;
            else order.AddRange((o.AnimationSteps ?? []).Select(s => s.Id));
        }

        // The geometry: full screen centres everything on a 1920 × 1080 canvas; the lower third
        // sits on a soft dark band across the bottom, so it reads over a camera picture too.
        double kickerY, ruleY, statementY, statementH, footerY;
        if (full)
        {
            (kickerY, ruleY, statementY, statementH, footerY) = (232, 312, 340, 480, 846);
            // A soft warm light behind the words, drifting slowly (a blurred ellipse: nothing new to the format).
            Add(Shape(newId(), LightName, 260, 170, 1400, 740, Fill("#CDAE7224"), ellipse: true,
                effects: [new Effect { EffectKind = EffectKind.Blur, Radius = 180 }],
                steps:
                [
                    Step(newId(), AnimationKind.In, StepAnimation.Fade, AnimationTrigger.AfterPrevious, 0, 1.6, AnimationRamp.Out),
                    // An emphasis "move" goes out and comes back over its length: a long slow drift.
                    Step(newId(), AnimationKind.Emphasis, StepAnimation.Move, AnimationTrigger.WithPrevious, 0, 18, AnimationRamp.Both, dx: 120, dy: -36),
                ]));
        }
        else
        {
            // Inside the title-safe area: nothing lower than 5% from the bottom edge (y 1026).
            (kickerY, ruleY, statementY, statementH, footerY) = (722, 780, 792, 186, 980);
            Add(Shape(newId(), PlateName, 0, 680, 1920, 400, Gradient(90, (Plate + "00", 0), (Plate + "B8", 0.38), (Plate + "EB", 1)),
                steps: [Step(newId(), AnimationKind.In, StepAnimation.Fade, AnimationTrigger.AfterPrevious, 0, 0.6, AnimationRamp.Out)]));
        }

        if (kicker is not null)
        {
            Add(Label(newId(), KickerName, kicker, 160, kickerY, 1600, 56, full ? 34 : 28, SmallFont, Gold, tracking: 10, caps: true,
                steps: [Step(newId(), AnimationKind.In, StepAnimation.Move, AnimationTrigger.WithPrevious, 0.1, 0.7, AnimationRamp.Out, fade: true, dy: 10)]));
            Add(Shape(newId(), RuleName, 900, ruleY, 120, 2, Fill(Gold),
                steps: [Step(newId(), AnimationKind.In, StepAnimation.Wipe, AnimationTrigger.WithPrevious, 0.15, 0.6, AnimationRamp.Out, edge: AnimationEdge.Left)]));
        }

        // The statement: each phrase rises in turn; then the emphasis word comes into focus.
        var statement = Label(newId(), StatementName, statementText, full ? 160 : 140, statementY, full ? 1600 : 1640, statementH, size, font, Ink,
            lineHeight: LineHeight, shrink: true, shadow: new ObjectShadow { ColorHex = ShadowColour, BlurRadius = 30, OffsetY = 4 });
        if (emphasis is { } word)
            statement.StyleRuns = [new TextStyleRun { Line = word.Line, Column = word.Column, Length = word.Length, ColorHex = Gold }];
        var steps = new List<AnimationStep>();
        var ranges = AnimationRanges.WholeText(statementText);
        for (var i = 0; i < ranges.Count; i++)
        {
            // The gold word is left out of its phrase's rise (two steps on the same letters don't
            // add up: the later one alone would decide), so it can arrive on its own, last.
            var phrase = emphasis is { } gold && gold.Line == ranges[i].Line ? Without(ranges[i], gold) : [ranges[i]];
            steps.Add(Step(newId(), AnimationKind.In, StepAnimation.Move, AnimationTrigger.WithPrevious, i == 0 ? 0.2 : 0.22, 0.75, AnimationRamp.Out, fade: true, dy: 18,
                ranges: phrase));
        }
        if (emphasis is { } focus)
        {
            // Starts as the last phrase settles, so the gold word is the last thing to arrive.
            steps.Add(Step(newId(), AnimationKind.In, StepAnimation.Blur, AnimationTrigger.WithPrevious, 0.4, 0.6, AnimationRamp.Out, fade: true, amount: 14,
                ranges: [focus]));
        }
        statement.AnimationSteps = steps;
        Add(statement);

        if (footer is not null)
            Add(Label(newId(), FooterName, footer, 160, footerY, 1600, full ? 48 : 44, full ? 32 : 26, FooterFont, Soft, tracking: 2,
                steps: [Step(newId(), AnimationKind.In, StepAnimation.Fade, AnimationTrigger.WithPrevious, 0.2, 0.6, AnimationRamp.Out)]));

        return new Slide
        {
            Id = newId(), Name = $"{DesignName}: {Shorten(text)}", Objects = objects, Unthemed = true,
            AnimationOrder = card.Still || order.Count == 0 ? null : order,
            Transition = new Transition { TransitionKind = TransitionKind.Dissolve, DurationSeconds = 0.8 },
        };
    }

    // A line's range with a word's range taken out: the part before it and the part after it.
    private static List<AnimationRange> Without(AnimationRange line, AnimationRange word)
    {
        var parts = new List<AnimationRange>();
        if (word.Column > line.Column) parts.Add(new AnimationRange { Line = line.Line, Column = line.Column, Length = word.Column - line.Column });
        var end = line.Column + line.Length;
        var after = word.Column + word.Length;
        if (after < end) parts.Add(new AnimationRange { Line = line.Line, Column = after, Length = end - after });
        return parts.Count == 0 ? [line] : parts;
    }

    private static string Shorten(string text) => text.Length <= 40 ? text : text[..40].TrimEnd() + "…";

    /// <summary>
    /// Where the emphasis word is in the (line-broken) statement, as a range of characters
    /// (letters with their accents count as one, as the animation's ranges do). Its punctuation is
    /// left out, so a gold "you;" is gold "you" and an ivory ";". Null when the word isn't there.
    /// </summary>
    public static AnimationRange? EmphasisRange(string statement, string? emphasis)
    {
        if (string.IsNullOrWhiteSpace(emphasis)) return null;
        var wanted = Bare(emphasis.Trim());
        if (wanted.Length == 0) return null;
        var lines = statement.Split('\n');
        foreach (var range in AnimationRanges.Words(AnimationRanges.WholeText(statement), statement))
        {
            var info = new StringInfo(lines[range.Line]);
            var word = info.SubstringByTextElements(range.Column, range.Length);
            if (!string.Equals(Bare(word), wanted, StringComparison.OrdinalIgnoreCase)) continue;
            // The word without what's around it: count the punctuation at each end in characters.
            var elements = new StringInfo(word);
            var lead = 0;
            while (lead < elements.LengthInTextElements && !char.IsLetterOrDigit(elements.SubstringByTextElements(lead, 1)[0])) lead++;
            var trail = 0;
            while (trail < elements.LengthInTextElements - lead && !char.IsLetterOrDigit(elements.SubstringByTextElements(elements.LengthInTextElements - 1 - trail, 1)[0])) trail++;
            return new AnimationRange { Line = range.Line, Column = range.Column + lead, Length = range.Length - lead - trail };
        }
        return null;
    }

    private static string Bare(string word) => new string(word.Where(c => char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark).ToArray())
        .Normalize(System.Text.NormalizationForm.FormC);

    // MARK: Building blocks (the house looks' idiom, StarterPacks.Worship.cs)

    private static ObjectFill Fill(string hex) => new() { FillKind = FillKind.Solid, ColorHex = hex };

    private static ObjectFill Gradient(double angle, params (string Hex, double At)[] stops) => new()
    {
        FillKind = FillKind.LinearGradient, GradientAngleDegrees = angle,
        GradientStops = [.. stops.Select(s => new GradientStop { ColorHex = s.Hex, Position = s.At })],
    };

    private static SlideObject Shape(string id, string name, double x, double y, double w, double h, ObjectFill fill, bool ellipse = false,
        List<Effect>? effects = null, List<AnimationStep>? steps = null) => new()
    {
        Id = id, ObjectKind = SlideObjectKind.Shape, Name = name, Text = "", X = x, Y = y, Width = w, Height = h,
        ShapeKind = ellipse ? ShapeKind.Ellipse : ShapeKind.Rectangle, Fill = fill, Effects = effects,
        AnimationSteps = steps is { Count: > 0 } ? steps : null,
    };

    private static SlideObject Label(string id, string name, string text, double x, double y, double w, double h, double size, string font, string color,
        double tracking = 0, bool caps = false, double lineHeight = 1.1, bool shrink = false, ObjectShadow? shadow = null, List<AnimationStep>? steps = null) => new()
    {
        Id = id, ObjectKind = SlideObjectKind.Text, Name = name, Text = text, X = x, Y = y, Width = w, Height = h,
        TextStyle = new TextStyle
        {
            FontName = font, FontSize = size, ColorHex = color, Tracking = tracking, LineHeightMultiple = Math.Max(lineHeight, 1.04),
            HorizontalAlignment = TextHorizontalAlignment.Center, VerticalAlignment = TextVerticalAlignment.Middle,
            TextTransform = caps ? TextTransform.Uppercase : null,
            AutoShrink = shrink ? true : null, MinFontSize = shrink ? Math.Round(size * 0.6) : null, Shadow = shadow,
            // Each line is one phrase on purpose: keep it whole rather than wrap it (shrinking a little first).
            KeepLinesWhole = shrink ? true : null,
            InsetLeft = 0, InsetRight = 0,
        },
        AnimationSteps = steps is { Count: > 0 } ? steps : null,
    };

    private static AnimationStep Step(string id, AnimationKind kind, StepAnimation animation, AnimationTrigger trigger, double delay, double duration,
        AnimationRamp ramp, bool? fade = null, AnimationEdge? edge = null, double? dx = null, double? dy = null, double? amount = null,
        List<AnimationRange>? ranges = null) => new()
    {
        Id = id, Kind = kind, Animation = animation, Trigger = trigger, DelaySeconds = delay, DurationSeconds = duration, Ramp = ramp,
        WithFade = fade, Edge = edge, OffsetX = dx ?? (dy is null ? null : 0), OffsetY = dy ?? (dx is null ? null : 0), Amount = amount,
        Ranges = ranges?.Select(r => new AnimationRange { Line = r.Line, Column = r.Column, Length = r.Length }).ToList(),
    };
}
