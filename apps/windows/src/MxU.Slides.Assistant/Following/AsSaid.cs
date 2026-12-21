using System.Text.RegularExpressions;
using MxU.Slides.Assistant.Spotting;
using MxU.Slides.Core.Scripture;
using MxU.Slides.Core.Sermon;

namespace MxU.Slides.Assistant.Following;

/// <summary>
/// Phase 22, the <b>As said</b> wording (the default, offline): the preacher's own words, trimmed
/// into a short, weighty line for a Quote card. It never adds a word. The rules, in order:
/// <list type="number">
/// <item>A Bible reference said with the point is kept, for the small line beneath the card, and
/// its clause ("as Romans 8:28 says") comes out of the statement.</item>
/// <item>Fillers come out: "you know", "amen", "I want you to (know that)", "let me tell you",
/// "hallelujah", and words of address ("church", "listen", "somebody") at the edge of a clause.</item>
/// <item>A word or short phrase said twice in a row is kept once ("grace, grace" → "grace").</item>
/// <item>One clause: the first full sentence, cut at a clause boundary when it runs long. Two
/// halves joined by a semicolon or set in contrast stay together when they fit.</item>
/// <item>Ideally 6–14 words, never more than 18. Sentence case, a full stop, no exclamation marks,
/// nothing trailing ("right?", "okay").</item>
/// <item>One emphasis word for the look to light: the strongest word, preferring the Kingdom words
/// a preacher builds a line on (grace, glory, purpose, altar…) and the second half of a contrast.</item>
/// </list>
/// Pure and deterministic: the same words always give the same line.
/// </summary>
public static partial class AsSaid
{
    /// <summary>The longest line a card takes, in words.</summary>
    public const int MostWords = 18;

    /// <summary>A line longer than this is cut at a clause boundary if it can be.</summary>
    public const int IdealWords = 14;

    /// <summary>The preacher's words as a card's line, with its emphasis word and any reference said with it.</summary>
    public static QuoteLine Trim(string heard, Bible? bible = null, string? kicker = null)
    {
        var text = Space().Replace(heard.ReplaceLineEndings(" "), " ").Trim();

        // 1. A reference said with the point: kept beneath, out of the statement.
        string? reference = null;
        if (bible is not null && SpokenScripture.Find(text, bible).FirstOrDefault() is { } found)
        {
            reference = found.Reference.Display;
            var clauses = ClauseSplit().Split(text).Where(c => c.Trim().Length > 0).ToList();
            var kept = clauses.Where(c => SpokenScripture.Find(c, bible).Count == 0).ToList();
            if (kept.Count > 0 && kept.Sum(c => c.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length) >= 3)
                text = string.Join(" ", kept.Select(c => c.Trim()));
        }

        // 2. Fillers anywhere, then words of address at a clause's edge.
        text = Filler().Replace(text, " ").Trim();
        text = Address().Replace(text, "$1");
        text = Space().Replace(text, " ").Trim(' ', ',', ';', ':');

        // 3. Said twice in a row: once.
        text = Twice().Replace(text, "$1");
        text = TwiceWord().Replace(text, "$1");

        // 4. One sentence: the first with something to say (a lead-in like "So here it is." is passed over).
        var sentence = Sentences(text).FirstOrDefault(s => SermonWords.Keys(s).Count >= 2) ?? text;
        sentence = Lead().Replace(sentence.Trim(), "");
        sentence = Trail().Replace(sentence, "");
        sentence = OneClause(sentence);

        // 5. Tidy: no exclamation, sentence case, a full stop.
        sentence = sentence.Replace("!", "", StringComparison.Ordinal).Trim(' ', ',', ';', ':', '-', '—', '.');
        sentence = Space().Replace(BeforeStop().Replace(sentence, "$1"), " ").Trim(' ', ',', ';', ':', '-', '—', '.');
        sentence = SentenceCase(sentence);
        if (sentence.Length > 0 && !sentence.EndsWith('?')) sentence += ".";
        return new QuoteLine(sentence, EmphasisOf(sentence), kicker, reference);
    }

    /// <summary>The sentences of a text (a "." between digits, as in 8.28, doesn't end one).</summary>
    private static List<string> Sentences(string text) =>
        [.. SentenceEnd().Split(text).Select(s => s.Trim()).Where(s => s.Length > 0)];

    // Long: keep whole clauses from the start while they fit the ideal length; a contrast ("not… but…",
    // "x; y") is kept whole when it fits the most. Still too long: cut at the most words.
    private static string OneClause(string sentence)
    {
        var words = sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length <= IdealWords) return sentence;
        if (words.Length <= MostWords && (sentence.Contains(';', StringComparison.Ordinal) || Contrast().IsMatch(sentence))) return sentence;
        var pieces = ClauseCut().Split(sentence).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        var kept = new List<string>();
        var count = 0;
        foreach (var piece in pieces)
        {
            var n = piece.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            if (kept.Count > 0 && count + n > IdealWords) break;
            kept.Add(piece);
            count += n;
        }
        var joined = string.Join(" ", kept).Trim(' ', ',', ';');
        var left = joined.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (left.Length <= MostWords && left.Length >= 4) return joined;
        // No clause to cut at: the first words, without a dangling "and" or "the" at the end.
        var cut = words.Take(IdealWords).ToList();
        while (cut.Count > 4 && Dangling.Contains(cut[^1].Trim(',', ';').ToLowerInvariant())) cut.RemoveAt(cut.Count - 1);
        return string.Join(' ', cut);
    }

    private static readonly HashSet<string> Dangling = new(StringComparer.Ordinal)
        { "and", "or", "but", "the", "a", "an", "of", "to", "in", "with", "for", "that", "so", "your", "my", "our", "is", "are" };

    private static string SentenceCase(string text)
    {
        if (text.Length == 0) return text;
        var words = text.Split(' ');
        for (var i = 0; i < words.Length; i++)
        {
            var w = words[i];
            var letters = w.Where(char.IsLetter).ToArray();
            // A shouted word (the recognizer's capitals) is set in lower case, but not "I" or "GOD" → "God".
            if (letters.Length > 1 && letters.All(char.IsUpper))
                words[i] = Proper.Contains(new string(letters).ToLowerInvariant()) ? char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant() : w.ToLowerInvariant();
        }
        var result = string.Join(' ', words);
        return char.ToUpperInvariant(result[0]) + result[1..];
    }

    private static readonly HashSet<string> Proper = new(StringComparer.Ordinal) { "god", "jesus", "christ", "lord", "spirit", "holy" };

    // MARK: The emphasis word

    /// <summary>
    /// The words a preacher builds a line on. One of them in the line is the first choice for the
    /// gold word. Taken from how such lines are written, not from any one preacher.
    /// </summary>
    public static readonly IReadOnlySet<string> KingdomWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "grace", "glory", "purpose", "altar", "capacity", "encounter", "destiny", "faith", "favour", "favor", "mercy", "power",
        "kingdom", "presence", "spirit", "obedience", "covenant", "worship", "prayer", "word", "cross", "blood", "fire", "oil",
        "anointing", "wisdom", "truth", "love", "hope", "peace", "joy", "righteousness", "holiness", "honour", "honor", "humility",
        "sacrifice", "seed", "harvest", "vision", "calling", "assignment", "light", "life", "freedom", "victory", "rest", "identity",
        "intimacy", "revelation", "sonship", "inheritance", "promise", "servant", "heart", "trust", "patience", "character", "discipline",
    };

    // Words that never take the gold: time words and empty nouns.
    private static readonly HashSet<string> Weak = new(StringComparer.OrdinalIgnoreCase)
    {
        "today", "tomorrow", "yesterday", "always", "never", "something", "everything", "nothing", "anything", "people", "everyone",
        "someone", "anyone", "really", "because", "through", "about", "before", "after", "where", "there", "their", "these", "those",
        "would", "could", "should", "every", "other", "another", "until", "while", "being", "going", "thing", "things", "morning", "again",
    };

    /// <summary>The line's strongest word, as written in it; null for a line with none.</summary>
    public static string? EmphasisOf(string line)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string? best = null;
        var bestScore = double.MinValue;
        for (var i = 0; i < words.Length; i++)
        {
            var word = words[i].Trim(',', ';', ':', '.', '?', '!', '"', '“', '”', '‘', '’', '(', ')');
            var bare = SermonWords.Words(word) is [var only] ? only : "";
            var kingdom = KingdomWords.Contains(bare) || bare.EndsWith('s') && KingdomWords.Contains(bare[..^1]);
            if (bare.Length < (kingdom ? 3 : 4) || SermonWords.IsStop(bare) || Weak.Contains(bare)) continue;
            var score = (kingdom ? 3 : 0) + Math.Min(bare.Length, 10) / 10.0 + 0.5 * i / Math.Max(1, words.Length - 1);
            if (score > bestScore)
            {
                bestScore = score;
                best = word;
            }
        }
        return best;
    }

    // MARK: Patterns

    [GeneratedRegex(@"\s+")]
    private static partial Regex Space();

    // " ," → ",": a space left before punctuation where a filler came out.
    [GeneratedRegex(@"\s+([,;:.?])")]
    private static partial Regex BeforeStop();

    [GeneratedRegex(@"(?<=[,;])\s+|(?<=[.!?])\s+(?=\D)")]
    private static partial Regex ClauseSplit();

    [GeneratedRegex(@"(?<=[.!?])(?!\d)\s*")]
    private static partial Regex SentenceEnd();

    [GeneratedRegex(@"(?<=[,;:])\s+(?=(?:and|but|so|because|which|that)\b)|(?<=;)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex ClauseCut();

    [GeneratedRegex(@"\b(?:not|never)\b.*\b(?:but|rather)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Contrast();

    [GeneratedRegex(@",?\s*\b(?:you\s+know(?:\s+what)?|you\s+see|i\s+tell\s+you|i'?m\s+telling\s+you|let\s+me\s+tell\s+you(?:\s+(?:something|this))?|i\s+want\s+you\s+to\s+(?:know|understand|see|hear|get\s+this|realise|realize)(?:\s+(?:this|that))?|i\s+want\s+you\s+to|can\s+i\s+get\s+an\s+amen|say\s+amen|amen|hallelujah|come\s+on|uh|um|okay)\b[,!.?]?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Filler();

    // "church", "listen", "somebody", "my friend", "beloved", "people of God" at the start or end of a clause.
    [GeneratedRegex(@"(^|[,;.!?]\s*)(?:listen(?:\s+to\s+me)?|hear\s+me(?:\s+(?:well|now|clearly))?|church|somebody|my\s+friends?|beloved|people\s+of\s+god|saints)\s*(?:[,!.]|$)\s*|\s*,\s*(?:church|beloved|saints|my\s+friends?|somebody)(?=\s*[.!?,]|\s*$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Address();

    // A phrase of two to four words said twice in a row ("you are, you are blessed").
    [GeneratedRegex(@"\b(\w+(?:\s+\w+){1,3})[,.]?\s+\1\b,?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Twice();

    [GeneratedRegex(@"\b(\w+)(?:[,.]?\s+\1\b)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TwiceWord();

    [GeneratedRegex(@"^(?:(?:and|so|but|now|well|(?:that|this)\s+is\s+why|that|see|look|because\s+of\s+this|here\s+it\s+is|remember)\b[\s,]*)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Lead();

    [GeneratedRegex(@"[\s,]*(?:\b(?:right|okay|amen|you\s+know|in\s+jesus'?\s+name)\b[\s?!.,]*)+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Trail();
}
