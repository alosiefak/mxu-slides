namespace MxU.Slides.Assistant.Following;

/// <summary>A point from the preacher's notes: its number among the points, its words, and the slide it is on.</summary>
public sealed record SermonPoint(int Number, string Text, string Key);

/// <summary>
/// A point heard. <paramref name="Confidence"/> (0–1) is kept for the log and for "auto-show when
/// sure"; the operator never sees it as a number. <paramref name="Strong"/> means the words
/// themselves matched well (a number said alone is never strong).
/// </summary>
public sealed record PointHeard(SermonPoint Point, double Confidence, bool Strong, string Why, TimeSpan At);

/// <summary>
/// Phase 22, <b>Follow the sermon</b>: listens to what the recognizer heard and says when the
/// preacher reaches one of the points in their notes. On this PC, with no AI and no internet.
/// <para>How a point is recognised, and why:</para>
/// <list type="bullet">
/// <item><b>Key words, weighted.</b> Each point's meaningful words (stems, SermonWords) are looked
/// for in the last 30 seconds of speech. A word in only one point counts for more than a word in
/// several (God, faith…), so the words that tell the points apart decide.</item>
/// <item><b>Order, loosely.</b> The longest run of the point's words heard in the same order
/// (a longest common subsequence) adds to the score, so a reworded point with the same words still
/// matches, and the same words scattered through other talk count for less.</item>
/// <item><b>Numbers.</b> "Point two", "my second point", "number three" said aloud flag that
/// point at once; a bare "secondly" only helps the second point's words.</item>
/// <item><b>Skipped and reordered points</b> are fine: every point not yet shown is a candidate
/// all the time, not just the next one.</item>
/// <item><b>Everyday talk is guarded against:</b> at least three of a point's key words must be
/// heard (all of them for a short point), and the best point must clearly beat the second best.</item>
/// </list>
/// Not thread-safe: the app calls it on the UI thread only.
/// </summary>
public sealed class PointMatcher
{
    /// <summary>A point is offered from this score.</summary>
    public const double FlagAt = 0.6;

    /// <summary>From this score (with enough words matched) a match counts as sure, for auto-show.</summary>
    public const double StrongAt = 0.85;

    /// <summary>How long heard words are remembered: a point can be said over a few sentences.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    private const int MostWords = 70;

    private sealed record Target(SermonPoint Point, List<string> Keys, Dictionary<string, double> Weights);

    private readonly List<Target> targets;
    private readonly HashSet<string> done = new(StringComparer.Ordinal);
    private readonly List<(string Key, TimeSpan At)> heard = [];

    public PointMatcher(IReadOnlyList<SermonPoint> points)
    {
        var keys = points.Select(p => Distinct(SermonWords.Keys(p.Text))).ToList();
        // How many points each word is in: a word every point shares tells them apart least.
        var spread = keys.SelectMany(k => k.Distinct()).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
        targets = [.. points.Select((p, i) => new Target(p, keys[i], keys[i].Distinct().ToDictionary(k => k, k => 1.0 / spread[k])))];
    }

    /// <summary>The points, in the order given.</summary>
    public IReadOnlyList<SermonPoint> Points => [.. targets.Select(t => t.Point)];

    /// <summary>A point that is on screen (or was offered) is no longer looked for.</summary>
    public void Done(string key) => done.Add(key);

    /// <summary>True when the point has been offered or shown.</summary>
    public bool IsDone(string key) => done.Contains(key);

    /// <summary>Scores of every point still looked for, for the log and the tests.</summary>
    public IReadOnlyList<(SermonPoint Point, double Score, int Matched)> Scores() =>
        [.. targets.Where(t => !done.Contains(t.Point.Key)).Select(t => (t.Point, Score(t, out var matched), matched))];

    /// <summary>
    /// Takes in a sentence the recognizer heard at <paramref name="at"/> (time since listening
    /// started), and returns the point it reached, if any. A point is offered once.
    /// </summary>
    public PointHeard? Hear(string text, TimeSpan at)
    {
        var words = SermonWords.Words(text);
        foreach (var word in words.Where(w => !SermonWords.IsStop(w)))
        {
            var key = SermonWords.Stem(word);
            if (key.Length > 1 && !SermonWords.IsStop(key)) heard.Add((key, at));
        }
        heard.RemoveAll(h => at - h.At > Window);
        if (heard.Count > MostWords) heard.RemoveRange(0, heard.Count - MostWords);

        var (said, bare) = NumberSaid(words);
        var scored = new List<(Target Target, double Score, int Matched, string Why)>();
        foreach (var target in targets.Where(t => !done.Contains(t.Point.Key)))
        {
            var score = Score(target, out var matched);
            var why = $"{matched} of {target.Keys.Distinct().Count()} key words";
            if (bare == target.Point.Number && score > 0.25)
            {
                score = Math.Min(1, score + 0.15);
                why += $", and \"{Ordinal(target.Point.Number)}\"";
            }
            if (said == target.Point.Number)
            {
                // "Point two" said outright: offered even before its words come.
                score = Math.Max(score, 0.72);
                why = $"\"point {target.Point.Number}\" said, {why}";
            }
            scored.Add((target, score, matched, why));
        }
        if (scored.Count == 0) return null;
        scored.Sort((a, b) => b.Score.CompareTo(a.Score));
        var best = scored[0];
        var enough = best.Matched >= Math.Min(3, best.Target.Keys.Distinct().Count()) || said == best.Target.Point.Number
            || bare == best.Target.Point.Number && best.Matched >= 2;
        var clear = scored.Count == 1 || best.Score - scored[1].Score >= 0.08 || best.Score >= StrongAt;
        if (best.Score < FlagAt || !enough || !clear) return null;

        done.Add(best.Target.Point.Key);
        heard.Clear(); // the next point starts afresh, so one point's words don't help its neighbour
        var strong = best.Score >= StrongAt && best.Matched >= Math.Min(4, best.Target.Keys.Distinct().Count());
        return new PointHeard(best.Target.Point, Math.Round(best.Score, 2), strong, best.Why, at);
    }

    // The point's score against the words heard lately: weighted key words found, and how many in order.
    private double Score(Target target, out int matched)
    {
        matched = 0;
        if (target.Keys.Count == 0) return 0;
        var present = heard.Select(h => h.Key).ToHashSet(StringComparer.Ordinal);
        double found = 0, all = 0;
        foreach (var (key, weight) in target.Weights)
        {
            all += weight;
            if (!present.Contains(key)) continue;
            found += weight;
            matched++;
        }
        var coverage = all == 0 ? 0 : found / all;
        var inOrder = Lcs(target.Keys, heard.Select(h => h.Key).ToList()) / (double)target.Keys.Count;
        // A short point must be heard whole and in order: two words appear together by chance.
        if (target.Weights.Count <= 2 && inOrder < 1) return Math.Min(coverage, inOrder) * 0.5;
        return 0.7 * coverage + 0.3 * inOrder;
    }

    // "point two", "point number two", "number two", "my second point", "the third point" (said);
    // "secondly", "thirdly" (bare: weaker, since "secondly" is common in talk).
    private static (int? Said, int? Bare) NumberSaid(List<string> words)
    {
        int? said = null, bare = null;
        for (var i = 0; i < words.Count; i++)
        {
            var w = words[i];
            var next = i + 1 < words.Count ? words[i + 1] : null;
            var after = i + 2 < words.Count ? words[i + 2] : null;
            if (w == "point" && next is not null && SermonWords.Number(next == "number" ? after ?? "" : next) is { } n) said = n;
            else if (w == "number" && next is not null && SermonWords.Number(next) is { } m && i > 0 && words[i - 1] is "point" or "and" or "my" or "is" or "at" or "to") said ??= m;
            else if (w == "number" && i == 0 && next is not null && SermonWords.Number(next) is { } first) said ??= first;
            else if (w is "my" or "the" or "our" && next is not null && SermonWords.Number(next) is { } o && next.Length > 3 && after == "point") said = o;
            else if (w.EndsWith("ly", StringComparison.Ordinal) && SermonWords.Number(w) is { } b) bare = b;
        }
        return (said, bare);
    }

    private static string Ordinal(int n) => n switch { 1 => "firstly", 2 => "secondly", 3 => "thirdly", _ => $"point {n}" };

    private static List<string> Distinct(List<string> keys)
    {
        // A word said twice in a row in the notes counts once.
        var list = new List<string>();
        foreach (var k in keys)
            if (list.Count == 0 || list[^1] != k) list.Add(k);
        return list;
    }

    private static int Lcs(List<string> a, List<string> b)
    {
        if (a.Count == 0 || b.Count == 0) return 0;
        var row = new int[b.Count + 1];
        for (var i = 1; i <= a.Count; i++)
        {
            var diagonal = 0;
            for (var j = 1; j <= b.Count; j++)
            {
                var above = row[j];
                row[j] = a[i - 1] == b[j - 1] ? diagonal + 1 : Math.Max(row[j], row[j - 1]);
                diagonal = above;
            }
        }
        return row[b.Count];
    }
}
