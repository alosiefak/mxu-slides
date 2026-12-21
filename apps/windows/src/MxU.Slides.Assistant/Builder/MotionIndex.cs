using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MxU.Slides.Assistant.Builder;

/// <summary>What a file in the church's motion library is for.</summary>
public enum MotionKind
{
    /// <summary>A countdown to the service, with sound, that plays once.</summary>
    Countdown,

    /// <summary>A short film that opens the service or a moment (a "mini-movie", an intro, a bumper).</summary>
    MiniMovie,

    /// <summary>A silent loop to put words over.</summary>
    Background,

    /// <summary>A picture to put words over.</summary>
    Still,

    /// <summary>A designed title picture ("Christmas Title").</summary>
    Title,

    /// <summary>Light filmed on black (a light leak, sparkles) to lay over a background with Screen.</summary>
    Overlay,
}

/// <summary>One file of the motion library, as its name and folder describe it.</summary>
/// <param name="Path">Its full path on this PC (it stays there; the library takes a copy only when a service uses it).</param>
/// <param name="Relative">Its path inside the motion library folder: what the builder and the AI call it.</param>
/// <param name="Minutes">A countdown's length in minutes, from its name or its length.</param>
/// <param name="Seasons">Season and theme tags: christmas, easter, new year, thanksgiving, harvest, pentecost, communion, baptism, worship, praise.</param>
public sealed record MotionFile(string Path, string Relative, MotionKind Kind, double? Seconds = null, int? Minutes = null,
    IReadOnlyList<string>? Seasons = null, IReadOnlyList<Mood>? Moods = null)
{
    public IReadOnlyList<string> Seasons { get; init; } = Seasons ?? [];

    public IReadOnlyList<Mood> Moods { get; init; } = Moods ?? [];

    /// <summary>"Christmas Glow Countdown" from "Christmas/MW_ChristmasGlow_Countdown_5min.mp4".</summary>
    public string Name => MotionIndex.Words(System.IO.Path.GetFileNameWithoutExtension(Relative)) is { Length: > 0 } words
        ? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(words) : System.IO.Path.GetFileName(Relative);
}

/// <summary>
/// The church's motion library (the countdowns, mini-movies and backgrounds of its subscription),
/// read from a folder on this PC. Files are only <i>described</i> here, by their folder and file
/// names and their length (<see cref="Classify"/>); nothing is copied. A built service imports the
/// few files it uses into the library the normal way.
/// <para>
/// <see cref="Scan"/> walks the folder. Finding a video's length means opening it, which is slow
/// for hundreds of files, so lengths are kept in a small cache file in this PC's local data,
/// keyed by each file's size and time: a second scan opens only the files that are new or changed.
/// </para>
/// </summary>
public sealed partial class MotionIndex(IReadOnlyList<MotionFile> files, string? folder = null)
{
    public static readonly MotionIndex Empty = new([]);

    public IReadOnlyList<MotionFile> Files { get; } = files;

    /// <summary>The folder it was read from; null for none.</summary>
    public string? Folder { get; } = folder;

    public IEnumerable<MotionFile> OfKind(MotionKind kind) => Files.Where(f => f.Kind == kind);

    public MotionFile? Find(string relative) => Files.FirstOrDefault(f => string.Equals(f.Relative, relative, StringComparison.OrdinalIgnoreCase));

    public static readonly string[] VideoExtensions = [".mp4", ".mov", ".m4v", ".avi", ".wmv", ".mkv", ".webm"];
    public static readonly string[] StillExtensions = [".jpg", ".jpeg", ".png", ".bmp", ".webp"];

    private static readonly (string Tag, string[] Words)[] SeasonWords =
    [
        ("christmas", ["christmas", "xmas", "nativity", "advent", "noel", "carol", "carols", "bethlehem", "manger", "o holy night", "joy to the world"]),
        ("easter", ["easter", "resurrection", "risen", "he is risen", "calvary", "good friday", "palm sunday", "holy week"]),
        ("new year", ["new year", "newyear", "nye", "happy new year"]),
        ("thanksgiving", ["thanksgiving", "thanks", "grateful", "gratitude"]),
        ("harvest", ["harvest"]),
        ("pentecost", ["pentecost"]),
        ("communion", ["communion", "lords supper", "lord s supper", "bread and wine"]),
        ("baptism", ["baptism", "baptisms"]),
        ("worship", ["worship"]),
        ("praise", ["praise"]),
    ];

    private static readonly (Mood Mood, string[] Words)[] MoodWords =
    [
        (Mood.Bright, ["bright", "energetic", "energy", "vibrant", "joy", "joyful", "neon", "burst", "upbeat", "pop", "colourful", "colorful"]),
        (Mood.Calm, ["calm", "soft", "gentle", "peace", "peaceful", "still", "ambient", "slow", "soothing", "serene", "rest", "clouds", "water"]),
        (Mood.Deep, ["deep", "dark", "night", "midnight", "navy", "space", "cosmos", "stars", "galaxy", "blue", "word"]),
        (Mood.Warm, ["warm", "golden", "amber", "orange", "sunset", "sunrise", "ember", "fire", "glow", "red"]),
        (Mood.Celebration, ["gold", "sparkle", "sparkles", "confetti", "celebration", "celebrate", "glitter", "festive", "shimmer", "lights"]),
    ];

    /// <summary>
    /// What a file is, from its path inside the folder and (for a video) its length. The file's
    /// own name is read first, then its folders, and the nearest name that says something
    /// decides, as the media import's sorting does (Core/Library/MediaImportSorting.cs). Season
    /// and mood words are gathered from all of them.
    /// </summary>
    public static MotionFile Classify(string path, string relative, double? seconds)
    {
        var extension = System.IO.Path.GetExtension(relative).ToLowerInvariant();
        var still = StillExtensions.Contains(extension);
        var names = new List<string> { Words(System.IO.Path.GetFileNameWithoutExtension(relative)) };
        var folder = System.IO.Path.GetDirectoryName(relative);
        while (!string.IsNullOrEmpty(folder))
        {
            names.Add(Words(System.IO.Path.GetFileName(folder)));
            folder = System.IO.Path.GetDirectoryName(folder);
        }
        var all = string.Join(" | ", names);

        MotionKind? kind = null;
        foreach (var name in names)
        {
            kind = KindIn(name, still);
            if (kind is not null) break;
        }
        kind ??= still ? MotionKind.Still : MotionKind.Background;
        if (still && kind is not (MotionKind.Title or MotionKind.Still)) kind = MotionKind.Still;

        int? minutes = null;
        if (kind == MotionKind.Countdown)
        {
            minutes = MinutesIn(all);
            if (minutes is null && seconds is > 30) minutes = (int)Math.Round(seconds.Value / 60);
        }
        var seasons = SeasonWords.Where(s => s.Words.Any(w => Has(all, w))).Select(s => s.Tag).ToList();
        var moods = MoodWords.Where(m => m.Words.Any(w => Has(all, w))).Select(m => m.Mood).ToList();
        return new MotionFile(path, relative.Replace('\\', '/'), kind.Value, seconds, minutes, seasons, moods);
    }

    private static MotionKind? KindIn(string name, bool still)
    {
        if (Has(name, "countdown") || Has(name, "count down") || Has(name, "countdowns")) return MotionKind.Countdown;
        // A background word beats a film word in one name ("Announcement Loop", "Film Grain Background").
        var background = new[] { "loop", "loops", "background", "backgrounds", "bg", "backdrop", "longplay", "motion", "motions" }.Any(w => Has(name, w));
        if (new[] { "overlay", "overlays", "light leak", "light leaks", "leak", "flare", "flares", "film burn", "sparkle overlay" }.Any(w => Has(name, w))) return MotionKind.Overlay;
        if (new[] { "title", "titles", "title graphic", "titles graphic" }.Any(w => Has(name, w))) return MotionKind.Title;
        if (still && background) return MotionKind.Still;
        if (background) return MotionKind.Background;
        if (new[] { "mini movie", "minimovie", "mini movies", "minimovies", "mini", "film", "films", "movie", "opener", "openers", "intro", "intros", "bumper", "bumpers", "welcome", "video", "videos", "sermon intro" }.Any(w => Has(name, w)))
            return still ? MotionKind.Title : MotionKind.MiniMovie;
        if (new[] { "still", "stills", "image", "images", "photo", "photos", "picture", "pictures" }.Any(w => Has(name, w))) return MotionKind.Still;
        return null;
    }

    // "5 min", "5min", "5 minute", "05 00", "5 00", "10m".
    private static int? MinutesIn(string words)
    {
        if (MinutesWord().Match(words) is { Success: true } m) return Math.Clamp(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), 1, 60);
        if (ClockWord().Match(words) is { Success: true } c) return Math.Clamp(int.Parse(c.Groups[1].Value, CultureInfo.InvariantCulture), 1, 60);
        return null;
    }

    private static bool Has(string words, string word) => (" " + words + " ").Contains(" " + word + " ", StringComparison.Ordinal);

    /// <summary>
    /// A name as plain lower-case words: "MW_ChristmasGlow_CountDown_5min" → "mw christmas glow count down 5 min".
    /// Capitals inside a word start a new word; numbers stand apart from letters.
    /// </summary>
    public static string Words(string name)
    {
        var spaced = CamelBreak().Replace(name, " ");
        spaced = NumberBreak().Replace(spaced, " ");
        spaced = NotWord().Replace(spaced, " ");
        return Moments.Plain(spaced);
    }

    // MARK: Reading the folder

    private sealed record CachedLength(string Relative, long Size, long Ticks, double? Seconds);

    /// <summary>
    /// Lists every video and picture under <paramref name="folder"/> and describes each by its
    /// folder and file name. A file is opened only when its length matters and the name doesn't
    /// say it (a countdown with no "5 min" in its name), only when it is on this PC (a cloud
    /// file that is online-only is never pulled down), and only when the cache doesn't know it.
    /// <paramref name="length"/> reads a length (null when it can't). Off the UI thread; stops
    /// when <paramref name="cancel"/> is cancelled.
    /// </summary>
    public static MotionIndex Scan(string folder, Func<string, double?> length, string? cachePath = null, CancellationToken cancel = default)
    {
        if (!Directory.Exists(folder)) return new MotionIndex([], folder);
        var cache = ReadCache(cachePath);
        var fresh = new List<CachedLength>();
        var files = new List<MotionFile>();
        IEnumerable<string> paths;
        try
        {
            paths = Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System })
                .Where(p => VideoExtensions.Contains(System.IO.Path.GetExtension(p).ToLowerInvariant()) || StillExtensions.Contains(System.IO.Path.GetExtension(p).ToLowerInvariant()))
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new MotionIndex([], folder);
        }
        foreach (var path in paths)
        {
            cancel.ThrowIfCancellationRequested();
            var relative = System.IO.Path.GetRelativePath(folder, path).Replace('\\', '/');
            double? seconds = null;
            try
            {
                var info = new FileInfo(path);
                var known = cache.GetValueOrDefault(relative);
                var byName = Classify(path, relative, null);
                if (StillExtensions.Contains(info.Extension.ToLowerInvariant())) seconds = null;
                else if (known is not null && known.Size == info.Length && known.Ticks == info.LastWriteTimeUtc.Ticks) seconds = known.Seconds;
                else if (byName.Kind == MotionKind.Countdown && byName.Minutes is null && IsOnThisPc(info)) seconds = length(path);
                fresh.Add(new CachedLength(relative, info.Length, info.LastWriteTimeUtc.Ticks, seconds));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            files.Add(Classify(path, relative, seconds));
        }
        WriteCache(cachePath, fresh);
        return new MotionIndex(files, folder);
    }

    /// <summary>False for a cloud file that is only a placeholder (Google Drive or OneDrive "online only"): opening it would download it.</summary>
    public static bool IsOnThisPc(FileInfo info)
    {
        const FileAttributes recallOnOpen = (FileAttributes)0x40000, recallOnDataAccess = (FileAttributes)0x400000;
        return (info.Attributes & (FileAttributes.Offline | recallOnOpen | recallOnDataAccess)) == 0;
    }

    private static Dictionary<string, CachedLength> ReadCache(string? path)
    {
        try
        {
            if (path is null || !File.Exists(path)) return [];
            var list = JsonSerializer.Deserialize<List<CachedLength>>(File.ReadAllText(path)) ?? [];
            return list.GroupBy(c => c.Relative, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static void WriteCache(string? path, List<CachedLength> entries)
    {
        if (path is null) return;
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            var temp = path + ".partial";
            File.WriteAllText(temp, JsonSerializer.Serialize(entries));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    [GeneratedRegex(@"(?<=\p{Ll})(?=\p{Lu})|(?<=\p{Lu})(?=\p{Lu}\p{Ll})", RegexOptions.CultureInvariant)]
    private static partial Regex CamelBreak();

    [GeneratedRegex(@"(?<=\p{L})(?=\p{N})|(?<=\p{N})(?=\p{L})", RegexOptions.CultureInvariant)]
    private static partial Regex NumberBreak();

    [GeneratedRegex(@"[^\p{L}\p{N}]+", RegexOptions.CultureInvariant)]
    private static partial Regex NotWord();

    [GeneratedRegex(@"\b(\d{1,2}) (?:min|mins|minute|minutes|m)\b", RegexOptions.CultureInvariant)]
    private static partial Regex MinutesWord();

    [GeneratedRegex(@"\b(\d{1,2}) 00\b", RegexOptions.CultureInvariant)]
    private static partial Regex ClockWord();
}
