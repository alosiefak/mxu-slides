using System.Text.RegularExpressions;

namespace MxU.Slides.Assistant.Following;

/// <summary>A sentence the preacher marked out loud as a point: offered as a draft card, never shown by itself.</summary>
/// <param name="Heard">The words that followed the marker (or the phrase said three times), as heard.</param>
/// <param name="Marker">What marked it ("my second point", "write this down", "said three times").</param>
/// <param name="Number">The point's number when the marker said one.</param>
public sealed record MarkedPoint(string Heard, string Marker, int? Number, TimeSpan At);

/// <summary>
/// Phase 22, <b>points the preacher marks out loud</b>, for a sermon with no notes. Preachers
/// signal the lines they want remembered: "my first point", "secondly", "write this down", "say it
/// with me", "here is the point", "the lesson is", "note this", "hear me", or a phrase said three
/// times. The sentence that follows becomes a draft in a side list, with Use, Edit and Dismiss.
/// Nothing is shown without a person pressing Use. Plain rules on this PC, no AI.
/// <para>
/// A marker at the end of a sentence ("Write this down.") waits up to 12 seconds for the next
/// sentence, which is then the point. Not thread-safe: the app calls it on the UI thread.
/// </para>
/// </summary>
public sealed partial class PointMarkers
{
    /// <summary>How long a marker with nothing after it waits for the next sentence.</summary>
    public static readonly TimeSpan WaitForWords = TimeSpan.FromSeconds(12);

    /// <summary>A repeated phrase counts when said this many times within a minute.</summary>
    public const int RepeatTimes = 3;

    private (string Marker, int? Number, TimeSpan At)? waiting;
    private readonly List<(string Word, TimeSpan At)> recent = [];
    private readonly HashSet<string> offered = new(StringComparer.Ordinal);

    /// <summary>Takes in a sentence heard; returns a marked point when one is complete.</summary>
    public MarkedPoint? Hear(string text, TimeSpan at)
    {
        text = text.Trim();
        if (text.Length == 0) return null;
        var repeated = Repeated(text, at);

        if (waiting is { } wait && at - wait.At <= WaitForWords && Words(text) >= 4 && Marker().Match(text) is not { Success: true })
        {
            waiting = null;
            return Offer(new MarkedPoint(FirstSentence(text), wait.Marker, wait.Number, at));
        }
        waiting = null;

        if (Marker().Match(text) is { Success: true } match)
        {
            var label = match.Value.Trim().TrimEnd(',', ':', '.', '!', '-', '—').Trim();
            var number = Number(match);
            var rest = FirstSentence(text[(match.Index + match.Length)..]);
            if (Words(rest) >= 4) return Offer(new MarkedPoint(rest, label, number, at));
            waiting = (label, number, at);
            return null;
        }
        return repeated is null ? null : Offer(new MarkedPoint(repeated, $"said {RepeatTimes} times", null, at));
    }

    private MarkedPoint? Offer(MarkedPoint point)
    {
        var key = string.Join(' ', SermonWords.Keys(point.Heard));
        if (key.Length == 0 || !offered.Add(key)) return null;
        return point;
    }

    // The words up to the end of the first sentence, with the little joining words a marker leaves ("is", "that").
    private static string FirstSentence(string text)
    {
        var rest = text.TrimStart(' ', ',', ':', ';', '.', '-', '—', '!');
        rest = Joiner().Replace(rest, "");
        var end = rest.IndexOfAny(['.', '!', '?']);
        // "3:16" and "Romans 8.28" aren't the end of a sentence.
        while (end > 0 && end + 1 < rest.Length && char.IsDigit(rest[end + 1]) && char.IsDigit(rest[end - 1])) end = rest.IndexOfAny(['.', '!', '?'], end + 1);
        return (end < 0 ? rest : rest[..(end + 1)]).Trim();
    }

    private static int Words(string text) => SermonWords.Words(text).Count;

    private static int? Number(Match match)
    {
        foreach (var word in SermonWords.Words(match.Value))
            if (SermonWords.Number(word) is { } n) return n;
        return null;
    }

    // A phrase of three to eight words said three times in the last minute ("He is able. He is able. He is able.").
    private string? Repeated(string text, TimeSpan at)
    {
        recent.AddRange(SermonWords.Words(text).Select(w => (w, at)));
        recent.RemoveAll(r => at - r.At > TimeSpan.FromSeconds(60));
        if (recent.Count > 120) recent.RemoveRange(0, recent.Count - 120);
        var words = recent.Select(r => r.Word).ToList();
        for (var size = 8; size >= 3; size--)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i + size <= words.Count; i++)
            {
                var gram = words.GetRange(i, size);
                if (gram.Count(w => !SermonWords.IsStop(w)) < 2) continue;
                var key = string.Join(' ', gram);
                counts[key] = counts.GetValueOrDefault(key) + 1;
                if (counts[key] >= RepeatTimes)
                {
                    recent.Clear(); // heard: don't offer it again from the same words
                    return char.ToUpperInvariant(key[0]) + key[1..] + ".";
                }
            }
        }
        return null;
    }

    [GeneratedRegex(@"\b(?:(?:my|the|our)\s+(?:first|second|third|fourth|fifth|sixth|seventh|next|last|final)\s+point(?:\s+(?:is|this\s+morning|today|tonight))?|point\s+(?:number\s+)?(?:one|two|three|four|five|six|seven|[1-9])|number\s+(?:one|two|three|four|five|six|seven)|firstly|secondly|thirdly|fourthly|fifthly|write\s+(?:this|it|that)\s+down|say\s+(?:it|this)\s+with\s+me|here(?:'s|’s|\s+is)\s+the\s+point|the\s+(?:lesson|point|truth|principle|key)\s+(?:here\s+)?is(?:\s+this)?|note\s+this|(?<!\b(?:can|could|do|if|can't|cannot)\s+(?:you|they|everyone|everybody|y'all)\s+)hear\s+me(?:\s+(?:well|now|clearly))?)\b[\s,:;.!—-]*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Marker();

    [GeneratedRegex(@"^(?:(?:that|is|this|it\s+is)\b[\s,:]*)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Joiner();
}
