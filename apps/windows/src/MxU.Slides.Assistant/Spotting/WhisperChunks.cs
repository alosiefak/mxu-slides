using System.Text.RegularExpressions;

namespace MxU.Slides.Assistant.Spotting;

/// <summary>
/// A piece of sound to hand to Whisper, or (with no samples) a pause: the preacher stopped
/// talking, so any words held back at the last cut can be let go.
/// </summary>
/// <param name="Samples">16 kHz mono samples from -1 to 1; null for a pause.</param>
/// <param name="Start">Where the piece starts, in seconds from when listening began.</param>
/// <param name="Forced">True when the piece was cut because it got too long, not at a pause in speech: the next piece then starts a little earlier, overlapping this one.</param>
public sealed record SoundWindow(float[]? Samples, double Start, bool Forced)
{
    public bool IsPause => Samples is null;

    public double Seconds => Samples is null ? 0 : Samples.Length / (double)WhisperChunker.Rate;
}

/// <summary>
/// Cuts a live stream of sound into pieces for Whisper. Whisper hears a whole piece at a time,
/// not word by word, so the pieces must be short for a reference to reach the operator within a
/// few seconds, and should end where the preacher pauses, so no reference is cut in half.
/// <list type="bullet">
/// <item><b>A pause ends a piece:</b> after at least <see cref="MinSeconds"/>, a
/// <see cref="PauseSeconds"/> stretch of quiet closes it.</item>
/// <item><b>A long sentence is cut anyway</b> at <see cref="MaxSeconds"/>. The next piece then
/// begins <see cref="OverlapSeconds"/> earlier, so a word on the cut is heard whole once, and
/// <see cref="WhisperJoiner"/> takes out the words heard twice.</item>
/// <item><b>Quiet is not sent.</b> Whisper invents words in silence ("Thank you."), so stretches
/// with no speech are thrown away, keeping only a moment before the first word.</item>
/// </list>
/// "Quiet" is measured against the room: the level of the quietest moments is tracked, and
/// speech is anything clearly above it. Not thread-safe: one thread feeds it.
/// </summary>
public sealed class WhisperChunker
{
    public const int Rate = 16000;

    /// <summary>Loudness is judged every 30 ms.</summary>
    public const int Frame = 480;

    public const double MinSeconds = 2;
    public const double MaxSeconds = 8;
    public const double PauseSeconds = 0.6;
    public const double OverlapSeconds = 1.0;
    public const double PreRollSeconds = 0.3;

    /// <summary>A piece with less speech than this is not worth sending (a cough, a chair).</summary>
    public const double MinSpeechSeconds = 0.3;

    // Below this is quiet whatever the room: a digital silence or a muted desk.
    private const float QuietestSpeech = 0.004f;

    private readonly List<float> buffer = [];
    private long bufferStart;  // the sample number (from the start of listening) of buffer[0]
    private int analysed;      // how much of the buffer has been judged loud or quiet
    private int speechFrames;  // loud frames in this piece that weren't in the last one
    private int quietFrames;   // quiet frames in a row
    private bool overlapping;  // this piece began with the end of a cut-off one
    private float floor = 0.01f;

    /// <summary>The level of the room's quiet, tracked as it goes.</summary>
    public float NoiseFloor => floor;

    /// <summary>Speech is anything louder than this.</summary>
    public float Threshold => Math.Max(QuietestSpeech, floor * 3);

    /// <summary>Takes in more sound; returns the pieces (and pauses) it completed.</summary>
    public List<SoundWindow> Add(ReadOnlySpan<float> samples)
    {
        var done = new List<SoundWindow>();
        buffer.AddRange(samples);
        while (analysed + Frame <= buffer.Count)
        {
            var loud = Judge(analysed);
            analysed += Frame;
            if (loud) (speechFrames, quietFrames) = (speechFrames + 1, 0);
            else quietFrames++;

            if (speechFrames == 0)
            {
                // Nothing new said yet. After a cut-off piece, a pause lets its held-back words go.
                if (overlapping && quietFrames * Frame >= PauseSeconds * Rate)
                {
                    done.Add(new SoundWindow(null, Seconds(bufferStart + analysed), false));
                    overlapping = false;
                }
                if (!overlapping) KeepOnly((int)(PreRollSeconds * Rate));
            }
            else if (quietFrames * Frame >= PauseSeconds * Rate && analysed >= MinSeconds * Rate)
            {
                done.Add(Take(analysed, forced: false));
            }
            else if (analysed >= MaxSeconds * Rate)
            {
                done.Add(Take(analysed, forced: true));
            }
        }
        return done;
    }

    /// <summary>The sound has ended: whatever speech is left, as a last piece (or a pause, to let held words go).</summary>
    public List<SoundWindow> Flush()
    {
        var done = new List<SoundWindow>();
        if (speechFrames * Frame >= MinSpeechSeconds * Rate) done.Add(Take(buffer.Count, forced: false));
        if (overlapping || done.Count == 0) done.Add(new SoundWindow(null, Seconds(bufferStart + buffer.Count), false));
        buffer.Clear();
        (analysed, speechFrames, quietFrames, overlapping) = (0, 0, 0, false);
        return done;
    }

    private bool Judge(int at)
    {
        double sum = 0;
        for (var i = at; i < at + Frame; i++) sum += buffer[i] * buffer[i];
        var level = (float)Math.Sqrt(sum / Frame);
        var loud = level > Threshold;
        // The floor drops at once to a quieter moment and creeps up slowly, so a long stretch of
        // speech can't talk it up to the voice's own level.
        if (level < floor) floor = Math.Max(level, 0.0005f);
        else if (!loud) floor += (level - floor) * 0.02f;
        else floor *= 1.0005f;
        return loud;
    }

    private SoundWindow Take(int count, bool forced)
    {
        var worthIt = speechFrames * Frame >= MinSpeechSeconds * Rate;
        var window = worthIt ? new SoundWindow([.. buffer.GetRange(0, count)], Seconds(bufferStart), forced) : null;
        if (forced && worthIt)
        {
            // The next piece starts a little before this cut, so the word on the cut is heard whole.
            KeepOnly((int)(OverlapSeconds * Rate) + (buffer.Count - count));
            overlapping = true;
        }
        else
        {
            KeepOnly(buffer.Count - count);
            overlapping = false;
        }
        (speechFrames, quietFrames) = (0, 0);
        return window ?? new SoundWindow(null, Seconds(bufferStart), false);
    }

    // Drops all but the last `keep` samples, keeping `analysed` pointing at the same sound.
    private void KeepOnly(int keep)
    {
        var drop = buffer.Count - Math.Min(keep, buffer.Count);
        // Only whole judged frames are dropped, so a frame is never judged twice or skipped.
        drop -= drop % Frame;
        drop = Math.Min(drop, analysed);
        if (drop <= 0) return;
        buffer.RemoveRange(0, drop);
        bufferStart += drop;
        analysed -= drop;
    }

    private static double Seconds(long samples) => Math.Round(samples / (double)Rate, 2);
}

/// <summary>
/// Joins what Whisper heard in each piece into one stream of words, without saying twice the
/// words the overlap made it hear twice.
/// <para>
/// When a piece was cut mid-sentence, its last <see cref="HeldWords"/> words are held back: they
/// were said right on the cut, so the next piece (which starts a second earlier) hears them
/// better, with what follows. Without this, "John three | sixteen" would be offered as John 3
/// first. Held words are let go at the next piece or the next pause.
/// </para>
/// </summary>
public sealed class WhisperJoiner
{
    /// <summary>Words held back from a piece that was cut mid-sentence.</summary>
    public const int HeldWords = 3;

    // How far back the words heard twice are looked for (about the overlap's second, and some).
    private const int Seam = 10;

    private readonly List<string> said = [];  // the last words let go (for finding the seam)
    private List<string> held = [];
    private bool overlapped;

    /// <summary>Takes what Whisper heard in one piece; returns the words to pass on now (perhaps "").</summary>
    public string Add(string heard, bool forced)
    {
        var words = heard.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
        if (overlapped)
        {
            // The new piece began a second before the last cut, so its first words repeat the end
            // of what came before. Where they repeat it word for word (said, then held), they go.
            // Where they repeat only what was already said, the new piece heard the held words
            // differently, and better (it heard what followed too), so its version wins.
            var repeat = Repeat([.. said, .. held], words);
            if (repeat == 0 && held.Count > 0 && Repeat(said, words) is > 0 and var already)
            {
                repeat = already;
                held = [];
            }
            words.RemoveRange(0, repeat);
        }
        var all = held.Concat(words).ToList();
        held = forced ? all.TakeLast(Math.Min(HeldWords, all.Count)).ToList() : [];
        var now = all.Take(all.Count - held.Count).ToList();
        overlapped = forced;
        return Let(now);
    }

    /// <summary>The preacher paused (or the sound ended): the held words go.</summary>
    public string Pause()
    {
        var now = held;
        held = [];
        overlapped = false;
        return Let(now);
    }

    // How many first words of `words` repeat the last words of `before` (0 when none do).
    private static int Repeat(List<string> before, List<string> words)
    {
        for (var k = Math.Min(Math.Min(before.Count, words.Count), Seam); k >= 1; k--)
        {
            if (Enumerable.Range(0, k).All(i => Same(before[before.Count - k + i], words[i]))) return k;
        }
        return 0;
    }

    private string Let(List<string> words)
    {
        said.AddRange(words);
        if (said.Count > Seam) said.RemoveRange(0, said.Count - Seam);
        return string.Join(' ', words);
    }

    // The same word, whatever its case or the punctuation Whisper put after it.
    private static bool Same(string a, string b) => string.Equals(Bare(a), Bare(b), StringComparison.OrdinalIgnoreCase);

    private static string Bare(string word) => new([.. word.Where(c => char.IsLetterOrDigit(c) || c == ':')]);
}

/// <summary>Tidies what Whisper wrote before it reaches the spotter and the captions.</summary>
public static partial class WhisperText
{
    /// <summary>
    /// The prompt Whisper is given before each piece: the Bible's books, spelled as the app
    /// spells them, and references written with digits. Whisper takes it as what came before, so
    /// it spells "Habakkuk" right and tends to write "John 3:16" rather than "John three sixteen".
    /// </summary>
    public static string Prompt { get; } =
        string.Join(", ", MxU.Slides.Core.Scripture.BibleBooks.All.Select(b => b.Name)) + ". Turn with me to John 3:16 and Romans 8:28.";

    /// <summary>
    /// The words, without Whisper's sound labels ("[BLANK_AUDIO]", "(music)") and without an
    /// echo of the prompt (a list of book names, which it sometimes writes over near-silence).
    /// </summary>
    public static string Clean(string heard)
    {
        var text = Labels().Replace(heard, " ");
        text = Spaces().Replace(text, " ").Trim();
        if (text.Length == 0) return "";
        // Three or more book names in a row with only commas between is the prompt, not the preacher.
        var parts = text.TrimEnd('.').Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var books = parts.Count(p => MxU.Slides.Core.Scripture.BibleBooks.All.Any(b => string.Equals(b.Name, p, StringComparison.OrdinalIgnoreCase)));
        return books >= 3 && books * 2 >= parts.Length ? "" : text;
    }

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)|\*[^*]*\*|♪+")]
    private static partial Regex Labels();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
