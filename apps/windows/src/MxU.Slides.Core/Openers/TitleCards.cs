namespace MxU.Slides.Core.Openers;

/// <summary>
/// One ready-made title card (Phase 25): a name for the moment in the service it's for, the shelf
/// it sits on, and a Welcome recipe with the look, background, palette and words already chosen.
/// It is only a starting recipe, never a stored video: picking one fills "Make an opener…" in, the
/// volunteer changes the words (and adds a logo, if they like), and the opener is made as usual.
/// So a card costs nothing to keep and is never out of date with the looks.
/// </summary>
/// <param name="Id">Never renamed (an AI helper or a saved favourite may name it).</param>
/// <param name="Name">What the volunteer sees ("Praise & Worship").</param>
/// <param name="Group">The shelf it sits on.</param>
/// <param name="Recipe">The opener it makes, ready to change.</param>
public sealed record TitleCard(string Id, string Name, LookGroup Group, OpenerRecipe Recipe);

/// <summary>
/// The ready-made title cards: one for each moment a church service or season usually needs a
/// title for, each in the look and palette that suits it. Words are placeholders that read well as
/// they are ("Your Church Name" is the one most will change). Yoruba cards use the proper tone
/// marks and under-dots, which every look can draw.
/// </summary>
public static class TitleCards
{
    /// <summary>The church line on every card until the volunteer types their own.</summary>
    public const string ChurchPlaceholder = "Your Church Name";

    private static TitleCard Card(string id, string name, LookGroup group, string look, string title, string subtitle,
        string? background = null, string? palette = null, string church = ChurchPlaceholder, double seconds = 10) =>
        new(id, name, group, new OpenerRecipe
        {
            Kind = OpenerKind.Welcome,
            Look = look,
            Background = background,
            Palette = palette,
            Church = church,
            Title = title,
            Subtitle = subtitle,
            Seconds = seconds,
        });

    public static IReadOnlyList<TitleCard> All { get; } =
    [
        // Everyday
        Card("welcome", "Welcome", LookGroup.Everyday, "glass", "Welcome", "We're so glad you're here"),
        Card("welcome-warm", "Welcome (warm light)", LookGroup.Everyday, "lightleak", "Welcome", "Sunday Service", palette: "Golden Hour"),
        Card("welcome-home", "Welcome home", LookGroup.Everyday, "halo", "Welcome Home", "Come as you are", background: "light-rays", palette: "Dawn"),
        Card("welcome-yoruba", "Welcome in Yoruba", LookGroup.Everyday, "heritage", "Ẹ káàbọ̀", "Inú wa dùn láti rí yín", church: "Ìsìn Ọjọ́ Àìkú"),
        Card("welcome-both", "Welcome · Ẹ káàbọ̀", LookGroup.Everyday, "glass", "Welcome · Ẹ káàbọ̀", "Sunday Service · Ìsìn Ọjọ́ Àìkú", palette: "Ocean"),
        Card("notices", "Notices", LookGroup.Everyday, "stack", "Notices", "What's on this week"),

        // Worship
        Card("praise-worship", "Praise & Worship", LookGroup.Worship, "aurora", "Praise & Worship", "Come, let us worship and bow down"),
        Card("prayer", "Prayer", LookGroup.Worship, "vigil", "Let Us Pray", "Prayer"),
        Card("communion", "Communion", LookGroup.Worship, "ink", "Holy Communion", "Do this in remembrance of me", palette: "Ember"),
        Card("offering", "Offering & giving", LookGroup.Worship, "royal", "Tithes & Offering", "God loves a cheerful giver · 2 Corinthians 9:7"),
        Card("altar-call", "Altar call", LookGroup.Worship, "vigil", "Come As You Are", "Altar call", background: "light-rays", palette: "Ember"),
        Card("benediction", "Sending out", LookGroup.Worship, "monolith", "Go In Peace", "The Lord bless you and keep you", palette: "Midnight"),

        // Word
        Card("the-word", "The Word", LookGroup.Word, "editorial", "The Word", "Hear the word of the Lord"),
        Card("sermon-series", "Sermon series", LookGroup.Word, "stack", "A New Beginning", "A sermon series · Part 1"),
        Card("guest-speaker", "Guest speaker", LookGroup.Word, "editorial", "Guest Speaker", "Speaker's name · Their ministry", palette: "Rose Gold"),
        Card("bible-study", "Bible study", LookGroup.Word, "ink", "Bible Study", "Midweek · Book and chapter", palette: "Evergreen"),

        // Celebrations
        Card("testimony", "Testimony", LookGroup.Celebrations, "lightleak", "Testimony Time", "Tell of all his wonderful works"),
        Card("thanksgiving", "Thanksgiving", LookGroup.Celebrations, "celebration", "Thanksgiving", "Give thanks to the Lord, for he is good", palette: "Golden Hour"),
        Card("baptism", "Baptism", LookGroup.Celebrations, "halo", "Baptism Service", "Buried with him, raised to new life", background: "waves", palette: "Ocean"),
        Card("dedication", "Child dedication", LookGroup.Celebrations, "halo", "Child Dedication", "Welcoming baby's name", palette: "Dawn"),
        Card("anniversary", "Church anniversary", LookGroup.Celebrations, "royal", "Church Anniversary", "Years of God's faithfulness"),
        Card("wedding", "Wedding", LookGroup.Celebrations, "halo", "The Wedding Of", "Name & Name", palette: "Rose Gold"),
        Card("fathers-day", "Father's Day", LookGroup.Celebrations, "monolith", "Happy Father's Day", "Honouring the fathers among us", palette: "Ocean"),
        Card("mothers-day", "Mother's Day", LookGroup.Celebrations, "lightleak", "Happy Mother's Day", "Celebrating the mothers among us", palette: "Rose Gold"),

        // Seasons
        Card("palm-sunday", "Palm Sunday", LookGroup.Seasons, "ink", "Palm Sunday", "Hosanna in the highest", palette: "Evergreen"),
        Card("easter", "Easter", LookGroup.Seasons, "halo", "He Is Risen", "Happy Easter"),
        Card("pentecost", "Pentecost", LookGroup.Seasons, "aurora", "Pentecost", "Come, Holy Spirit", palette: "Pentecost"),
        Card("harvest", "Harvest", LookGroup.Seasons, "heritage", "Harvest Thanksgiving", "He crowns the year with his goodness", palette: "Harvest"),
        Card("christmas", "Christmas", LookGroup.Seasons, "royal", "Merry Christmas", "Unto us a child is born", palette: "Christmas Gold"),
        Card("carol-service", "Carol service", LookGroup.Seasons, "constellation", "Carol Service", "An evening of carols and readings"),
        Card("watch-night", "Watch night · Crossover", LookGroup.Seasons, "constellation", "Crossover Night", "See the new year in with us", palette: "Midnight"),
        Card("new-year", "New Year", LookGroup.Seasons, "celebration", "Happy New Year", "Behold, I make all things new"),

        // Youth
        Card("youth-sunday", "Youth Sunday", LookGroup.Youth, "neon", "Youth Sunday", "Young, bold and on fire"),
        Card("childrens-sunday", "Children's Sunday", LookGroup.Youth, "paper", "Children's Sunday", "Let the little children come to me"),

        // Solemn
        Card("memorial", "In loving memory", LookGroup.Solemn, "vigil", "In Loving Memory", "A thanksgiving service for the life of Name"),
        Card("reflection", "A time to reflect", LookGroup.Solemn, "vigil", "Be Still", "And know that I am God", palette: "Midnight"),
    ];

    /// <summary>The card with this id, or null.</summary>
    public static TitleCard? Find(string? id) => All.FirstOrDefault(c => c.Id == id);

    /// <summary>The cards by shelf, in the shelves' order, leaving out empty shelves.</summary>
    public static IEnumerable<(LookGroup Group, IReadOnlyList<TitleCard> Cards)> Shelves() =>
        Enum.GetValues<LookGroup>().Select(g => (g, (IReadOnlyList<TitleCard>)All.Where(c => c.Group == g).ToList())).Where(s => s.Item2.Count > 0);
}
