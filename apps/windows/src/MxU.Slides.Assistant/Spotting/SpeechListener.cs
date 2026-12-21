using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;

namespace MxU.Slides.Assistant.Spotting;

/// <summary>
/// The app's side of the speech recognizer: it starts the worker process
/// (<see cref="SpeechWorker"/>), feeds it sound, reads what it hears, and measures what it costs.
/// <list type="bullet">
/// <item><b>Sound in:</b> <see cref="Feed"/> is called on the sound card's own thread, so it only
/// converts the block (to one channel at 16 kHz, the recognizer's format) and queues it; a writer
/// thread sends it down the pipe. If the worker falls behind, old sound is dropped, never the show.</item>
/// <item><b>Its cost:</b> the worker is its own process at below-normal priority, so Windows
/// gives the show's threads the processor first, and <see cref="SampleCpu"/> can say exactly how
/// much processor time recognition took.</item>
/// <item><b>Privacy:</b> the sound goes down a pipe to a process on this PC and nowhere else.</item>
/// </list>
/// </summary>
public sealed class SpeechListener : IDisposable
{
    private readonly string exe;
    // Blocks waiting to go down the pipe: about ten seconds' worth at a sound card's usual 20 ms a
    // block, which covers the second or two the worker takes to start.
    private readonly BlockingCollection<byte[]> sound = new(boundedCapacity: 500);
    private Process? process;
    private Thread? writer;
    private TimeSpan cpuAt;
    private long cpuWhen;
    private double carry; // where the next 16 kHz sample falls between two input samples
    private volatile bool stopped;
    private volatile bool ready;
    private string? gpuProblem;
    private string? wav;
    private readonly string? model;

    /// <param name="exe">The app's own .exe (<c>Environment.ProcessPath</c>): it runs itself with the worker's switch.</param>
    /// <param name="engine">Which recognizer the worker runs (Phase 20).</param>
    /// <param name="model">Whisper's model file, for <see cref="SpeechEngine.Whisper"/>.</param>
    /// <param name="gpu">Whisper tries the graphics card first (and the processor if that fails); false for the processor only.</param>
    public SpeechListener(string exe, SpeechEngine engine = SpeechEngine.Windows, string? model = null, bool gpu = true)
    {
        this.exe = exe;
        Engine = model is null ? SpeechEngine.Windows : engine;
        this.model = model;
        Gpu = gpu;
    }

    /// <summary>True while Whisper may use the graphics card; false once it couldn't, or when asked not to.</summary>
    public bool Gpu { get; private set; }

    /// <summary>The recognizer running now: Whisper becomes Windows when it couldn't start.</summary>
    public SpeechEngine Engine { get; private set; }

    /// <summary>Something the operator should know that isn't a failure: "Whisper couldn't start, so Windows' recognizer is listening".</summary>
    public event Action<string>? Noted;

    /// <summary>Whisper finished a piece: seconds of speech, seconds of work, pieces dropped so far for falling behind.</summary>
    public event Action<double, double, int>? Paced;

    /// <summary>Whisper's seconds of work per second of speech so far (0 until it has heard something; Windows' recognizer doesn't say).</summary>
    public double Pace => paceAudio > 0 ? paceWork / paceAudio : 0;

    /// <summary>Pieces of sound Whisper dropped because it was behind.</summary>
    public int Dropped { get; private set; }

    private double paceAudio, paceWork;

    /// <summary>Something was heard (raised on a reader thread).</summary>
    public event Action<Utterance>? Heard;

    /// <summary>The recognizer is up (its language, "en-GB").</summary>
    public event Action<string>? Ready;

    /// <summary>The recognizer couldn't start or stopped (words for the operator).</summary>
    public event Action<string>? Failed;

    /// <summary>The worker went away.</summary>
    public event Action? Ended;

    /// <summary>A worker process ended, with its exit code (null when it couldn't be read). Raised on a reader thread, for the log.</summary>
    public event Action<int?>? Exited;

    /// <summary>Seconds of sound (at 16 kHz) handed to the worker so far: what was heard at <c>At</c> was said about this long ago, less the piece's own length.</summary>
    public double FedSeconds => Interlocked.Read(ref fedSamples) / 16000.0;

    private long fedSamples;

    public bool IsRunning => process is { HasExited: false };

    /// <summary>All the processor time recognition has used since it started.</summary>
    public TimeSpan CpuTotal { get; private set; }

    /// <summary>Starts the worker, which then listens to whatever <see cref="Feed"/> is given.</summary>
    /// <param name="wav">A sound file (16 kHz, 16-bit, one channel) to transcribe instead; <see cref="Ended"/> is raised when it has been read through.</param>
    public void Start(string? wav = null)
    {
        this.wav = wav;
        Launch();
        writer = new Thread(Write) { IsBackground = true, Name = "Speech sound out", Priority = ThreadPriority.BelowNormal };
        writer.Start();
    }

    private void Launch()
    {
        ready = false;
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true,
        };
        start.ArgumentList.Add(SpeechWorker.Switch);
        if (wav is not null)
        {
            start.ArgumentList.Add(SpeechWorker.WavSwitch);
            start.ArgumentList.Add(wav);
        }
        if (Engine == SpeechEngine.Whisper && model is not null)
        {
            start.ArgumentList.Add(WhisperWorker.EngineSwitch);
            start.ArgumentList.Add(SpeechEngines.Id(SpeechEngine.Whisper));
            start.ArgumentList.Add(WhisperWorker.ModelSwitch);
            start.ArgumentList.Add(model);
            if (!Gpu)
            {
                start.ArgumentList.Add(WhisperWorker.GpuSwitch);
                start.ArgumentList.Add("off");
            }
        }
        process = Process.Start(start) ?? throw new InvalidOperationException("The speech recognizer didn't start.");
        // Below normal: when the PC is busy, the outputs' threads get the processor first.
        try { process.PriorityClass = ProcessPriorityClass.BelowNormal; }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        (cpuAt, cpuWhen) = (TimeSpan.Zero, Stopwatch.GetTimestamp());
        var reader = new Thread(() => Read(process)) { IsBackground = true, Name = "Speech heard" };
        reader.Start();
    }

    /// <summary>
    /// Takes a block of sound (any rate, one array per channel) from the capture thread. It's
    /// mixed to one channel and thinned to 16,000 samples a second by averaging, which is plenty
    /// for speech.
    /// </summary>
    public void Feed(float[][] channels, int frames, int sampleRate)
    {
        if (stopped || channels.Length == 0 || frames <= 0) return;
        var step = sampleRate / 16000.0;
        var bytes = new byte[((int)((frames - carry) / step) + 1) * 2];
        var count = 0;
        var at = carry;
        for (; at < frames; at += step)
        {
            // Average the input samples this output sample covers, across the channels.
            var (from, to) = ((int)at, Math.Min(frames, Math.Max((int)at + 1, (int)(at + step))));
            var sum = 0f;
            for (var frame = from; frame < to; frame++)
                foreach (var channel in channels) sum += channel[frame];
            var value = (short)Math.Clamp(sum / ((to - from) * channels.Length) * 32767f, short.MinValue, short.MaxValue);
            bytes[count++] = (byte)value;
            bytes[count++] = (byte)(value >> 8);
        }
        carry = at - frames;
        if (count == 0) return;
        if (count < bytes.Length) Array.Resize(ref bytes, count);
        Interlocked.Add(ref fedSamples, count / 2);
        // Never wait on the capture thread: when the queue is full, the oldest sound goes.
        try
        {
            while (!sound.TryAdd(bytes))
                sound.TryTake(out _);
        }
        catch (InvalidOperationException) { } // stopped meanwhile
    }

    /// <summary>
    /// The share of one processor core recognition has used since the last call (0 to 100, or a
    /// little more when it used several cores at once).
    /// </summary>
    public double SampleCpu()
    {
        if (process is not { } worker) return 0;
        try
        {
            worker.Refresh();
            var used = worker.TotalProcessorTime;
            var now = Stopwatch.GetTimestamp();
            var elapsed = Stopwatch.GetElapsedTime(cpuWhen, now);
            var percent = elapsed > TimeSpan.Zero ? (used - cpuAt) / elapsed * 100 : 0;
            (cpuAt, cpuWhen, CpuTotal) = (used, now, used);
            return Math.Max(0, percent);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return 0;
        }
    }

    private void Write()
    {
        foreach (var block in sound.GetConsumingEnumerable())
        {
            // The worker of the moment: after a fall-back to Windows' recognizer it is a new process.
            try
            {
                var pipe = process!.StandardInput.BaseStream;
                pipe.Write(block);
                pipe.Flush();
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
            {
                // That worker has gone. A block is lost while a new one starts; nothing else is.
                if (stopped) return;
            }
        }
    }

    private void Read(Process worker)
    {
        try
        {
            while (worker.StandardOutput.ReadLine() is { } line)
            {
                JsonElement message;
                try { message = JsonDocument.Parse(line).RootElement; }
                catch (JsonException) { continue; }
                switch (message.GetProperty("t").GetString())
                {
                    case "heard":
                        Heard?.Invoke(new Utterance(
                            message.GetProperty("text").GetString() ?? "", TimeSpan.FromSeconds(message.GetProperty("at").GetDouble()),
                            message.GetProperty("conf").GetDouble(), message.GetProperty("src").GetString() == "refs"));
                        break;
                    case "pace":
                        var (audio, work) = (message.GetProperty("audio").GetDouble(), message.GetProperty("work").GetDouble());
                        (paceAudio, paceWork, Dropped) = (paceAudio + audio, paceWork + work, message.GetProperty("dropped").GetInt32());
                        Paced?.Invoke(audio, work, Dropped);
                        break;
                    case "nogpu":
                        // Whisper couldn't start on the graphics card; the worker ends, and one on the processor starts below.
                        gpuProblem = message.TryGetProperty("message", out var why) ? why.GetString() : null;
                        break;
                    case "note":
                        // The worker couldn't load Whisper and is listening with Windows' recognizer.
                        Engine = SpeechEngine.Windows;
                        Noted?.Invoke(message.GetProperty("message").GetString() ?? "");
                        break;
                    case "ready":
                        ready = true;
                        Ready?.Invoke(message.GetProperty("recognizer").GetString() ?? "");
                        break;
                    case "error":
                        Failed?.Invoke(message.GetProperty("message").GetString() ?? "The speech recognizer stopped.");
                        break;
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
        SampleCpu();
        Exited?.Invoke(ExitCode(worker));
        if (stopped) return;
        // Whisper on the graphics card couldn't load, or its native code died before it was
        // ready: try Whisper on the processor before giving up on Whisper.
        if (Engine == SpeechEngine.Whisper && !ready && Gpu)
        {
            Gpu = false;
            Noted?.Invoke($"Whisper couldn't use the graphics card{(gpuProblem is { Length: > 0 } p ? $" ({p})" : "")}, so it is using the processor.");
            try
            {
                worker.Dispose();
                Launch();
                return;
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        // Whisper's native code died before it was ready (a crash in loading, say): start a
        // Windows worker in its place, so the operator still has a listener.
        if (SpeechEngines.RetryWithWindows(Engine, ready))
        {
            Engine = SpeechEngine.Windows;
            Noted?.Invoke("Whisper stopped before it was ready, so Windows' recognizer is listening.");
            try
            {
                worker.Dispose();
                Launch();
                return;
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        Ended?.Invoke();
    }

    // The worker's exit code once its output has ended (it may take a moment to finish exiting).
    private static int? ExitCode(Process worker)
    {
        try { return worker.WaitForExit(2000) ? worker.ExitCode : null; }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
    }

    public void Dispose()
    {
        if (stopped) return;
        stopped = true;
        sound.CompleteAdding();
        try
        {
            if (process is { HasExited: false } worker)
            {
                SampleCpu();
                worker.Kill();
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        process?.Dispose();
    }
}
