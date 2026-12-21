using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using MxU.Slides.Assistant.Spotting;
using MxU.Slides.Core.Scripture;
using MxU.Slides.Windows.Rendering;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows.Infrastructure;

/// <summary>
/// "Listen for scripture" for a whole sermon (the fix of 2026-12-21: it worked, then froze, and
/// was slow). A long sermon is made with Windows' own voice: made-up words with many references,
/// said many ways (whole chapters, chapter and verse split by a pause, repeats). It is played
/// into the real speech worker running Whisper, at the speed of speech, with the real Bible
/// window open, as on a Sunday. Every 30 seconds it notes how long the UI thread was blocked,
/// memory, handles, and the listeners the media hub holds; at the end, how long each reference
/// took from being said to being offered.
/// <list type="bullet">
/// <item>Fifteen minutes when named on its own (<c>-Only ListenSoak</c>), two in a full run;
/// <c>MXU_LISTEN_SOAK_MINUTES</c> sets it.</item>
/// <item>The numbers go in the report and in listen-soak.csv; the UI thread's stack at each block
/// over a quarter of a second in listen-soak-freezes.txt.</item>
/// </list>
/// Skipped without the Whisper model on this PC (never downloaded) or a voice. Picture ls-1.
/// </summary>
public sealed partial class SelfTest
{
    private async Task ListenSoakCheck()
    {
        var minutes = double.TryParse(Environment.GetEnvironmentVariable("MXU_LISTEN_SOAK_MINUTES"), NumberStyles.Float, CultureInfo.InvariantCulture, out var set) && set > 0
            ? set : Only?.Contains("ListenSoak") == true ? 15 : 2;
        if (WhisperModelOnThisPc() is not { } real)
        {
            Skip("listening to a whole sermon", "this PC has no Whisper model file (models\\ggml-small.en.bin)");
            return;
        }
        var scratch = Path.Combine(Path.GetTempPath(), $"MxU self-test soak {Guid.NewGuid():N}");
        Directory.CreateDirectory(scratch);
        var (engineBefore, modelBefore) = (model.Settings.SpeechEngine, model.Settings.WhisperModelPath);
        BibleWindow? panel = null;
        try
        {
            model.ClearAllCommand.Execute(null);
            model.Scripture.Query = "";
            model.Spots.Clear();
            var wav = Path.Combine(scratch, "long-sermon.wav");
            var said = await Task.Run(() => SpeakLongSermon(wav, minutes));
            if (said is null)
            {
                Skip("listening to a whole sermon", "Windows has no text-to-speech voice to make the test sermon with");
                return;
            }
            model.Settings.SpeechEngine = "whisper";
            model.SetWhisperModel(real);
            panel = BibleWindow.Open(window, model);
            await Delay(800);
            await ListenForAWholeSermon(wav, said, minutes, panel);
        }
        finally
        {
            model.StopSpotter();
            panel?.Close();
            model.Settings.SpeechEngine = engineBefore;
            model.SetWhisperModel(modelBefore);
            model.ClearAllCommand.Execute(null);
            model.Scripture.Query = "";
            try { Directory.Delete(scratch, recursive: true); }
            catch (IOException) { }
        }
    }

    /// <summary>A reference as the sermon says it: where in the sound it was finished, and the passage the spotter should offer.</summary>
    private sealed record SaidReference(double At, string Expected, string Way);

    // The sermon's parts. Each reference is said as a preacher says it; "|" is a pause of a second
    // and a half (Whisper hears the two halves as two pieces), and "{r}" is where the reference
    // has been said in full (a bookmark, so its time in the sound is known).
    private static readonly (string Words, string Expected)[] SoakReferences =
    [
        ("Open your Bibles to John chapter three verse sixteen.{r}", "John 3:16"),
        ("Paul writes in Romans eight twenty eight{r} that all things work together for good.", "Romans 8:28"),
        ("Turn with me to Ephesians chapter two.|Verse eight.{r}", "Ephesians 2:8"),
        ("Psalm twenty three.{r} The Lord is my shepherd.", "Psalm 23"),
        ("Look at Isaiah forty, verse thirty one.{r}", "Isaiah 40:31"),
        ("First Corinthians thirteen, verses four to seven.{r}", "1 Corinthians 13:4-7"),
        ("Philippians four thirteen{r} is not about winning a football match.", "Philippians 4:13"),
        ("Hebrews chapter eleven,|verse one.{r}", "Hebrews 11:1"),
        ("We are reading the whole of Matthew chapter five{r} this month.", "Matthew 5"),
        ("Psalm one hundred and nineteen, verse one hundred and five.{r}", "Psalm 119:105"),
        ("Go back to Genesis one verse one.{r}", "Genesis 1:1"),
        ("Proverbs three five{r} says trust with all your heart.", "Proverbs 3:5"),
        ("Jeremiah twenty nine eleven.{r}", "Jeremiah 29:11"),
        ("And Micah chapter six,|verse eight{r}, is the question.", "Micah 6:8"),
        ("James one verse five{r} tells us to ask for wisdom.", "James 1:5"),
        ("Luke chapter fifteen{r} has three lost things in it.", "Luke 15"),
        ("Galatians five twenty two.{r}", "Galatians 5:22"),
    ];

    private static readonly string[] SoakWords =
    [
        "Good morning church, it is good to be in the house today.",
        "This week we have been thinking about the gift that nobody can earn.",
        "I want you to hold on to this one thought as we go.",
        "Some of you came in this morning carrying a heavy week.",
        "The children will go out to their classes after the next song.",
        "Grace is not a reward for the good, it is a rescue for the lost.",
        "Let me tell you about my grandmother's kitchen in the village.",
        "She would cook for anyone who came to the door, invited or not.",
        "That is what welcome looks like when it has hands and feet.",
        "Turn to your neighbour and tell them, you are welcome here.",
        "We will not rush this, so take your time and find the page.",
        "If you do not have a Bible, the words are on the screen.",
        "There is a difference between knowing about someone and knowing them.",
        "Faith is not the absence of questions, it is trust in the middle of them.",
        "Write this down if you are taking notes this morning.",
        "When the storm came, the house on the rock was still standing.",
        "Some of us build quickly and wonder why it does not last.",
        "Patience is love that is willing to wait.",
        "I remember the first time I preached, my hands were shaking.",
        "We are a family, and families make room at the table.",
    ];

    // Made with Windows' voice: about `minutes` of it, cycling through the references and words above.
    private static List<SaidReference>? SpeakLongSermon(string wav, double minutes)
    {
        using var voice = new SpeechSynthesizer();
        if (voice.GetInstalledVoices().Count == 0) return null;
        voice.Rate = 0;
        voice.SetOutputToWaveFile(wav, SpeechWorker.Format);
        var said = new List<SaidReference>();
        var marks = new Dictionary<string, (string Expected, string Way)>();
        voice.BookmarkReached += (_, e) =>
        {
            if (marks.TryGetValue(e.Bookmark, out var mark)) said.Add(new SaidReference(e.AudioPosition.TotalSeconds, mark.Expected, mark.Way));
        };
        var prompt = new PromptBuilder();
        var seconds = 0.0; // a rough guess while building: about 2.6 words a second
        var (r, w) = (0, 0);
        while (seconds < minutes * 60)
        {
            for (var i = 0; i < 3; i++, w++)
            {
                var words = SoakWords[w % SoakWords.Length];
                prompt.AppendText(words);
                prompt.AppendBreak(TimeSpan.FromMilliseconds(500));
                seconds += words.Split(' ').Length / 2.6 + 0.5;
            }
            var (text, expected) = SoakReferences[r % SoakReferences.Length];
            var parts = text.Split('|');
            for (var p = 0; p < parts.Length; p++)
            {
                if (p > 0) prompt.AppendBreak(TimeSpan.FromMilliseconds(1500));
                var at = parts[p].IndexOf("{r}", StringComparison.Ordinal);
                prompt.AppendText(at < 0 ? parts[p] : parts[p][..at]);
                if (at >= 0)
                {
                    var name = $"r{r}";
                    marks[name] = (expected, text.Replace("{r}", "", StringComparison.Ordinal));
                    prompt.AppendBookmark(name);
                    prompt.AppendText(parts[p][(at + 3)..]);
                }
                seconds += parts[p].Split(' ').Length / 2.6 + (p > 0 ? 1.5 : 0);
            }
            prompt.AppendBreak(TimeSpan.FromMilliseconds(700));
            r++;
        }
        voice.Speak(prompt);
        return said;
    }

    private async Task ListenForAWholeSermon(string wav, List<SaidReference> said, double minutes, BibleWindow panel)
    {
        var sound = await File.ReadAllBytesAsync(wav);
        var seconds = (sound.Length - 44) / 32000.0;
        // The sermon starts once Whisper is ready (silence before), so no speech is lost while the model loads.
        var feeder = new SoakSermon(sound);
        await model.StartSpotterAsync(feeder.Attach);
        var ready = await Until(() => model.SpotterStatus, status => status.StartsWith("Listening", StringComparison.Ordinal) || !model.SpotterListening, 90000);
        if (!model.SpotterListening)
        {
            Check($"Whisper starts for the long sermon ({ready})", false);
            return;
        }
        // Each passage offered, and when (on the sermon's clock).
        var offered = new List<(double At, string Display)>();
        model.Spots.CollectionChanged += (_, e) =>
        {
            if (e.NewItems is null) return;
            foreach (Spot spot in e.NewItems) offered.Add((feeder.Seconds, spot.Display));
        };
        using var watcher = new SoakWatcher(window.Dispatcher);
        var rows = new StringBuilder("minute,longest block ms,blocks over 250 ms,blocks over 100 ms,managed MB,private MB,handles,GDI,USER,media listeners,passages offered,slides in the preview,Whisper pace,dropped\n");
        var samples = new List<SoakSample>();
        var me = Process.GetCurrentProcess();
        feeder.Go();
        var clock = Stopwatch.StartNew();
        report.AppendLine($"NOTE  listening to a {seconds / 60:0.0}-minute sermon with {said.Count} references said ({Environment.ProcessorCount} logical processors, Whisper on {WhisperWorker.Threads} threads)");
        while (clock.Elapsed.TotalSeconds < seconds + 25 && model.SpotterListening)
        {
            await Delay(30000);
            me.Refresh();
            var (longest, over250, over100) = watcher.TakeWindow();
            var sample = new SoakSample(clock.Elapsed.TotalMinutes, longest, over250, over100, GC.GetTotalMemory(false) / 1048576.0, me.PrivateMemorySize64 / 1048576.0,
                me.HandleCount, GuiObjects(me, 0), GuiObjects(me, 1), MediaListeners(), model.Spots.Count, model.Scripture.Pages.Count, model.SpotterPace, model.SpotterDropped);
            samples.Add(sample);
            rows.AppendLine(sample.Csv);
        }
        var listened = clock.Elapsed;
        Save(panel, "ls-1-listened-to-a-whole-sermon");
        model.StopSpotter();
        await File.WriteAllTextAsync(Path.Combine(folder, "listen-soak.csv"), rows.ToString());
        await File.WriteAllTextAsync(Path.Combine(folder, "listen-soak-freezes.txt"), watcher.Stacks);
        if (samples.Count < 2)
        {
            Check("the long sermon was listened to", false);
            return;
        }

        // From the reference being said to its passage being offered (first offer after it was said, within 40 s).
        var delays = new List<double>();
        var missed = new List<string>();
        foreach (var reference in said)
        {
            var hit = offered.FirstOrDefault(o => o.Display == Display(reference.Expected) && o.At >= reference.At - 8 && o.At <= reference.At + 40);
            if (hit.Display is null) missed.Add(reference.Expected);
            else delays.Add(Math.Max(0, hit.At - reference.At));
        }
        // The spotter doesn't offer the same passage again within a minute, so a repeat inside a minute isn't a miss.
        var possible = said.Where((s, i) => !said.Take(i).Any(p => p.Expected == s.Expected && s.At - p.At < ScriptureSpotter.RepeatAfter.TotalSeconds)).Count();
        delays.Sort();
        double Share(double p) => delays.Count == 0 ? double.NaN : delays[Math.Clamp((int)(p * delays.Count), 0, delays.Count - 1)];
        var (first, last) = (samples.Take(Math.Max(1, samples.Count / 4)).ToList(), samples.Skip(samples.Count * 3 / 4).ToList());
        var worst = samples.Max(s => s.Longest);
        report.AppendLine(FormattableString.Invariant($"NOTE  listened {listened.TotalMinutes:0.0} min: longest UI block {worst:0} ms; {samples.Sum(s => s.Over250)} blocks over 250 ms, {samples.Sum(s => s.Over100)} over 100 ms; first quarter's longest {first.Max(s => s.Longest):0} ms, last quarter's {last.Max(s => s.Longest):0} ms"));
        report.AppendLine(FormattableString.Invariant($"NOTE  memory: managed {first[0].ManagedMb:0} → {samples[^1].ManagedMb:0} MB, private {first[0].PrivateMb:0} → {samples[^1].PrivateMb:0} MB, handles {first[0].Handles} → {samples[^1].Handles}, GDI {first[0].Gdi} → {samples[^1].Gdi}, USER {first[0].User} → {samples[^1].User}, media listeners {first[0].MediaListeners} → {samples[^1].MediaListeners}"));
        report.AppendLine(FormattableString.Invariant($"NOTE  references: {delays.Count} of {said.Count} said offered within 40 s ({possible} could be, a repeat within a minute isn't offered again); said → offered: median {Share(0.5):0.0} s, 90% within {Share(0.9):0.0} s, worst {(delays.Count > 0 ? delays[^1] : double.NaN):0.0} s; Whisper {samples[^1].Pace:0.00} s of work a second, {samples[^1].Dropped} pieces dropped"));
        if (missed.Count > 0) report.AppendLine($"NOTE  not offered in time: {string.Join(", ", missed.GroupBy(m => m).Select(g => $"{g.Key} ×{g.Count()}"))}");

        Check(FormattableString.Invariant($"listening for {listened.TotalMinutes:0} min with the Bible window open, the UI thread is never blocked for a quarter of a second (longest {worst:0} ms)"), worst < 250);
        Check(FormattableString.Invariant($"memory doesn't keep growing while listening (managed {first.Average(s => s.ManagedMb):0} → {last.Average(s => s.ManagedMb):0} MB)"),
            last.Average(s => s.ManagedMb) - first.Average(s => s.ManagedMb) < 80);
        Check($"handles and window objects don't keep growing (handles {first[0].Handles} → {samples[^1].Handles}, USER {first[0].User} → {samples[^1].User})",
            samples[^1].Handles - first[0].Handles < 300 && samples[^1].User - first[0].User < 200 && samples[^1].Gdi - first[0].Gdi < 200);
        Check($"the media hub doesn't keep every thumbnail ever drawn ({first[0].MediaListeners} → {samples[^1].MediaListeners} listeners)",
            samples[^1].MediaListeners - first[0].MediaListeners < 200);
        Check($"most references are offered ({delays.Count} of {possible})", delays.Count >= possible * 0.7);
    }

    // "Psalm 23" as the Bible names it ("Psalms 23"?): the spotter's Display, by the same parser.
    private static string Display(string reference) => PassageReference.Parse(reference)?.Display ?? reference;

    private sealed record SoakSample(double Minute, double Longest, int Over250, int Over100, double ManagedMb, double PrivateMb, int Handles, int Gdi, int User,
        int MediaListeners, int Spots, int Pages, double Pace, int Dropped)
    {
        public string Csv => FormattableString.Invariant($"{Minute:0.0},{Longest:0},{Over250},{Over100},{ManagedMb:0.0},{PrivateMb:0},{Handles},{Gdi},{User},{MediaListeners},{Spots},{Pages},{Pace:0.00},{Dropped}");
    }

    [DllImport("user32.dll")]
    private static extern int GetGuiResources(IntPtr process, int which);

    private static int GuiObjects(Process process, int which) => GetGuiResources(process.Handle, which);

    // How many listeners the media hub's MediaReady holds (each SceneView ever given the hub adds one).
    private int MediaListeners() =>
        typeof(MediaHub).GetField(nameof(MediaHub.MediaReady), BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(model.Media) is Delegate listeners
            ? listeners.GetInvocationList().Length : 0;

    /// <summary>The long sermon, played at the speed of speech once told to go; silence before that.</summary>
    private sealed class SoakSermon(byte[] wav)
    {
        private readonly CancellationTokenSource stop = new();
        private long started; // Stopwatch timestamp when the sermon began, 0 before
        private volatile bool going;

        /// <summary>Seconds into the sermon now (on its own clock: the sound handed over).</summary>
        public double Seconds => started == 0 ? 0 : Stopwatch.GetElapsedTime(Interlocked.Read(ref started)).TotalSeconds;

        public void Go() => going = true;

        public IDisposable Attach(Action<float[][], int, int> feed)
        {
            new Thread(() =>
            {
                const int block = 320;
                var samples = new float[block];
                var clock = Stopwatch.StartNew();
                long sent = 0, fed = 0;
                while (!stop.IsCancellationRequested)
                {
                    if (going && started == 0) Interlocked.Exchange(ref started, Stopwatch.GetTimestamp());
                    for (var i = 0; i < block; i++)
                    {
                        var at = 44 + (sent + i) * 2;
                        samples[i] = going && at + 1 < wav.Length ? BitConverter.ToInt16(wav, (int)at) / 32768f : 0f;
                    }
                    if (going) sent += block;
                    feed([samples], block, 16000);
                    fed += block;
                    var due = TimeSpan.FromSeconds(fed / 16000.0) - clock.Elapsed;
                    if (due > TimeSpan.Zero) Thread.Sleep(due);
                }
            }) { IsBackground = true, Name = "Self-test long sermon" }.Start();
            return new Stopper(stop);
        }

        private sealed class Stopper(CancellationTokenSource stop) : IDisposable
        {
            public void Dispose() => stop.Cancel();
        }
    }

    /// <summary>
    /// Pings the UI thread ten times a second from its own thread and keeps, for each window of time,
    /// the longest wait and how many were long; at a block over a quarter of a second it saves the UI
    /// thread's stack (at most 25 times) with what UiWork says it was doing.
    /// </summary>
    private sealed class SoakWatcher : IDisposable
    {
        private readonly Dispatcher dispatcher;
        private readonly int uiThreadId;
        private readonly Thread thread;
        private readonly StringBuilder stacks = new();
        private readonly Lock gate = new();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private double longest;
        private int over250, over100, captured;
        private volatile bool done;

        public SoakWatcher(Dispatcher dispatcher)
        {
            this.dispatcher = dispatcher;
            uiThreadId = dispatcher.Thread.ManagedThreadId;
            thread = new Thread(Watch) { IsBackground = true, Name = "MxU self-test soak watcher" };
            thread.Start();
        }

        public string Stacks { get { lock (stacks) return stacks.ToString(); } }

        /// <summary>The longest block since the last call, and how many were over 250 ms and 100 ms.</summary>
        public (double Longest, int Over250, int Over100) TakeWindow()
        {
            lock (gate)
            {
                var result = (longest, over250, over100);
                (longest, over250, over100) = (0, 0, 0);
                return result;
            }
        }

        private void Watch()
        {
            while (!done)
            {
                var asked = Stopwatch.GetTimestamp();
                var ping = dispatcher.InvokeAsync(() => { }, DispatcherPriority.Normal).Task;
                var capture = 0.0;
                if (!ping.Wait(250) && !done)
                {
                    var doing = UiWork.Current ?? "(nothing labelled)";
                    if (captured < 25)
                    {
                        captured++;
                        var reading = Stopwatch.GetTimestamp();
                        var described = ThreadStacks.Describe(uiThreadId, maxFrames: 30);
                        capture = Stopwatch.GetElapsedTime(reading).TotalMilliseconds;
                        lock (stacks) stacks.AppendLine($"--- at {clock.Elapsed.TotalMinutes:0.00} min, {Stopwatch.GetElapsedTime(asked).TotalMilliseconds - capture:0} ms in, during: {doing} ---").AppendLine(described.Split("\nThread ", 2)[0]);
                    }
                    ping.Wait(TimeSpan.FromSeconds(60));
                }
                var waited = Math.Max(0, Stopwatch.GetElapsedTime(asked).TotalMilliseconds - capture);
                lock (gate)
                {
                    longest = Math.Max(longest, waited);
                    if (waited > 250) over250++;
                    if (waited > 100) over100++;
                }
                Thread.Sleep(100);
            }
        }

        public void Dispose()
        {
            done = true;
            thread.Join(TimeSpan.FromSeconds(2));
        }
    }
}
