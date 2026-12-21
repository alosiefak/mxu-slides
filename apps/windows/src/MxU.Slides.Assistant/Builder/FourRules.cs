namespace MxU.Slides.Assistant.Builder;

/// <summary>
/// The four rules a good operator keeps, as a check over a design. Each warning says which rule,
/// which row, and what to do. They are advice: the person decides.
/// <list type="number">
/// <item><b>Never black.</b> Something is always on the screen: a background from the first row to
/// the last, and a loop after the benediction.</item>
/// <item><b>Change under sound.</b> A background changes while the room is listening to music or a
/// video, never in the silence between two spoken moments, when everyone is looking at it.</item>
/// <item><b>Words first, then the pretty things.</b> Every song has its words and every reading its
/// passage before backgrounds and motion are fussed over.</item>
/// <item><b>One press, one moment.</b> Each moment starts with one press. A new background on its
/// own row before a song is a second press; that's fine where a new part of the service starts
/// (the header marks it), and worth a warning anywhere else.</item>
/// </list>
/// </summary>
public static class FourRules
{
    public const string NeverBlack = "Never black", UnderSound = "Change under sound", WordsFirst = "Words first, then the pretty things", OnePress = "One press, one moment";

    public static readonly IReadOnlyList<string> All = [NeverBlack, UnderSound, WordsFirst, OnePress];

    /// <summary>What each rule means, for the top of the cue sheet.</summary>
    public static string Explain(string rule) => rule switch
    {
        NeverBlack => "Something is always on the screen: a background from the walk-in to the walk-out.",
        UnderSound => "Change a background while music or a video is playing, not in a silence when everyone is looking.",
        WordsFirst => "Get every song's words and every reading right before choosing backgrounds and motion.",
        _ => "Each moment starts with one press: one click or one key.",
    };

    /// <summary>The design with its warnings worked out (again).</summary>
    public static ServiceDesign Checked(ServiceDesign design) => design with { Warnings = Check(design.Rows) };

    public static IReadOnlyList<RuleWarning> Check(IReadOnlyList<DesignRow> rows)
    {
        var warnings = new List<RuleWarning>();
        var hasBackground = false;
        DesignRow? previous = null;
        foreach (var row in rows)
        {
            var changes = row.Background.Key is not ("keep" or "none");
            var fillsScreen = row.Motion.Key != "none" || row.Content.Key == "announcements";
            if (row.Background.Key == "none") hasBackground = false;
            if (changes) hasBackground = true;
            if (!hasBackground && !fillsScreen)
                warnings.Add(new RuleWarning(NeverBlack, row.Number, $"“{row.Title}” has no background under it: the screen would be black. Pick a background for it."));

            if (changes && previous is not null && !Moments.HasSound(row.Moment) && !Moments.HasSound(previous.Moment) && row.Section is null)
                warnings.Add(new RuleWarning(UnderSound, row.Number, $"The background changes at “{row.Title}”, between two spoken moments: the room sees it change in silence. Keep the one up, or change it during the music before."));

            if (row.NeedsLyrics)
                warnings.Add(new RuleWarning(WordsFirst, row.Number, $"“{row.Title}” has no lyrics yet. Add them (Add lyrics…), or leave it as a plain row."));
            if (row.Moment == Moment.Reading && row.Content.Kind != "reading" && row.Line is not null)
                warnings.Add(new RuleWarning(WordsFirst, row.Number, $"“{row.Title}” doesn't name a passage the Bible knows. Type the reference into the programme line (\"Reading: John 1:1-14\")."));

            var presses = Presses(row);
            if (presses > 1 && row.Section is null)
                warnings.Add(new RuleWarning(OnePress, row.Number, $"“{row.Title}” needs {presses} presses (its new background, then the song). Keep the background up, or start a new part of the service here."));
            previous = row;
        }
        if (rows.Count > 0 && rows[^1] is { } last && !(last.Moment == Moment.WalkIn && last.Number > 1))
            warnings.Add(new RuleWarning(NeverBlack, null, "Nothing follows the last moment. Add a walk-out loop so the screen isn't black as people leave."));
        return warnings;
    }

    /// <summary>
    /// How many presses start the moment. The builder's own slides carry their background, name
    /// strap and opener on their first slide (one press); a library song can't, so a new background
    /// before it is a press of its own.
    /// </summary>
    public static int Presses(DesignRow row) =>
        row.Content.Kind == "song" && row.Background.Key is not ("keep" or "none") ? 2 : 1;
}
