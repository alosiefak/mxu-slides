using System.Text.Json;
using MxU.Slides.Core.Sermon;

namespace MxU.Slides.Assistant.Following;

/// <summary>
/// Phase 22, <b>Distil</b> (opt-in, needs the assistant): asks Claude to put ONE heard point into
/// the house style for Quote cards. Only when the operator presses Distil on a card.
/// <list type="bullet">
/// <item>Only the text of that one point is sent: never sound, never the transcript, never the
/// notes. A sentence that names someone to pray for is not sent at all (PrayerPrivacy).</item>
/// <item>The style is described, not borrowed: no real preacher is named and the model is never
/// asked to write like anyone.</item>
/// <item>The answer is checked: it must be short, carry no exclamation marks, keep a reference
/// the preacher said, and use the preacher's own words for most of what it says. A line that
/// brings in ideas that weren't said is refused, and the card keeps its As-said wording.</item>
/// </list>
/// The operator can still edit the line, the emphasis word and the label afterwards.
/// </summary>
public static class PointDistil
{
    /// <summary>The house style, for the request and for anyone reading the code.</summary>
    public const string HouseStyle =
        """
        You turn one point from a live sermon into the line for a quote card shown on the church's screens.
        House style:
        - One principle per card, stated as a timeless truth in the present tense.
        - 6 to 14 words. Short and rhythmic; often two halves in contrast or in parallel, joined by a semicolon.
        - Use the Kingdom vocabulary the preacher actually used (for example grace, glory, purpose, altar, capacity, encounter, destiny). Add no clichés.
        - No exclamation marks, no emojis, no quotation marks.
        - Never add an idea the preacher did not say. Keep any Bible reference they said, in "reference".
        - Write in plain English. Do not imitate any particular person.
        Return the line, ONE emphasis word taken from the line (its strongest noun or verb), and an optional kicker of 2 to 5 words (such as "Point two" or a short theme).
        """;

    public static string Schema => JsonSerializer.Serialize(new
    {
        type = "object",
        properties = new
        {
            line = new { type = "string" },
            emphasis = new { type = "string" },
            kicker = new { type = "string" },
            reference = new { type = "string" },
        },
        required = new[] { "line", "emphasis" },
        additionalProperties = false,
    });

    /// <summary>The request for one point, or null (with the reason) when it may not be sent.</summary>
    public static AssistantRequest? Request(string point, out string? refused)
    {
        var text = point.ReplaceLineEndings(" ").Trim();
        refused = null;
        if (text.Length == 0)
        {
            refused = "There are no words to distil.";
            return null;
        }
        if (PrayerPrivacy.Strip([text]).Withheld.Count > 0)
        {
            refused = "This point names someone to pray for, so it was not sent. Edit it by hand.";
            return null;
        }
        return new AssistantRequest
        {
            Feature = "Distil a sermon point",
            Instructions = HouseStyle,
            Ask = text,
            Schema = Schema,
            Effort = AssistantEffort.Low,
            Limit = TimeSpan.FromSeconds(25),
        };
    }

    /// <summary>
    /// The distilled line, checked; null (with the reason) when the reply can't be used, so the
    /// card keeps its As-said line.
    /// </summary>
    public static QuoteLine? Read(JsonElement reply, string point, string? kicker, out string? refused)
    {
        refused = "The assistant's answer couldn't be used; the card keeps the words as said.";
        if (reply.ValueKind != JsonValueKind.Object || !reply.TryGetProperty("line", out var lineJson) || lineJson.ValueKind != JsonValueKind.String) return null;
        var line = lineJson.GetString()!.ReplaceLineEndings(" ").Replace("!", ".", StringComparison.Ordinal).Trim(' ', '"', '“', '”');
        while (line.Contains("..", StringComparison.Ordinal)) line = line.Replace("..", ".", StringComparison.Ordinal);
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 3 || words.Length > AsSaid.MostWords) return null;

        // Mostly the preacher's own words: of the line's meaningful words, at least 60% were said.
        var said = SermonWords.Keys(point).ToHashSet(StringComparer.Ordinal);
        var keys = SermonWords.Keys(line);
        if (keys.Count > 0 && keys.Count(k => said.Contains(k)) < Math.Ceiling(keys.Count * 0.6))
        {
            refused = "The assistant's line used ideas the preacher didn't say, so the card keeps the words as said.";
            return null;
        }
        var emphasis = reply.TryGetProperty("emphasis", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString()!.Trim() : null;
        if (emphasis is null || !words.Any(w => string.Equals(w.Trim(',', ';', ':', '.', '?'), emphasis, StringComparison.OrdinalIgnoreCase)))
            emphasis = AsSaid.EmphasisOf(line);
        var newKicker = reply.TryGetProperty("kicker", out var k) && k.ValueKind == JsonValueKind.String && k.GetString()!.Trim() is { Length: > 0 } given
            && given.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 5 ? given.Replace("!", "", StringComparison.Ordinal) : kicker;
        var reference = reply.TryGetProperty("reference", out var r) && r.ValueKind == JsonValueKind.String && r.GetString()!.Trim() is { Length: > 0 } verse ? verse : null;
        refused = null;
        return new QuoteLine(line, emphasis, newKicker, reference);
    }
}
