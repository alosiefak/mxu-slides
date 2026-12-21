using System.Diagnostics;
using System.Speech.Synthesis;
using System.Text.Json;
using MxU.Slides.Assistant.Spotting;
using MxU.Slides.Core.Scripture;

namespace MxU.Slides.Assistant.Tests;

/// <summary>
/// Whisper as the spotter's second recognizer (Phase 20). Most of these test the pure parts with
/// made-up sound: how the stream is cut into pieces, how the pieces' words are joined, and which
/// engine is used. <see cref="ASynthesizedSermonIsHeardByWhisper"/> runs the real model, and is
/// skipped on a PC that doesn't have the model file.
/// </summary>
public sealed class WhisperTests
{
    private static readonly Bible Kjv = BibleCatalog.BuiltIn.Load("kjv");

    // MARK: Cutting the sound into pieces

    // Made-up sound: a 200 Hz hum for "speech", near-silence for "quiet".
    private static float[] Sound(double seconds, bool speech)
    {
        var samples = new float[(int)(seconds * WhisperChunker.Rate)];
        var noise = new Random(7);
        for (var i = 0; i < samples.Length; i++)
            samples[i] = speech ? 0.3f * MathF.Sin(2 * MathF.PI * 200 * i / WhisperChunker.Rate) : (float)(noise.NextDouble() - 0.5) * 0.002f;
        return samples;
    }

    private static List<SoundWindow> Feed(WhisperChunker chunker, params (double Seconds, bool Speech)[] parts)
    {
        var done = new List<SoundWindow>();
        foreach (var (seconds, speech) in parts)
        {
            var all = Sound(seconds, speech);
            // In 20 ms blocks, as a sound card hands it over.
            for (var at = 0; at < all.Length; at += 320) done.AddRange(chunker.Add(all.AsSpan(at, Math.Min(320, all.Length - at))));
        }
        return done;
    }

    [Fact]
    public void APauseAfterASentenceEndsAPiece()
    {
        var chunker = new WhisperChunker();
        var done = Feed(chunker, (1, false), (3, true), (1, false));
        var piece = Assert.Single(done, w => !w.IsPause);
        Assert.False(piece.Forced);
        // The quiet before the first word is dropped, all but a moment's lead-in.
        Assert.InRange(piece.Start, 1 - WhisperChunker.PreRollSeconds - 0.05, 1);
        Assert.InRange(piece.Seconds, 3, 3 + WhisperChunker.PreRollSeconds + WhisperChunker.PauseSeconds + 0.1);
    }

    [Fact]
    public void QuietAloneIsNeverSent()
    {
        var chunker = new WhisperChunker();
        var done = Feed(chunker, (20, false));
        done.AddRange(chunker.Flush());
        Assert.DoesNotContain(done, w => !w.IsPause);
    }

    [Fact]
    public void ALongSentenceIsCutWithAnOverlap()
    {
        var chunker = new WhisperChunker();
        var done = Feed(chunker, (20, true)).Where(w => !w.IsPause).ToList();
        Assert.True(done.Count >= 2);
        Assert.All(done, w => Assert.True(w.Forced));
        Assert.All(done, w => Assert.InRange(w.Seconds, WhisperChunker.MaxSeconds - 0.05, WhisperChunker.MaxSeconds + 0.05));
        // Each piece begins a second before the last one ended, so the word on the cut is heard whole.
        Assert.InRange(done[1].Start - (done[0].Start + WhisperChunker.MaxSeconds - WhisperChunker.OverlapSeconds), -0.05, 0.05);
    }

    [Fact]
    public void APauseAfterACutLetsTheHeldWordsGo()
    {
        var chunker = new WhisperChunker();
        var done = Feed(chunker, (9, true), (2, false));
        Assert.True(done[0].Forced);
        Assert.Contains(done.Skip(1), w => w.IsPause || !w.Forced);
    }

    [Fact]
    public void TheRoomsHumIsQuietNotSpeech()
    {
        // A hall's steady hum, louder than a studio's silence: after a moment it is taken as the quiet.
        var chunker = new WhisperChunker();
        var hum = new float[WhisperChunker.Rate * 5];
        for (var i = 0; i < hum.Length; i++) hum[i] = 0.02f * MathF.Sin(2 * MathF.PI * 50 * i / WhisperChunker.Rate);
        var done = chunker.Add(hum);
        done.AddRange(chunker.Flush());
        Assert.DoesNotContain(done, w => !w.IsPause);
    }

    // MARK: Joining the pieces' words

    [Fact]
    public void PiecesCutAtPausesAreJoinedAsTheyAre()
    {
        var joiner = new WhisperJoiner();
        Assert.Equal("Good morning, church.", joiner.Add("Good morning, church.", forced: false));
        Assert.Equal("Turn with me to Romans 8:28.", joiner.Add("Turn with me to Romans 8:28.", forced: false));
    }

    [Fact]
    public void WordsHeardTwiceInTheOverlapAreSaidOnce()
    {
        var joiner = new WhisperJoiner();
        // The cut fell after "read": the last three words wait for the next piece.
        Assert.Equal("Later we will", joiner.Add("Later we will read John three", forced: true));
        // The next piece starts a second earlier and hears "read John three" again, then the rest.
        Assert.Equal("read John three sixteen today.", joiner.Add("read John three sixteen today.", forced: false));
    }

    [Fact]
    public void AReferenceOnTheCutIsNotOfferedHalfHeard()
    {
        // The first piece heard only "John 3"; the second, starting a second earlier, heard the
        // whole reference. "John 3" alone must never reach the spotter.
        var joiner = new WhisperJoiner();
        var first = joiner.Add("Later we will read John 3", forced: true);
        var second = joiner.Add("will read John 3:16 today.", forced: false);
        Assert.DoesNotContain("John", first, StringComparison.Ordinal);
        Assert.Equal("read John 3:16 today.", second);
        Assert.Equal(["John 3:16"], SpokenScripture.Find($"{first} {second}", Kjv).Select(f => f.Reference.Display));
    }

    [Fact]
    public void TheNewPiecesVersionOfTheHeldWordsWins()
    {
        var joiner = new WhisperJoiner();
        Assert.Equal("we turn to", joiner.Add("we turn to first Corinthians thirteen", forced: true));
        // Heard again, better: the held "first Corinthians thirteen" is replaced, not repeated.
        Assert.Equal("1 Corinthians 13:4 says love is patient.", joiner.Add("to 1 Corinthians 13:4 says love is patient.", forced: false));
    }

    [Fact]
    public void APauseLetsHeldWordsGo()
    {
        var joiner = new WhisperJoiner();
        Assert.Equal("Now turn", joiner.Add("Now turn to Psalm 23", forced: true));
        Assert.Equal("to Psalm 23", joiner.Pause());
        Assert.Equal("", joiner.Pause());
    }

    [Theory]
    [InlineData("[BLANK_AUDIO]", "")]
    [InlineData(" (upbeat music) Amen. ", "Amen.")]
    [InlineData("Genesis, Exodus, Leviticus, Numbers.", "")]
    [InlineData("Romans, Galatians and Ephesians were letters.", "Romans, Galatians and Ephesians were letters.")]
    [InlineData("Turn to John 3:16.", "Turn to John 3:16.")]
    public void WhispersLabelsAndPromptEchoesAreTakenOut(string heard, string expected) => Assert.Equal(expected, WhisperText.Clean(heard));

    // The ways Whisper really wrote references on this PC: all read by the same parser as Windows' words.
    [Theory]
    [InlineData("Turn with me to John 3, 16.", "John 3:16")]
    [InlineData("We will read John chapter 3 verse 16.", "John 3:16")]
    [InlineData("Then Habakkuk chapter 2, verse 4, and Romans 8, 28.", "Habakkuk 2:4")]
    [InlineData("Open to John 3:16.", "John 3:16")]
    public void WhispersWayOfWritingAReferenceIsRead(string heard, string expected) =>
        Assert.Equal(expected, SpokenScripture.Find(heard, Kjv).FirstOrDefault()?.Reference.Display);

    [Fact]
    public void ThePromptNamesEveryBook()
    {
        Assert.All(BibleBooks.All, b => Assert.Contains(b.Name, WhisperText.Prompt, StringComparison.Ordinal));
        Assert.Contains("John 3:16", WhisperText.Prompt, StringComparison.Ordinal);
    }

    // MARK: Choosing the engine

    [Fact]
    public void WindowsIsTheDefaultAndWhisperIsChosenByName()
    {
        Assert.Equal(SpeechEngine.Windows, SpeechEngines.Parse(null));
        Assert.Equal(SpeechEngine.Windows, SpeechEngines.Parse("something new"));
        Assert.Equal(SpeechEngine.Whisper, SpeechEngines.Parse(SpeechEngines.Id(SpeechEngine.Whisper)));
        Assert.Equal(SpeechEngine.Windows, SpeechEngines.Parse(SpeechEngines.Id(SpeechEngine.Windows)));
    }

    [Fact]
    public void TheModelIsLookedForBesideTheAppUnlessOneIsSet()
    {
        Assert.Equal(Path.Combine(@"C:\App", "Models", "ggml-small.en.bin"), SpeechEngines.ModelPath(null, @"C:\App"));
        Assert.Equal(Path.Combine(@"C:\App", "Models", "ggml-small.en.bin"), SpeechEngines.ModelPath("  ", @"C:\App"));
        Assert.Equal(@"D:\Speech\model.bin", SpeechEngines.ModelPath(@"D:\Speech\model.bin", @"C:\App"));
    }

    [Fact]
    public void AMissingOrWrongModelFileIsRefusedWithAReason()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"MxU whisper test {Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            Assert.Contains("no Whisper model", SpeechEngines.ModelProblem(Path.Combine(folder, "absent.bin")), StringComparison.Ordinal);
            var small = Path.Combine(folder, "small.bin");
            File.WriteAllBytes(small, [1, 2, 3]);
            Assert.Contains("too small", SpeechEngines.ModelProblem(small), StringComparison.Ordinal);
            var wrong = Path.Combine(folder, "wrong.bin");
            File.WriteAllBytes(wrong, new byte[2_000_000]);
            Assert.Contains("isn't a whisper.cpp", SpeechEngines.ModelProblem(wrong), StringComparison.Ordinal);
            var right = Path.Combine(folder, "right.bin");
            var bytes = new byte[2_000_000];
            BitConverter.GetBytes(0x67676d6cu).CopyTo(bytes, 0);
            File.WriteAllBytes(right, bytes);
            Assert.Null(SpeechEngines.ModelProblem(right));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void WhisperWithNoModelFallsBackToWindowsAndSaysWhy()
    {
        Assert.Equal((SpeechEngine.Windows, null), SpeechEngines.Choose(SpeechEngine.Windows, "no Whisper model"));
        Assert.Equal((SpeechEngine.Whisper, null), SpeechEngines.Choose(SpeechEngine.Whisper, null));
        var (use, why) = SpeechEngines.Choose(SpeechEngine.Whisper, "no Whisper model at X");
        Assert.Equal(SpeechEngine.Windows, use);
        Assert.Contains("no Whisper model at X", why, StringComparison.Ordinal);
        // A Whisper worker that dies before it is ready is retried with Windows; nothing else is.
        Assert.True(SpeechEngines.RetryWithWindows(SpeechEngine.Whisper, wasReady: false));
        Assert.False(SpeechEngines.RetryWithWindows(SpeechEngine.Whisper, wasReady: true));
        Assert.False(SpeechEngines.RetryWithWindows(SpeechEngine.Windows, wasReady: false));
    }

    [Fact]
    public void AWorkerThatCantLoadWhisperListensWithWindowsInstead()
    {
        // The model file isn't there: Whisper refuses before reading any sound.
        var lines = new StringWriter();
        var loaded = WhisperWorker.Run(Path.Combine(Path.GetTempPath(), "no such model.bin"), null, new MemoryStream(), lines, TestContext.Current.CancellationToken, out var problem);
        Assert.False(loaded);
        Assert.Contains("no Whisper model", problem, StringComparison.Ordinal);
        Assert.Equal("", lines.ToString());
    }

    // MARK: The real model

    /// <summary>
    /// The model, if this PC has it: <c>MXU_WHISPER_MODEL</c>, else a <c>models\ggml-small.en.bin</c>
    /// in a folder above the tests (the developer's copy beside the repo). Never downloaded.
    /// </summary>
    internal static string? RealModel()
    {
        if (Environment.GetEnvironmentVariable("MXU_WHISPER_MODEL") is { Length: > 0 } set) return File.Exists(set) ? set : null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "models", SpeechEngines.DefaultModelFile);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    [Fact]
    public void ASynthesizedSermonIsHeardByWhisper()
    {
        var model = RealModel();
        if (model is null) Assert.Skip("This PC has no Whisper model file (models\\ggml-small.en.bin).");
        var wav = Path.Combine(Path.GetTempPath(), $"MxU whisper test {Guid.NewGuid():N}.wav");
        try
        {
            using (var voice = new SpeechSynthesizer())
            {
                if (voice.GetInstalledVoices().Count == 0) Assert.Skip("This PC has no text-to-speech voice to make the test sermon with.");
                voice.Rate = -1;
                voice.SetOutputToWaveFile(wav, SpeechWorker.Format);
                // Made-up sermon words.
                voice.Speak("Good morning church. This week we have been thinking about the gift that nobody can earn. "
                    + "Open your Bibles with me. We will read John chapter three verse sixteen. "
                    + "Then Habakkuk chapter two, verse four, and Romans eight twenty eight.");
            }
            var seconds = (new FileInfo(wav).Length - 44) / 32000.0;
            var lines = new StringWriter();
            var clock = Stopwatch.StartNew();
            Assert.True(WhisperWorker.Run(model, wav, null, lines, TestContext.Current.CancellationToken, out var problem), problem);
            clock.Stop();

            var spotter = new ScriptureSpotter(() => Kjv);
            var work = 0.0;
            var text = new List<string>();
            foreach (var line in lines.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var message = JsonDocument.Parse(line).RootElement;
                switch (message.GetProperty("t").GetString())
                {
                    case "heard":
                        text.Add(message.GetProperty("text").GetString()!);
                        spotter.Hear(new Utterance(message.GetProperty("text").GetString()!, TimeSpan.FromSeconds(message.GetProperty("at").GetDouble()), 0.9, false), TestContext.Current.CancellationToken);
                        break;
                    case "pace":
                        work += message.GetProperty("work").GetDouble();
                        break;
                }
            }
            TestContext.Current.TestOutputHelper?.WriteLine(lines.ToString());
            TestContext.Current.TestOutputHelper?.WriteLine($"{seconds:0.0} s of speech took {work:0.0} s of Whisper's work ({work / seconds:0.00} s a second), {clock.Elapsed.TotalSeconds:0.0} s in all, on {WhisperWorker.Threads} threads");
            var spotted = spotter.Spots.Select(s => s.Display).ToList();
            Assert.Contains("John 3:16", spotted);
            Assert.Contains("Habakkuk 2:4", spotted);
            Assert.Contains("Romans 8:28", spotted);
            Assert.Contains(text, t => t.Contains("morning", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            File.Delete(wav);
        }
    }

    // MARK: Which graphics card (fix of 2026-12-21)

    [Fact]
    public void WhisperGoesOnTheDedicatedCardNotTheProcessorsOwnChip()
    {
        // The church laptop's list, in Vulkan's order: the Intel chip first.
        VulkanDevices.Device[] laptop = [new(0, "Intel(R) UHD Graphics", Dedicated: false), new(1, "NVIDIA GeForce GTX 1650 with Max-Q Design", Dedicated: true)];
        Assert.Equal(1, VulkanDevices.Best(laptop)?.Index);
        // Only the Intel chip (the cheap volunteer laptop): Whisper stays on the processor, which is faster there.
        Assert.Null(VulkanDevices.Best([laptop[0]]));
        Assert.Null(VulkanDevices.Best([]));
    }

    [Fact]
    public void ListingTheCardsNeverThrows()
    {
        // On a PC without a Vulkan driver the list is empty; with one, each card has a name.
        Assert.All(VulkanDevices.List(), card => Assert.False(string.IsNullOrWhiteSpace(card.Name)));
    }
}