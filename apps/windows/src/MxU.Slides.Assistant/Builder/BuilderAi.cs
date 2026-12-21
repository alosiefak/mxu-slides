using System.Globalization;
using System.Text;
using System.Text.Json;

namespace MxU.Slides.Assistant.Builder;

/// <summary>
/// <b>Design with AI</b>: the assistant looks over the rules' design and may choose differently
/// among the same real choices, and write a better cue note for each moment. The three rules of
/// section 57 hold:
/// <list type="bullet">
/// <item>It is sent the programme with prayer requests held back (<see cref="PrayerPrivacy"/>), and
/// each row's choices as keys and names. No lyrics, no Bible text, no files.</item>
/// <item>The answer's schema lists only those keys, and <see cref="Read"/> checks each one again
/// against that row's own choices: anything else (an invented song, a file that isn't there) is
/// ignored and the rules' choice stays.</item>
/// <item>Nothing is saved: the result goes back into the review table for the person to accept.</item>
/// </list>
/// </summary>
public static class BuilderAi
{
    /// <summary>How the reply went: the design with what was kept, and what was turned down.</summary>
    public sealed record Applied(ServiceDesign Design, int Changed, int Ignored);

    private const string Instructions =
        """
        You are an experienced church presentation operator with an eye for excellence, preparing the slides and motion for one service. A rules engine has already designed it; you review that design, row by row, and may pick differently among each row's listed choices, and you write the cue note the operator reads during the service.

        Good practice:
        - Never black: something is always on the screen.
        - Change backgrounds under sound (during music or a video), not in silence between spoken moments.
        - Words first: songs and readings must have their words; don't dress a moment whose words are missing.
        - One press, one moment: avoid a separate background press in the middle of a part of the service.
        - Praise is bright, worship calm, the Word deep and quiet, the offering warm, celebrations gold. Keep a background through consecutive moments of the same mood.

        For every row, answer with: row (its number), content, background and motion, each one of the keys listed for that row (repeat the current key to keep it), and cue: one or two short sentences for the operator saying what to press and when, and what to watch for. Never write lyrics or Bible verses, and use only the names given.
        """;

    public static string Schema(ServiceDesign design)
    {
        string[] Keys(Func<DesignRow, IEnumerable<Pick>> of) => [.. design.Rows.SelectMany(of).Select(p => p.Key).Distinct()];
        return JsonSerializer.Serialize(new
        {
            type = "object",
            properties = new
            {
                rows = new
                {
                    type = "array",
                    items = new
                    {
                        type = "object",
                        properties = new
                        {
                            row = new { type = "integer" },
                            content = new { type = "string", @enum = Keys(r => r.ContentChoices.Append(r.Content)) },
                            background = new { type = "string", @enum = Keys(r => r.BackgroundChoices.Append(r.Background)) },
                            motion = new { type = "string", @enum = Keys(r => r.MotionChoices.Append(r.Motion)) },
                            cue = new { type = "string" },
                        },
                        required = new[] { "row", "content", "background", "motion", "cue" },
                        additionalProperties = false,
                    },
                },
            },
            required = new[] { "rows" },
            additionalProperties = false,
        });
    }

    /// <summary>
    /// The job: the programme as the reader kept it (prayer requests replaced by a placeholder,
    /// so the text and the rows agree) and the design's rows with their choices. A row read from a
    /// withheld line is never sent, and a sermon opener's label never carries words from the notes.
    /// </summary>
    public static ServicePlanReader.Prepared Prepare(Programme programme, ServiceDesign design)
    {
        var withheld = programme.Withheld.ToHashSet(StringComparer.Ordinal);
        var ask = new StringBuilder();
        ask.Append(CultureInfo.InvariantCulture, $"The service: {design.Name}, {design.Date:dddd d MMMM yyyy}, starting {design.Start:H\\:mm}. Style: {design.Style}.\n\n");
        ask.Append("The order of programme as given:\n").Append(programme.SafeText).Append("\n\nThe rules' design, row by row:\n");
        foreach (var row in design.Rows)
        {
            if (row.Line?.Raw is { } raw && withheld.Contains(raw)) continue;
            ask.Append(CultureInfo.InvariantCulture, $"\nRow {row.Number}: {row.Clock} {Moments.Name(row.Moment)} · “{row.Title}”").Append(row.Strap is { } s ? $" · led by {s.Name}" : "").Append('\n');
            ask.Append("  content now ").Append(row.Content.Key).Append("; choices: ").Append(List(row.ContentChoices)).Append('\n');
            ask.Append("  background now ").Append(row.Background.Key).Append("; choices: ").Append(List(row.BackgroundChoices)).Append('\n');
            var motion = row.Moment == Moment.Sermon ? row.MotionChoices.Select(p => p.Key == "opener" ? p with { Label = "Sermon title opener" } : p) : row.MotionChoices;
            ask.Append("  motion now ").Append(row.Motion.Key).Append("; choices: ").Append(List(motion)).Append('\n');
        }
        return new ServicePlanReader.Prepared(new AssistantRequest
        {
            Feature = "Service builder", Instructions = Instructions, Schema = Schema(design), Ask = ask.ToString(), Limit = TimeSpan.FromMinutes(3),
        }, programme.PrivacyWarning);
    }

    private static string List(IEnumerable<Pick> picks) => string.Join("; ", picks.Select(p => $"{p.Key} = {p.Label}"));

    /// <summary>
    /// Applies the reply: each row's keys only if they are among that row's own choices, and a cue
    /// note of sensible length. Anything else is counted as ignored and the rules' choice stays.
    /// </summary>
    public static Applied Read(JsonElement reply, ServiceDesign design)
    {
        var rows = design.Rows.ToList();
        int changed = 0, ignored = 0;
        if (reply.ValueKind == JsonValueKind.Object && reply.TryGetProperty("rows", out var answers) && answers.ValueKind == JsonValueKind.Array)
        {
            foreach (var answer in answers.EnumerateArray())
            {
                if (answer.ValueKind != JsonValueKind.Object || !answer.TryGetProperty("row", out var n) || n.ValueKind != JsonValueKind.Number || !n.TryGetInt32(out var number)) { ignored++; continue; }
                var at = rows.FindIndex(r => r.Number == number);
                if (at < 0) { ignored++; continue; }
                var row = rows[at];
                var before = row;
                row = Choose(row, answer, "content", r => r.ContentChoices, (r, p) => r with { Content = p }, ref ignored);
                row = Choose(row, answer, "background", r => r.BackgroundChoices, (r, p) => r with { Background = p }, ref ignored);
                row = Choose(row, answer, "motion", r => r.MotionChoices, (r, p) => r with { Motion = p }, ref ignored);
                row = ServiceDesigner.Described(row);
                if (Text(answer, "cue")?.Trim() is { Length: > 0 and <= 400 } cue) row = row with { Cue = cue, CueEdited = true };
                if (row != before) changed++;
                rows[at] = row;
            }
        }
        return new Applied(FourRules.Checked(design with { Rows = rows }), changed, ignored);
    }

    private static DesignRow Choose(DesignRow row, JsonElement answer, string name, Func<DesignRow, IReadOnlyList<Pick>> choices, Func<DesignRow, Pick, DesignRow> set, ref int ignored)
    {
        if (Text(answer, name) is not { } key) return row;
        if (choices(row).FirstOrDefault(p => p.Key == key) is { } pick) return set(row, pick);
        ignored++;
        return row;
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
