using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MxU.Slides.Assistant.Builder;

/// <summary>
/// The kinds of moment a service is made of. The builder reads each line of the order of
/// programme as one of these (<see cref="Moments.Classify"/>), and every later choice (the
/// background's mood, the opener, the name strap, the cue note) follows from it.
/// <see cref="WalkIn"/> and <see cref="Opener"/> are never read from the text: the builder adds
/// them itself, so the screen is never black before the service starts.
/// </summary>
public enum Moment
{
    Countdown, Welcome, OpeningPrayer, Praise, Worship, Hymn, Reading, Sermon, Offering, Announcements,
    SpecialItem, Testimony, Communion, Prayer, Closing, Notices, Other,
    WalkIn, Opener,
}

/// <summary>How a service feels overall: it picks the season's colours, openers and wording.</summary>
public enum ServiceStyle { Sunday, Carol, Easter, Thanksgiving, Special }

/// <summary>What a background should feel like behind a moment.</summary>
public enum Mood
{
    /// <summary>Praise: bright and energetic.</summary>
    Bright,

    /// <summary>Worship, prayer, hymns: calm.</summary>
    Calm,

    /// <summary>The Word (readings, the sermon): deep and quiet, so the words carry it.</summary>
    Deep,

    /// <summary>Offering: warm.</summary>
    Warm,

    /// <summary>Welcome and closing on a feast day: gold, with a light overlay.</summary>
    Celebration,
}

/// <summary>
/// The table that reads a programme line as a <see cref="Moment"/>, in English and in Yoruba,
/// and the facts about each moment (its mood, whether it has sound, how long it usually takes).
/// It is all in this one file so a church can add its own words in one place.
/// <para>
/// Words are compared after <see cref="Plain"/>: lower case with the accents and under-dots
/// taken off, so "Ìjọsìn", "IJOSIN" and "ijosin" are the same word. Only whole words count, so
/// "ore" (offering) doesn't match "before". The first rule in the list that matches wins, which
/// is why "Closing hymn" is a hymn and "Call to worship" an opening prayer.
/// </para>
/// </summary>
public static partial class Moments
{
    /// <summary>The rules, most particular first.</summary>
    public static readonly IReadOnlyList<(Moment Moment, string[] Words)> Rules =
    [
        (Moment.Countdown, ["countdown", "count down", "pre service", "pre-service"]),
        (Moment.Communion, ["communion", "lord's supper", "lords supper", "breaking of bread", "idapo", "onje ale oluwa"]),
        (Moment.Offering, ["offering", "offerings", "offertory", "tithe", "tithes", "giving", "ore", "ebun", "idamewa"]),
        (Moment.Hymn, ["hymn", "hymns", "ghb", "cacghb", "orin mimo"]),
        (Moment.Testimony, ["testimony", "testimonies", "ijeri", "eri"]),
        (Moment.Announcements, ["announcement", "announcements", "ikede"]),
        (Moment.Notices, ["notices", "church notices", "news", "iroyin"]),
        (Moment.Sermon, ["sermon", "message", "preaching", "homily", "word of god", "iwaasu", "oro olorun", "oro iyanju"]),
        (Moment.Reading, ["reading", "readings", "lesson", "scripture", "bible", "bibeli", "kika", "text"]),
        (Moment.SpecialItem, ["choir", "solo", "special number", "special item", "special song", "drama", "children", "youth", "rendition", "ministration", "egbe akorin", "akorin"]),
        (Moment.OpeningPrayer, ["opening prayer", "invocation", "call to worship", "adura ibere", "adura isibe"]),
        (Moment.Closing, ["benediction", "closing prayer", "the grace", "dismissal", "closing", "vote of thanks", "ibukun", "adura ipari", "oore ofe"]),
        (Moment.Praise, ["praise", "praises", "iyin", "orin iyin", "high praise"]),
        (Moment.Worship, ["worship", "ijosin"]),
        (Moment.Prayer, ["prayer", "prayers", "intercession", "adura"]),
        (Moment.Welcome, ["welcome", "kaabo", "e kaabo", "introduction"]),
    ];

    private static readonly IReadOnlyList<(Moment Moment, Regex Pattern)> Compiled =
        [.. Rules.Select(r => (r.Moment, new Regex(@"(?<![\p{L}\p{N}])(?:" + string.Join("|", r.Words.Select(w => Regex.Escape(Plain(w)))) + @")(?![\p{L}\p{N}])", RegexOptions.CultureInvariant)))];

    /// <summary>The moment a line of the programme reads as; <see cref="Moment.Other"/> when no rule fits.</summary>
    public static Moment Classify(string line)
    {
        var plain = Plain(line);
        foreach (var (moment, pattern) in Compiled)
        {
            if (!pattern.IsMatch(plain)) continue;
            // "Welcome & Opening Prayer" is the welcome: the card says Welcome, the strap says Host.
            if (moment == Moment.OpeningPrayer && Compiled.First(c => c.Moment == Moment.Welcome).Pattern.IsMatch(plain)) return Moment.Welcome;
            return moment;
        }
        return Moment.Other;
    }

    /// <summary>Lower case, accents and under-dots off, and runs of spaces made one: "Ìjọsìn  Ọ̀sẹ̀" → "ijosin ose".</summary>
    public static string Plain(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var plain = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) plain.Append(char.ToLowerInvariant(c));
        return Spaces().Replace(plain.ToString().Replace('’', '\''), " ").Trim();
    }

    /// <summary>What the background behind a moment should feel like, in <paramref name="style"/>.</summary>
    public static Mood MoodOf(Moment moment, ServiceStyle style) => moment switch
    {
        Moment.Praise or Moment.SpecialItem => Mood.Bright,
        Moment.Worship or Moment.Hymn or Moment.Prayer or Moment.OpeningPrayer or Moment.Communion => Mood.Calm,
        Moment.Reading or Moment.Sermon or Moment.Testimony => Mood.Deep,
        Moment.Offering or Moment.Notices => Mood.Warm,
        Moment.Welcome or Moment.Closing or Moment.Announcements or Moment.Opener or Moment.WalkIn or Moment.Countdown
            => style == ServiceStyle.Sunday ? Mood.Warm : Mood.Celebration,
        _ => Mood.Calm,
    };

    /// <summary>True for moments the room hears (music, a video): a background may change under them unseen.</summary>
    public static bool HasSound(Moment moment) => moment is Moment.Praise or Moment.Worship or Moment.Hymn or Moment.SpecialItem
        or Moment.Countdown or Moment.Opener or Moment.WalkIn or Moment.Offering or Moment.Communion;

    /// <summary>True for moments where someone sings: their words are lyrics.</summary>
    public static bool IsSung(Moment moment) => moment is Moment.Praise or Moment.Worship or Moment.Hymn or Moment.SpecialItem;

    /// <summary>How long a moment usually takes, in minutes, when the programme doesn't say.</summary>
    public static int UsualMinutes(Moment moment) => moment switch
    {
        Moment.Praise => 15,
        Moment.Worship => 10,
        Moment.Hymn or Moment.Reading or Moment.Offering or Moment.Announcements or Moment.SpecialItem or Moment.Testimony => 5,
        Moment.Sermon => 35,
        Moment.Communion => 10,
        Moment.Opener => 1,
        _ => 3,
    };

    /// <summary>The moment's name for people: "Opening prayer", "Bible reading".</summary>
    public static string Name(Moment moment) => moment switch
    {
        Moment.OpeningPrayer => "Opening prayer",
        Moment.Reading => "Bible reading",
        Moment.SpecialItem => "Special item",
        Moment.Closing => "Closing & benediction",
        Moment.WalkIn => "Walk-in",
        _ => moment.ToString(),
    };

    /// <summary>The words under a person's name on their name strap: "Bible reading", "Preacher".</summary>
    public static string Role(Moment moment) => moment switch
    {
        Moment.Welcome => "Host",
        Moment.Reading => "Bible reading",
        Moment.Sermon => "Preacher",
        Moment.Praise => "Praise leader",
        Moment.Worship => "Worship leader",
        Moment.Prayer or Moment.OpeningPrayer => "Leading prayer",
        Moment.Closing => "Benediction",
        _ => Name(moment),
    };

    /// <summary>Reads a style from settings or a test ("carol" → Carol); Sunday when unknown.</summary>
    public static ServiceStyle StyleOf(string? raw) =>
        Enum.TryParse<ServiceStyle>(raw, ignoreCase: true, out var style) ? style : ServiceStyle.Sunday;

    /// <summary>The service's name: "Sunday Service", "Carol Service"…</summary>
    public static string ServiceName(ServiceStyle style) => style switch
    {
        ServiceStyle.Carol => "Carol Service",
        ServiceStyle.Easter => "Easter Service",
        ServiceStyle.Thanksgiving => "Thanksgiving Service",
        ServiceStyle.Special => "Special Service",
        _ => "Sunday Service",
    };

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();
}
