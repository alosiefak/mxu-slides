namespace MxU.Slides.Assistant.Spotting;

/// <summary>Which recognizer turns the preacher's sound into words (Phase 20).</summary>
public enum SpeechEngine
{
    /// <summary>Windows' own desktop recognizer (<c>System.Speech</c>): always there, weaker on real preaching.</summary>
    Windows,
    /// <summary>Whisper (whisper.cpp, through Whisper.net), run on this PC from a model file the church keeps on the laptop.</summary>
    Whisper,
}

/// <summary>
/// Choosing the recognizer, and finding Whisper's model file. Pure rules, so they can be tested
/// with no model and no sound. Whisper is only ever used when its model file is there and looks
/// right; otherwise the choice quietly becomes Windows, with the reason in words for the strip.
/// Nothing here downloads anything: the model is a file the church copies onto the laptop.
/// </summary>
public static class SpeechEngines
{
    /// <summary>The model the church uses: Whisper "small", English only (about 466 MB).</summary>
    public const string DefaultModelFile = "ggml-small.en.bin";

    /// <summary>The folder beside the app's .exe that is looked in when no model file is set.</summary>
    public const string ModelsFolder = "Models";

    /// <summary>What the settings file stores for each engine.</summary>
    public static string Id(SpeechEngine engine) => engine == SpeechEngine.Whisper ? "whisper" : "windows";

    /// <summary>The engine a setting names; anything else (or nothing) is Windows, the default.</summary>
    public static SpeechEngine Parse(string? id) =>
        string.Equals(id, "whisper", StringComparison.OrdinalIgnoreCase) ? SpeechEngine.Whisper : SpeechEngine.Windows;

    /// <summary>
    /// Where the model is looked for: the file named in Settings if there is one, else
    /// <c>Models\ggml-small.en.bin</c> beside the app.
    /// </summary>
    public static string ModelPath(string? setting, string appFolder) =>
        string.IsNullOrWhiteSpace(setting) ? Path.Combine(appFolder, ModelsFolder, DefaultModelFile) : setting.Trim();

    /// <summary>
    /// Why the model file can't be used, in words for the operator; null when it looks right.
    /// "Looks right" means it is there, big enough, and starts with whisper.cpp's "ggml" mark:
    /// only the worker can tell whether it really loads, and it falls back to Windows if not.
    /// </summary>
    public static string? ModelProblem(string path)
    {
        try
        {
            if (!File.Exists(path)) return $"no Whisper model at {path}";
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length < 1_000_000) return $"{Path.GetFileName(path)} is too small to be a Whisper model";
            Span<byte> mark = stackalloc byte[4];
            file.ReadExactly(mark);
            // whisper.cpp's files begin with the number 0x67676d6c ("ggml") written least significant byte first.
            return BitConverter.ToUInt32(mark) == 0x67676d6c ? null : $"{Path.GetFileName(path)} isn't a whisper.cpp (ggml) model";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"the Whisper model can't be read ({e.Message})";
        }
    }

    /// <summary>
    /// The engine that will really be used for what the operator chose, and why it differs (null
    /// when it doesn't): Whisper with no usable model becomes Windows.
    /// </summary>
    public static (SpeechEngine Use, string? Why) Choose(SpeechEngine wanted, string? modelProblem) =>
        wanted == SpeechEngine.Whisper && modelProblem is not null
            ? (SpeechEngine.Windows, $"Whisper can't be used ({modelProblem}), so Windows' recognizer is listening")
            : (wanted, null);

    /// <summary>
    /// After a Whisper worker failed or ended before it was ready: start again with Windows. A
    /// Windows worker that fails is not retried (there is nothing else to fall back to).
    /// </summary>
    public static bool RetryWithWindows(SpeechEngine running, bool wasReady) => running == SpeechEngine.Whisper && !wasReady;
}
