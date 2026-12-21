using MxU.Slides.Assistant.Spotting;

namespace MxU.Slides.Windows.ViewModels;

// Phase 20: which recognizer the scripture spotter and the captions listen with. Windows' own is
// the default and always there. Whisper is more accurate, and runs on this PC from a model file
// the church copies onto the laptop (nothing is ever downloaded). Both run in the same separate,
// low-priority speech worker, so the show is safe whichever is chosen. The rules (what "usable"
// means, when to fall back) are in MxU.Slides.Assistant/Spotting/SpeechEngine.cs.
public sealed partial class MainViewModel
{
    /// <summary>The recognizer the operator chose (it may still become Windows' if Whisper can't be used).</summary>
    public SpeechEngine SpeechEngineChosen => SpeechEngines.Parse(Settings.SpeechEngine);

    /// <summary>Where Whisper's model is looked for: the file set in Settings, else Models\ggml-small.en.bin beside the app.</summary>
    public string WhisperModelFile => SpeechEngines.ModelPath(Settings.WhisperModelPath, AppContext.BaseDirectory);

    /// <summary>Why Whisper can't be used, in words; null when its model file is there and looks right.</summary>
    public string? WhisperUnavailable => SpeechEngines.ModelProblem(WhisperModelFile);

    /// <summary>Raised when the engine or the model file changes, so the strip and Settings redraw.</summary>
    public event Action? SpeechEngineChanged;

    /// <summary>Picks the recognizer. A spotter or captions already listening start again with it.</summary>
    public async Task SetSpeechEngineAsync(SpeechEngine engine)
    {
        if (engine == SpeechEngineChosen) return;
        Settings.SpeechEngine = engine == SpeechEngine.Windows ? null : SpeechEngines.Id(engine);
        Settings.Save();
        SpeechEngineChanged?.Invoke();
        if (SpotterListening) await StartSpotterAsync();
        if (CaptionsOn) StartCaptions();
    }

    /// <summary>Sets Whisper's model file (null for the default place).</summary>
    public void SetWhisperModel(string? path)
    {
        Settings.WhisperModelPath = string.IsNullOrWhiteSpace(path) ? null : path;
        Settings.Save();
        SpeechEngineChanged?.Invoke();
    }

    /// <summary>
    /// A listener with the recognizer to use now: the chosen one, or Windows' with the reason in
    /// <paramref name="note"/> when Whisper was chosen and its model can't be used.
    /// </summary>
    private SpeechListener NewSpeechListener(out string? note)
    {
        var model = WhisperModelFile;
        var (use, why) = SpeechEngines.Choose(SpeechEngineChosen, SpeechEngineChosen == SpeechEngine.Whisper ? SpeechEngines.ModelProblem(model) : null);
        note = why;
        return new SpeechListener(Environment.ProcessPath!, use, use == SpeechEngine.Whisper ? model : null);
    }

    /// <summary>The recognizer the spotter is listening with right now (Whisper may have fallen back to Windows).</summary>
    public SpeechEngine? SpotterEngine => spotterEars?.Engine;

    /// <summary>Why the spotter isn't using the recognizer chosen (Whisper's model missing, or Whisper failed to start); null when it is.</summary>
    public string? SpotterNote { get; private set; }

    /// <summary>Whisper's seconds of work per second of speech so far (0 with Windows' recognizer).</summary>
    public double SpotterPace => spotterEars?.Pace ?? 0;

    /// <summary>Pieces of sound Whisper dropped because it fell behind.</summary>
    public int SpotterDropped => spotterEars?.Dropped ?? 0;

    // The words for "starting" before the worker says it's ready.
    private static string Starting(SpeechListener ears) =>
        ears.Engine == SpeechEngine.Whisper ? "Starting Whisper (loading the model takes a few seconds)…" : "Starting Windows' speech recognizer…";
}
