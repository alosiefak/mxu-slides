using System.Globalization;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Openers;

namespace MxU.Slides.Assistant.Builder;

/// <summary>
/// The "advanced operator": from the programme, the library and the motion library it designs the
/// whole service, moment by moment, choosing only things that really exist (or that it will make
/// with the app's own makers). No AI and no randomness: the same inputs always give the same
/// design. Where several files fit equally well, the date picks one (<see cref="Hash"/>), so
/// next Sunday can look different from this one while a re-run today looks the same.
/// <para>What it decides for each moment:</para>
/// <list type="bullet">
/// <item><b>Content.</b> Songs and hymns from the library (or made from the lyrics given, or a red
/// "needs lyrics" row); readings as scripture slides; the sermon from the preacher's notes, or a
/// title card; announcements as a looping announcement video; a title card for the spoken moments
/// (welcome, prayer, offering, closing…), so each has something to press.</item>
/// <item><b>Motion.</b> A countdown that fits the time before the service, and an opener after it,
/// from the motion library when it has one for the season, otherwise made here.</item>
/// <item><b>Backgrounds</b> by mood: praise bright, worship calm, the Word deep, the offering warm,
/// celebrations gold. A background changes only when the mood does, and never between two quiet
/// moments, so the room never watches the picture change in silence.</item>
/// <item><b>Fillers</b> so the screen is never black: a walk-in loop before the countdown, a title
/// card held through speaking, the announcement loop after the benediction, stage messages ready.</item>
/// </list>
/// The four rules (<see cref="FourRules"/>) then check the result and explain anything they'd change.
/// </summary>
public static class ServiceDesigner
{
    public static ServiceDesign Design(Programme programme, LibrarySnapshot library, MotionIndex motion, BuilderChoices choices)
    {
        var style = choices.Style;
        var name = choices.Title is { Length: > 0 } title ? title.Trim() : Moments.ServiceName(style);
        var seasons = SeasonsFor(style, choices.Date);
        var notes = new List<string>();
        if (choices.NoMotionFolder)
            notes.Add("No motion library folder is set (Settings › Service builder), so the countdown, the opener and the backgrounds are made here.");
        else if (motion.Files.Count == 0)
            notes.Add("The motion library folder has no videos or pictures in it, so the countdown, the opener and the backgrounds are made here.");

        var picker = new Picker(motion, seasons, style, choices.Date);
        var lines = programme.Moments.ToList();
        var newSongs = choices.NewSongs;
        var placed = new HashSet<int>();
        foreach (var line in lines)
            if (line.SongTitle is { } t && line.Song is null && NewSongFor(newSongs, t) is { } n) placed.Add(n);

        var plan = new List<(Moment Moment, string Title, ProgrammeLine? Line, int? NewSong)>();
        // Before the service: walk-in, countdown, opener.
        var countdownLine = lines.FirstOrDefault(l => l.Moment == Moment.Countdown);
        plan.Add((Moment.WalkIn, "Walk-in", null, null));
        plan.Add((Moment.Countdown, countdownLine?.Title ?? "Countdown", countdownLine, null));
        plan.Add((Moment.Opener, "Opener", null, null));
        foreach (var line in lines)
        {
            if (line.Moment == Moment.Countdown) continue;
            // A sung block with no songs named takes the lyrics given that no line asked for.
            if (Moments.IsSung(line.Moment) && line.SongTitle is null && line.Moment != Moment.SpecialItem)
            {
                var spare = Enumerable.Range(0, newSongs.Count).Where(i => !placed.Contains(i)).ToList();
                if (spare.Count > 0)
                {
                    foreach (var i in spare)
                    {
                        placed.Add(i);
                        plan.Add((line.Moment, newSongs[i].Title.Length > 0 ? newSongs[i].Title : line.Title, line, i));
                    }
                    continue;
                }
            }
            plan.Add((line.Moment, line.Title, line, null));
        }
        plan.Add((Moment.WalkIn, "Walk-out", null, null));
        var unplaced = Enumerable.Range(0, newSongs.Count).Where(i => !placed.Contains(i)).ToList();
        if (unplaced.Count > 0)
            notes.Add($"Lyrics given but not placed (no line names them, and there's no praise or worship block without songs): {string.Join(", ", unplaced.Select(i => newSongs[i].Title))}.");

        // Times: the countdown ends as the service starts.
        var countdownMinutes = picker.CountdownMinutes(countdownLine?.Minutes, choices.DoorsOpenMinutes);
        var start = choices.Start.Hour * 60 + choices.Start.Minute;
        var walkInMinutes = Math.Max(0, choices.DoorsOpenMinutes - countdownMinutes);
        var clock = start - countdownMinutes - walkInMinutes;

        var rows = new List<DesignRow>();
        var headed = programme.Lines.Any(l => l.IsHeader);
        string? previousBackground = null;
        Moment? previousMoment = null;
        string? previousSection = null;
        foreach (var (moment, rowTitle, line, newSong) in plan)
        {
            var walkOut = moment == Moment.WalkIn && rows.Count > 0;
            var minutes = moment switch
            {
                Moment.WalkIn => walkOut ? 10 : walkInMinutes,
                Moment.Countdown => countdownMinutes,
                _ => line?.Minutes is { } given && newSong is null ? given : Moments.UsualMinutes(moment),
            };
            if (moment == Moment.WalkIn && !walkOut && minutes == 0) continue;
            if (line?.StartsAt is { } at && newSong is null or 0 && rows.Count > 0) clock = at;
            if (moment == Moment.Opener) clock = start;

            var section = SectionOf(moment, line, walkOut, headed, previousSection);
            var newSection = section != previousSection && rows.Count > 0;
            var row = new DesignRow
            {
                Number = rows.Count + 1, Moment = moment, Title = Clean(rowTitle), Line = line, Minutes = minutes,
                Clock = Clock(clock), Section = section != previousSection ? section : null,
                Transition = newSection ? "Blur dissolve 1.5 s" : "Dissolve 1 s",
            };
            previousSection = section;

            row = WithContent(row, line, newSong, library, choices);
            row = WithMotion(row, picker, choices, name);
            // Backgrounds: only when the mood changes, and never in the silence between two quiet moments.
            var background = picker.Background(Moments.MoodOf(moment, style));
            var quietToQuiet = previousMoment is { } before && !Moments.HasSound(before) && !Moments.HasSound(moment) && !newSection;
            var pick = previousBackground is null || (background.Key != previousBackground && !quietToQuiet) ? background : Pick.Keep;
            if (pick.Key != Pick.Keep.Key) previousBackground = pick.Key;
            row = row with
            {
                Background = pick,
                BackgroundChoices = [.. new[] { background }.Concat(picker.AllBackgrounds()).Append(Pick.Keep).Append(Pick.None).DistinctBy(p => p.Key)],
                Overlay = Moments.MoodOf(moment, style) == Mood.Celebration && IsCard(row) ? picker.Overlay() : null,
                Strap = line?.Person is { } person ? new NameStrap(person, StrapRole(moment, line)) : null,
                StageMessage = StageMessage(moment),
            };
            rows.Add(Described(row));
            previousMoment = moment;
            clock += minutes;
        }
        return FourRules.Checked(new ServiceDesign(name, choices.Date, choices.Start, style, rows, notes));
    }

    /// <summary>The season tags a service looks for in the motion library.</summary>
    public static IReadOnlyList<string> SeasonsFor(ServiceStyle style, DateOnly date)
    {
        var tags = new List<string>();
        switch (style)
        {
            case ServiceStyle.Carol: tags.Add("christmas"); break;
            case ServiceStyle.Easter: tags.Add("easter"); break;
            case ServiceStyle.Thanksgiving: tags.AddRange(["thanksgiving", "harvest"]); break;
        }
        // An ordinary Sunday in Christmastide is still Christmas; the turn of the year is the new year too.
        if (date.Month == 12 && !tags.Contains("christmas") && style != ServiceStyle.Easter) tags.Add("christmas");
        if ((date.Month == 12 && date.Day >= 26) || (date.Month == 1 && date.Day <= 10)) tags.Add("new year");
        return tags;
    }

    // MARK: Content

    private static DesignRow WithContent(DesignRow row, ProgrammeLine? line, int? newSong, LibrarySnapshot library, BuilderChoices choices)
    {
        var moment = row.Moment;
        var newPicks = choices.NewSongs.Select((s, i) => new Pick($"new:{i}", $"New song from lyrics: {(s.Title.Length > 0 ? s.Title : $"song {i + 1}")}")).ToList();
        if (newSong is { } index)
            return row with { Content = newPicks[index], ContentChoices = [newPicks[index], .. newPicks.Where(p => p != newPicks[index]), Pick.Missing, Pick.Plain] };

        if (line?.SongTitle is { } songTitle)
        {
            var picks = new List<Pick>();
            if (line.Song is { } song) picks.Add(new Pick($"song:{song.Id}", song.Name));
            if (NewSongFor(choices.NewSongs, songTitle) is { } n) picks.Add(newPicks[n]);
            var first = picks.Count > 0 ? picks[0] : Pick.Missing;
            picks.AddRange(newPicks);
            picks.AddRange(Similar(library.Songs, songTitle).Select(s => new Pick($"song:{s.Id}", s.Name)));
            picks.Add(Pick.Missing);
            picks.Add(Pick.Plain);
            return row with { Content = first, ContentChoices = [.. picks.DistinctBy(p => p.Key)], Title = Clean(line.Song?.Name ?? songTitle) };
        }

        switch (moment)
        {
            case Moment.Reading:
            {
                if (line?.Reference is not { } reference)
                    return row with { Content = Pick.Plain, ContentChoices = [Pick.Plain] };
                var translations = choices.SecondTranslation is { } second ? $"{choices.FirstTranslation.ToUpperInvariant()} + {second.ToUpperInvariant()}" : choices.FirstTranslation.ToUpperInvariant();
                var reading = new Pick($"reading:{reference.Display}", $"{reference.Display} · {translations}");
                return row with { Content = reading, ContentChoices = [reading, Pick.Plain], Title = $"{Moments.Name(moment)}: {reference.Display}" };
            }
            case Moment.Sermon:
            {
                var card = new Pick("card", "Sermon title card");
                if (choices.SermonNotes is { Length: > 0 })
                {
                    var notes = new Pick("notes", "Slides from the preacher's notes (with a title card)");
                    return row with { Content = notes, ContentChoices = [notes, card, Pick.Plain] };
                }
                return row with { Content = card, ContentChoices = [card, Pick.Plain] };
            }
            case Moment.Announcements or Moment.Notices:
            {
                if (choices.Announcements.Count > 0)
                {
                    var loop = new Pick("announcements", $"Announcement loop ({choices.Announcements.Count} card{(choices.Announcements.Count == 1 ? "" : "s")})");
                    return row with { Content = loop, ContentChoices = [loop, new Pick("card", "Title card"), Pick.Plain] };
                }
                break;
            }
            case Moment.WalkIn:
            {
                if (choices.Announcements.Count > 0)
                {
                    var loop = new Pick("announcements", $"Announcement loop ({choices.Announcements.Count} card{(choices.Announcements.Count == 1 ? "" : "s")})");
                    return row with { Content = loop, ContentChoices = [loop, Pick.None] };
                }
                return row with { Content = Pick.None, ContentChoices = [Pick.None] };
            }
            case Moment.Countdown or Moment.Opener:
                return row with { Content = Pick.None, ContentChoices = [Pick.None] };
        }
        var titleCard = new Pick("card", "Title card");
        return row with { Content = titleCard, ContentChoices = [titleCard, Pick.Plain] };
    }

    /// <summary>The given song whose title is this one, if any.</summary>
    public static int? NewSongFor(IReadOnlyList<LyricsSong> songs, string title)
    {
        for (var i = 0; i < songs.Count; i++)
            if (LyricsSplitter.Same(songs[i].Title, title)) return i;
        return null;
    }

    // Up to six library songs that share a real word with the title: the drop-down's alternatives.
    private static IEnumerable<Presentation> Similar(IReadOnlyList<Presentation> songs, string title)
    {
        var words = Moments.Plain(title).Split(' ').Where(w => w.Length >= 4).ToHashSet();
        if (words.Count == 0) return [];
        return songs.Where(s => s.PresentationKind == PresentationKind.Song && Moments.Plain(s.Name).Split(' ').Any(words.Contains))
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).Take(6);
    }

    // MARK: Motion

    private static DesignRow WithMotion(DesignRow row, Picker picker, BuilderChoices choices, string name)
    {
        var style = choices.Style;
        switch (row.Moment)
        {
            case Moment.Countdown:
            {
                var made = OpenerChoices.For(Moment.Countdown, style, new OpenerAsk(name, Minutes: row.Minutes))!;
                var madePick = new Pick("opener", $"Made countdown {OpenerPlan.CountdownText(made.Seconds)}");
                var files = picker.Countdowns(row.Minutes);
                var first = files.FirstOrDefault() ?? madePick;
                return row with { Motion = first, MotionChoices = [.. files, madePick], Opener = made };
            }
            case Moment.Opener:
            {
                var made = OpenerChoices.For(Moment.Opener, style, new OpenerAsk(name, OpenerChoices.DateLine(choices.Date)))!;
                var madePick = new Pick("opener", $"Made opener: “{name}”");
                var files = picker.MiniMovies();
                return row with { Motion = files.FirstOrDefault() ?? madePick, MotionChoices = [.. files, madePick, Pick.None], Opener = made, Title = files.Count > 0 ? "Opener (mini-movie)" : "Opener" };
            }
            case Moment.Welcome:
            {
                // A short welcome card before the person welcoming speaks; "None" is one click away.
                var made = OpenerChoices.For(Moment.Welcome, style, new OpenerAsk(name))!;
                var madePick = new Pick("opener", "Welcome card (10 s)");
                return row with { Motion = madePick, MotionChoices = [madePick, Pick.None], Opener = made };
            }
            case Moment.Sermon:
            {
                var sermonTitle = SermonTitle(row.Line, choices.SermonNotes);
                if (sermonTitle is null) return row with { MotionChoices = [Pick.None] };
                var made = OpenerChoices.For(Moment.Sermon, style, new OpenerAsk(sermonTitle,
                    Speaker: row.Line?.Person ?? "", Reference: row.Line?.Reference?.Display ?? ""))!;
                var madePick = new Pick("opener", $"Sermon title opener: “{sermonTitle}”");
                return row with { Motion = madePick, MotionChoices = [madePick, Pick.None], Opener = made };
            }
            case Moment.Announcements or Moment.Notices or Moment.WalkIn when row.Content.Key == "announcements":
            {
                // The same ask for the walk-in, the announcements and the walk-out, so one video serves all three.
                var made = OpenerChoices.For(Moment.Announcements, style, new OpenerAsk(name, name, Cards: choices.Announcements))!;
                return row with { Opener = made, MotionChoices = [Pick.None] };
            }
            case Moment.Offering:
            {
                var made = OpenerChoices.For(Moment.Offering, style, new OpenerAsk(row.Title, "Thank you for giving"))!;
                var madePick = new Pick("opener", "Offering loop");
                return row with { MotionChoices = [Pick.None, madePick], Opener = made };
            }
        }
        return row with { MotionChoices = [Pick.None] };
    }

    /// <summary>The sermon's title: what the line says after "Sermon:", else the notes' first short line.</summary>
    public static string? SermonTitle(ProgrammeLine? line, string? notes)
    {
        if (line?.Detail is { Length: > 0 and <= 80 } detail) return detail;
        var first = notes?.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
        return first is { Length: > 0 and <= 70 } ? first : null;
    }

    // MARK: The words in the cue sheet

    /// <summary>The row's cue sheet words (room sees, you do, filler, cue note), worked out again after a choice changed.</summary>
    public static DesignRow Described(DesignRow row)
    {
        var name = $"“{row.Title}”";
        var background = row.Background.Key switch
        {
            "keep" => "",
            "none" => "",
            _ => $"the background changes to {row.Background.Label}",
        };
        string sees, youDo, filler;
        switch (row.Content.Kind)
        {
            case "song" or "new":
                sees = $"The words of {row.Title}" + (background.Length > 0 ? $"; {background}" : "");
                youDo = (row.Content.Kind != "song" || row.Background.Key is "keep" or "none" ? "" : "Double-click its background row as the music starts (change under sound), then ")
                    + $"double-click {name} and press Space for each slide";
                filler = "The background stays up between songs";
                break;
            case "missing":
                sees = "Nothing new: the words are missing";
                youDo = "Add the lyrics before Sunday (Add lyrics… in the builder, or the song editor)";
                filler = "The background stays up";
                break;
            case "reading":
                sees = $"{row.Content.Label}" + (row.Strap is { } s ? $", with {s.Name}'s name strap" : "") + (background.Length > 0 ? $"; {background}" : "");
                youDo = $"Double-click {name} as the reader reaches the lectern; Space for each slide";
                filler = "The last verse stays up until the next moment";
                break;
            case "notes":
                sees = "The sermon title, then the preacher's points and verses" + (row.Motion.Key == "opener" ? " after a short title opener" : "");
                youDo = $"Double-click {name} as the preacher stands; Space for each point as it's spoken";
                filler = "The title card stays up while the preacher speaks";
                break;
            case "announcements":
                sees = "The announcement loop, card after card";
                youDo = $"Double-click {name}; it loops by itself";
                filler = "It loops until the next moment";
                break;
            case "card":
                sees = (row.Motion.Key == "opener" ? $"{row.Motion.Label} first, then a" : "A") + $" title card: {row.Title}"
                    + (row.Strap is { } c ? $", with {c.Name}'s name strap" : "") + (background.Length > 0 ? $"; {background}" : "");
                youDo = $"Double-click {name}";
                filler = row.Moment == Moment.Offering ? "The offering card holds until the offering is done" : "The card holds while they speak";
                break;
            default:
                (sees, youDo, filler) = row.Moment switch
                {
                    Moment.WalkIn when row.Number == 1 => ("A calm loop as people arrive", "Double-click “Walk-in” when the doors open", "It loops until the countdown"),
                    Moment.WalkIn => ("The loop as people leave", "Double-click “Walk-out” after the benediction", "It loops until the room is empty"),
                    Moment.Countdown => ($"The countdown ({row.Motion.Label})", "Double-click the countdown so it ends exactly at the start time", "It ends on the opener"),
                    Moment.Opener => (row.Motion.Key == "none" ? "Nothing new" : $"The opener: {row.Motion.Label}", "Double-click it as the countdown reaches zero", "It plays once and fades to the background"),
                    _ => ("The background holds", "Nothing to press", "The background stays up"),
                };
                break;
        }
        if (row.Content.Key == "plain") (sees, youDo) = ("The background holds", "Nothing to press: this row is a reminder");
        youDo = Capital(youDo);
        sees = Capital(sees);
        var cue = $"{youDo}. {sees}." + (row.StageMessage is { } stage ? $" Stage: “{stage}”." : "");
        return row with { RoomSees = sees, YouDo = youDo, Filler = filler, Cue = row.CueEdited ? row.Cue : cue };
    }

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private static string StrapRole(Moment moment, ProgrammeLine line) =>
        moment == Moment.Reading && line.Reference is { } reference ? reference.Display : Moments.Role(moment);

    private static string? StageMessage(Moment moment) => moment switch
    {
        Moment.Praise => "Band: keep it going into the next song",
        Moment.Worship => "Band: soft pad",
        Moment.Hymn => "Last verse next",
        Moment.Prayer or Moment.OpeningPrayer => "Band: soft pad under the prayer",
        Moment.Sermon => "Band: soft pad for the altar call",
        Moment.Offering => "Band: play us through the offering",
        Moment.Communion => "Band: quiet underscore",
        Moment.Closing => "Band: closing music after the benediction",
        _ => null,
    };

    private static bool IsCard(DesignRow row) => row.Content.Key is "card" or "notes" || row.Content.Kind == "reading";

    // The part of the service a row is in: the programme's own header, or a header the builder gives
    // each family of moments. A row after a programme's header that is of the same family (worship
    // under "SONGS OF PRAISE") stays under it; a reading after the praise list gets "The Word".
    // A prayer or a hymn on its own joins the part it's in.
    private static string? SectionOf(Moment moment, ProgrammeLine? line, bool walkOut, bool headed, string? previous)
    {
        _ = headed;
        if ((moment is Moment.WalkIn or Moment.Countdown or Moment.Opener && line is null) || moment == Moment.Countdown)
            return walkOut ? "After the service" : "Before the service";
        if (line?.Section is { } own) return own;
        var family = Family(moment, previous);
        if (previous is not null && (family == previous || Family(Moments.Classify(previous), null) == family)) return previous;
        return family;
    }

    private static string? Family(Moment moment, string? previous) => moment switch
    {
        Moment.Welcome or Moment.OpeningPrayer => "Welcome",
        Moment.Praise or Moment.Worship or Moment.SpecialItem => "Praise & Worship",
        Moment.Reading or Moment.Sermon => "The Word",
        Moment.Offering or Moment.Testimony => "Thanksgiving & Offering",
        Moment.Announcements or Moment.Notices => "Notices",
        Moment.Communion => "Communion",
        Moment.Closing => "Closing",
        Moment.Hymn => previous is null or "Before the service" ? "Praise & Worship" : previous,
        _ => previous is null or "Before the service" ? "Welcome" : previous,
    };

    private static string Clean(string text) => text.Length <= 80 ? text : text[..80];

    private static string Clock(int minutes)
    {
        minutes = ((minutes % 1440) + 1440) % 1440;
        return $"{minutes / 60}:{minutes % 60:00}";
    }

    /// <summary>A hash that is the same on every PC and every run (string.GetHashCode isn't).</summary>
    public static uint Hash(string text)
    {
        var hash = 2166136261u;
        foreach (var c in text) hash = (hash ^ c) * 16777619u;
        return hash;
    }

    // MARK: Choosing from the motion library

    /// <summary>Chooses files from the motion library, the same way every time for the same date.</summary>
    private sealed class Picker(MotionIndex motion, IReadOnlyList<string> seasons, ServiceStyle style, DateOnly date)
    {
        private readonly Dictionary<Mood, Pick> backgrounds = [];
        private readonly HashSet<string> used = [];
        private readonly string day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // A file tagged for another season is wrong today; one tagged for today's is best.
        private int SeasonScore(MotionFile file) =>
            file.Seasons.Any(seasons.Contains) ? 2 : file.Seasons.Any(s => s is "christmas" or "easter" or "new year" or "thanksgiving" or "harvest") ? -10 : 0;

        private IEnumerable<MotionFile> Ranked(IEnumerable<MotionFile> files, Func<MotionFile, int> score, string salt) =>
            files.Select(f => (File: f, Score: score(f))).Where(f => f.Score >= 0)
                .OrderByDescending(f => f.Score).ThenBy(f => Hash(day + salt + f.File.Relative)).Select(f => f.File);

        public int CountdownMinutes(int? asked, int doorsOpen)
        {
            var target = Math.Clamp(asked ?? 5, 1, Math.Max(1, Math.Min(10, doorsOpen)));
            return Countdown(target)?.Minutes is { } found && found <= Math.Max(doorsOpen, 1) ? found : target;
        }

        private MotionFile? Countdown(int target) =>
            Ranked(motion.OfKind(MotionKind.Countdown).Where(f => f.Minutes is not null), f => SeasonScore(f) * 10 - Math.Abs((f.Minutes ?? 0) - target) * 3 + 20, "countdown").FirstOrDefault();

        public List<Pick> Countdowns(int minutes) =>
            // A countdown whose length isn't known never beats one that fits: it may run into the service.
            [.. Ranked(motion.OfKind(MotionKind.Countdown), f => SeasonScore(f) * 10 - (f.Minutes is { } known ? Math.Abs(known - minutes) * 3 : 18) + 20, "countdown")
                .Take(8).Select(f => new Pick($"motion:{f.Relative}", f.Minutes is { } m ? $"{f.Name} ({m} min)" : $"{f.Name} (length unknown)"))];

        public List<Pick> MiniMovies() =>
            [.. Ranked(motion.OfKind(MotionKind.MiniMovie), f => SeasonScore(f) * 2 + (f.Seconds is null or <= 180 ? 1 : 0), "opener")
                .Take(8).Select(f => new Pick($"motion:{f.Relative}", $"{f.Name}{(f.Seconds is { } s ? $" ({s:0} s)" : "")}"))];

        public Pick Background(Mood mood)
        {
            if (backgrounds.TryGetValue(mood, out var known)) return known;
            // A loop whose name says this mood; else one that says no mood at all (each mood its own); else one made here.
            var file = Ranked(motion.OfKind(MotionKind.Background).Where(f => f.Moods.Contains(mood) && !used.Contains(f.Relative)), f => SeasonScore(f) + 3, mood.ToString()).FirstOrDefault()
                ?? Ranked(motion.OfKind(MotionKind.Background).Where(f => f.Moods.Count == 0 && !used.Contains(f.Relative)), SeasonScore, mood.ToString()).FirstOrDefault();
            Pick pick;
            if (file is not null)
            {
                used.Add(file.Relative);
                pick = new Pick($"motion:{file.Relative}", file.Name);
            }
            else
            {
                pick = new Pick($"made:{mood}", MadeBackgrounds.Label(mood, style));
            }
            return backgrounds[mood] = pick;
        }

        public IEnumerable<Pick> AllBackgrounds() =>
            Enum.GetValues<Mood>().Select(Background)
                .Concat(Ranked(motion.OfKind(MotionKind.Background).Concat(motion.OfKind(MotionKind.Still)), SeasonScore, "all").Take(8).Select(f => new Pick($"motion:{f.Relative}", f.Name)))
                .Concat(Enum.GetValues<Mood>().Select(m => new Pick($"made:{m}", MadeBackgrounds.Label(m, style))));

        public Pick? Overlay() =>
            Ranked(motion.OfKind(MotionKind.Overlay), SeasonScore, "overlay").Select(f => new Pick($"motion:{f.Relative}", f.Name)).FirstOrDefault();
    }
}
