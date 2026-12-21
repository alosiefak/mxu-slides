using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace MxU.Slides.Assistant.Spotting;

/// <summary>
/// Whisper inside the speech worker (Phase 20): <c>MxUSlides.exe --speech-worker --engine whisper
/// --model &lt;file&gt;</c>. It is the same low-priority process, fed down the same pipe, as Windows'
/// recognizer (<see cref="SpeechWorker"/>), so a crash or a hang in Whisper's native code can't
/// touch the show. It writes the same lines of JSON, so the spotter and the captions read it
/// exactly as they read Windows' recognizer.
/// <list type="number">
/// <item>Sound is cut into pieces of 2 to 8 seconds at the preacher's pauses (<see cref="WhisperChunker"/>).</item>
/// <item>Each piece is heard by Whisper on the processor, with the Bible's book names as its prompt.</item>
/// <item>The pieces' words are joined without repeats (<see cref="WhisperJoiner"/>) and written out.</item>
/// </list>
/// If Whisper falls behind, the oldest waiting pieces are dropped (and counted), as Windows'
/// recognizer drops old sound. If it can't load at all, the worker says why and listens with
/// Windows' recognizer instead, on the same sound.
/// </summary>
public static class WhisperWorker
{
    /// <summary>After <see cref="SpeechWorker.Switch"/>: which recognizer ("windows" or "whisper").</summary>
    public const string EngineSwitch = "--engine";

    /// <summary>After <see cref="SpeechWorker.Switch"/>: Whisper's model file.</summary>
    public const string ModelSwitch = "--model";

    /// <summary>After <see cref="SpeechWorker.Switch"/>: "off" keeps Whisper on the processor (the graphics card is tried first otherwise).</summary>
    public const string GpuSwitch = "--gpu";

    /// <summary>After <see cref="SpeechWorker.Switch"/>: how many processor threads Whisper uses (for measuring; <see cref="Threads"/> otherwise).</summary>
    public const string ThreadsSwitch = "--threads";

    /// <summary>Live, at most this many pieces wait for Whisper; past it, the oldest is dropped.</summary>
    public const int MostWaiting = 2;

    /// <summary>
    /// The processor threads Whisper uses: half the PC's, at least two and at most six. The worker
    /// runs below normal priority, so the show still gets the processor first.
    /// </summary>
    /// <summary>Whisper's encoder looks at 50 steps a second; this covers a piece of up to 8.9 seconds.</summary>
    public const int AudioContext = 448;

    public static int Threads => Math.Clamp(Environment.ProcessorCount / 2, 2, 6);

    /// <summary>The graphics card Whisper was put on (in this worker), or null on the processor.</summary>
    public static string? Device { get; private set; }

    /// <summary>
    /// Loads the model and listens until the sound ends. Returns false, having written nothing,
    /// when Whisper can't be loaded (<paramref name="problem"/> says why): the caller then uses
    /// Windows' recognizer on the same, still unread, sound.
    /// </summary>
    /// <param name="wav">A .wav file to transcribe (16 kHz, 16-bit, one channel); null to listen to <paramref name="input"/>.</param>
    /// <param name="gpu">
    /// True to try the graphics card first (the Vulkan build of whisper.cpp), falling back to the
    /// processor build when it won't load (no Vulkan driver, no card). False for the processor only.
    /// </param>
    public static bool Run(string model, string? wav, Stream? input, TextWriter output, CancellationToken cancel, out string? problem, bool gpu = true, int? threads = null)
    {
        WhisperFactory factory;
        WhisperProcessor processor;
        try
        {
            if (SpeechEngines.ModelProblem(model) is { } bad) throw new FileNotFoundException(bad);
            // Fix of 2026-12-21: on the processor Whisper took 0.5 to 1 s of work for each second
            // of speech on the church laptop (an i5 with six cores, while the show ran too), so
            // references came late and sound was dropped. On its GTX 1650, through Vulkan, it takes
            // about 0.16 (measured: docs/fixes/listen-freeze.md), and the processor is left to the
            // show. Only a dedicated card: on the Intel chip beside it Whisper is slower than on
            // the processor (VulkanDevices.cs).
            var card = gpu ? VulkanDevices.Best(VulkanDevices.List()) : null;
            gpu = card is not null;
            Device = card?.Name;
            // (GpuDevice below picks it: setting GGML_VK_VISIBLE_DEVICES from here doesn't reach
            // whisper.cpp, whose C runtime read the environment when the process started.)
            // Whisper.net tries the builds in this order and uses the first that loads.
            RuntimeOptions.RuntimeLibraryOrder = gpu ? [RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx] : [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
            // Flash attention helps on the processor (measured in Phase 20) but on the card it is
            // three times slower (0.36 s of work a second against 0.16 without it), so it is off there.
            factory = WhisperFactory.FromPath(model, new WhisperFactoryOptions { UseGpu = gpu, GpuDevice = card?.Index ?? 0, UseFlashAttention = !gpu });
            processor = factory.CreateBuilder()
                .WithLanguage("en")
                .WithPrompt(WhisperText.Prompt)
                .WithThreads(threads ?? Threads)
                .WithNoContext() // each piece starts from the prompt, not from the last piece's words, so one mishearing doesn't carry on
                .WithSingleSegment()
                // Whisper is made for 30-second pieces and, left alone, pads every piece to 30
                // seconds and does all that work. Ours are at most 8, so it is told to look at a
                // little over 8 seconds' worth: about a quarter of the work (measured: see the docs).
                .WithAudioContextSize(AudioContext)
                .Build();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            problem = e.Message;
            return false;
        }
        problem = null;
        using (factory)
        using (processor)
        {
            Listen(processor, Path.GetFileNameWithoutExtension(model), wav, input, output, cancel);
        }
        return true;
    }

    private static void Listen(WhisperProcessor processor, string modelName, string? wav, Stream? input, TextWriter output, CancellationToken cancel)
    {
        var gate = new Lock();
        void Say(object line)
        {
            var json = JsonSerializer.Serialize(line);
            lock (gate) output.WriteLine(json);
        }
        // "ggml-small.en" → "Whisper small.en"
        // "Whisper small.en, on the graphics card (NVIDIA GeForce GTX 1650…)" or "…, on the processor"
        var where = RuntimeOptions.LoadedLibrary == RuntimeLibrary.Vulkan ? $"on the graphics card ({Device ?? "Vulkan"})" : "on the processor";
        Say(new { t = "ready", recognizer = $"Whisper {modelName.Replace("ggml-", "", StringComparison.Ordinal)}, {where}" });

        // A file isn't live: nothing is dropped, every piece waits its turn.
        var live = wav is null;
        var pieces = new BlockingCollection<SoundWindow>();
        var dropped = 0;
        var reader = new Thread(() =>
        {
            var chunker = new WhisperChunker();
            void Send(List<SoundWindow> done)
            {
                foreach (var piece in done)
                {
                    pieces.Add(piece);
                    // Whisper is behind: the oldest sound waiting goes, never the newest.
                    while (live && pieces.Count(p => !p.IsPause) > MostWaiting && pieces.TryTake(out var old))
                    {
                        if (!old.IsPause) Interlocked.Increment(ref dropped);
                    }
                }
            }
            try
            {
                using var sound = wav is null ? input! : OpenWav(wav);
                var bytes = new byte[3200]; // a tenth of a second
                var samples = new float[bytes.Length / 2];
                var leftover = -1;
                int read;
                while (!cancel.IsCancellationRequested && (read = sound.Read(bytes, 0, bytes.Length)) > 0)
                {
                    // A pipe can hand over an odd number of bytes: keep the half sample for next time.
                    var count = 0;
                    var at = 0;
                    if (leftover >= 0)
                    {
                        samples[count++] = (short)(leftover | (bytes[0] << 8)) / 32768f;
                        at = 1;
                        leftover = -1;
                    }
                    for (; at + 1 < read; at += 2) samples[count++] = (short)(bytes[at] | (bytes[at + 1] << 8)) / 32768f;
                    if (at < read) leftover = bytes[at];
                    Send(chunker.Add(samples.AsSpan(0, count)));
                }
                Send(chunker.Flush());
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidDataException) { }
            pieces.CompleteAdding();
        }) { IsBackground = true, Name = "Whisper sound in" };
        reader.Start();

        var joiner = new WhisperJoiner();
        void Pass(string words, double at)
        {
            if (words.Length > 0) Say(new { t = "heard", src = "whisper", text = words, at, conf = 0.9 });
        }
        try
        {
            foreach (var piece in pieces.GetConsumingEnumerable(cancel))
            {
                if (piece.IsPause)
                {
                    Pass(joiner.Pause(), piece.Start);
                    continue;
                }
                var work = Stopwatch.StartNew();
                var text = string.Join(' ', processor.Hear(piece.Samples!).Select(s => WhisperText.Clean(s.Text)).Where(t => t.Length > 0));
                work.Stop();
                Pass(joiner.Add(text, piece.Forced), piece.Start);
                // What a second of speech costs (the self-test and the strip report it).
                Say(new { t = "pace", audio = Math.Round(piece.Seconds, 2), work = Math.Round(work.Elapsed.TotalSeconds, 2), dropped = Volatile.Read(ref dropped) });
            }
        }
        catch (OperationCanceledException) { }
        Pass(joiner.Pause(), 0);
        Say(new { t = "end" });
    }

    /// <summary>The samples of a .wav file (16 kHz, 16-bit, one channel): the stream from its "data" chunk on.</summary>
    private static Stream OpenWav(string path)
    {
        var file = File.OpenRead(path);
        using var head = new BinaryReader(file, System.Text.Encoding.ASCII, leaveOpen: true);
        if (new string(head.ReadChars(4)) != "RIFF") throw new InvalidDataException("not a .wav file");
        head.ReadInt32();
        head.ReadChars(4); // WAVE
        while (file.Position + 8 <= file.Length)
        {
            var id = new string(head.ReadChars(4));
            var size = head.ReadInt32();
            if (id == "data") return file;
            file.Seek(size + (size & 1), SeekOrigin.Current);
        }
        throw new InvalidDataException("the .wav file has no sound");
    }
}

/// <summary>The <c>Process</c> call as a plain list, on the calling thread.</summary>
internal static class WhisperProcessorExtensions
{
    public static IEnumerable<SegmentData> Hear(this WhisperProcessor processor, float[] samples) =>
        processor.ProcessAsync(samples).ToBlockingEnumerable();
}
