using System.Globalization;
using System.Text;

namespace MxU.Slides.Assistant.Following;

/// <summary>
/// Phase 22: words as the sermon follower compares them. Everything is done on this PC with plain
/// rules, no AI: lower case, no punctuation, a light stemming (so "positions", "positioned" and
/// "positioning" are one word), the little words that carry no meaning left out, and numbers read
/// whether they're said ("two", "second", "secondly") or written ("2").
/// </summary>
public static class SermonWords
{
    /// <summary>The words of a sentence, lower case, without punctuation ("God's" → "gods").</summary>
    public static List<string> Words(string text)
    {
        var words = new List<string>();
        var current = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormC))
        {
            if (char.IsLetterOrDigit(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) current.Append(char.ToLowerInvariant(c));
            else if (c is '\'' or '’') continue; // "it's" → "its", "God's" → "gods"
            else Flush();
        }
        Flush();
        return words;

        void Flush()
        {
            if (current.Length > 0) words.Add(current.ToString());
            current.Clear();
        }
    }

    /// <summary>
    /// A light stem: common endings cut, so two forms of a word compare equal. Deliberately simple
    /// (no dictionary): it only has to make the same word look the same on both sides.
    /// </summary>
    public static string Stem(string word)
    {
        if (word.Length <= 3 || !word.All(char.IsAsciiLetterLower)) return word;
        // British and American spelling meet: "honour" and "honor" (Whisper writes the American).
        if (word.Length >= 6 && word.EndsWith("our", StringComparison.Ordinal)) return word[..^3] + "or";
        if (word.Length >= 7 && word.EndsWith("ours", StringComparison.Ordinal)) return word[..^4] + "or";
        foreach (var (ending, keep) in Endings)
        {
            if (word.Length - ending.Length < 3 || !word.EndsWith(ending, StringComparison.Ordinal)) continue;
            var stem = word[..^ending.Length] + keep;
            // "running" → "runn" → "run"
            if (stem.Length >= 4 && stem[^1] == stem[^2] && stem[^1] is not ('l' or 's' or 'e')) stem = stem[..^1];
            return stem;
        }
        return word;
    }

    // Longest first. "ies" → "y" so "mercies" and "mercy" meet.
    private static readonly (string Ending, string Keep)[] Endings =
    [
        ("ingly", ""), ("fulness", "ful"), ("ness", ""), ("ments", ""), ("ment", ""), ("ations", "ate"), ("ation", "ate"),
        ("ies", "y"), ("ied", "y"), ("ing", ""), ("edly", ""), ("ed", ""), ("ly", ""), ("es", ""), ("s", ""), ("e", ""),
    ];

    /// <summary>Words that carry no meaning of their own (and a preacher's fillers), left out of every comparison.</summary>
    public static bool IsStop(string word) => Stops.Contains(word);

    private static readonly HashSet<string> Stops = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "and", "or", "but", "so", "if", "of", "to", "in", "on", "at", "by", "for", "with", "from", "into", "onto", "as",
        "is", "are", "was", "were", "be", "been", "being", "am", "its", "it", "this", "that", "these", "those", "there", "here",
        "i", "me", "my", "we", "us", "our", "you", "your", "yours", "he", "him", "his", "she", "her", "they", "them", "their",
        "do", "does", "did", "have", "has", "had", "will", "would", "shall", "should", "can", "could", "may", "might", "must",
        "not", "no", "yes", "all", "some", "any", "every", "very", "just", "also", "then", "than", "when", "what", "which", "who",
        "how", "why", "where", "up", "down", "out", "about", "over", "only", "even", "more", "most", "much", "many", "now",
        "amen", "church", "okay", "ok", "oh", "um", "uh", "yeah", "well", "know", "listen", "say", "said", "tell", "come", "lets",
        "im", "youre", "thats", "dont", "doesnt", "isnt", "aint", "gonna", "wanna", "really", "thing", "things", "somebody",
        "point", "number", "first", "second", "third", "fourth", "fifth", "next", "last", "firstly", "secondly", "thirdly", "finally",
    };

    /// <summary>The meaningful stems of a sentence, in the order said.</summary>
    public static List<string> Keys(string text) => [.. Words(text).Where(w => !IsStop(w)).Select(Stem).Where(s => s.Length > 1 && !IsStop(s))];

    /// <summary>A number said as a word or written ("two", "second", "secondly", "2", "2nd"), or null.</summary>
    public static int? Number(string word)
    {
        if (int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return n;
        if (word.Length > 2 && int.TryParse(word[..^2], NumberStyles.None, CultureInfo.InvariantCulture, out n) && word[^2..] is "st" or "nd" or "rd" or "th") return n;
        return Numbers.TryGetValue(word, out var known) ? known : null;
    }

    private static readonly Dictionary<string, int> Numbers = new(StringComparer.Ordinal)
    {
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10,
        ["first"] = 1, ["second"] = 2, ["third"] = 3, ["fourth"] = 4, ["fifth"] = 5, ["sixth"] = 6, ["seventh"] = 7, ["eighth"] = 8, ["ninth"] = 9, ["tenth"] = 10,
        ["firstly"] = 1, ["secondly"] = 2, ["thirdly"] = 3, ["fourthly"] = 4, ["fifthly"] = 5, ["sixthly"] = 6,
    };
}
