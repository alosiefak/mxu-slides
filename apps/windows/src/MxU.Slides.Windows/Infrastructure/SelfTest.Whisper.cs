using System.Diagnostics;
using System.Speech.Synthesis;
using System.Windows;
using System.Windows.Controls;
using MxU.Slides.Assistant.Spotting;
using MxU.Slides.Windows.Views;
using MxU.Slides.Windows.Views.Assistant;

namespace MxU.Slides.Windows.Infrastructure;

/// <summary>
/// Phase 20, Whisper as the scripture spotter's recognizer, through the real windows:
/// <list type="bullet">
/// <item>With no model file, Whisper is greyed in the strip and Settings says why.</item>
/// <item>With the model, a sermon made by Windows' own voice is played into the real speech
/// worker at the speed of speech and Whisper spots its references; its pace is measured.</item>
/// <item>A model file that won't load: the strip says so and Windows' recognizer listens instead.</item>
/// </list>
/// The model is never downloaded: the section is skipped on a PC without it
/// (<c>MXU_WHISPER_MODEL</c>, or <c>models\ggml-small.en.bin</c> in a folder above the app).
/// Pictures wh-1 to wh-4.
/// </summary>
public sealed partial class SelfTest
{
    private async Task WhisperCheck()
    {
        var windows = new List<Window>();
        var scratch = Path.Combine(Path.GetTempPath(), $"MxU self-test whisper {Guid.NewGuid():N}");
        Directory.CreateDirectory(scratch);
        var (engineBefore, modelBefore) = (model.Settings.SpeechEngine, model.Settings.WhisperModelPath);
        try
        {
            model.ClearAllCommand.Execute(null);
            model.Scripture.Query = "";
            await WhisperGreyedWithoutAModel(scratch, windows);
            if (WhisperModelOnThisPc() is not { } real)
            {
                Skip("Whisper hearing a sermon", "this PC has no Whisper model file (models\\ggml-small.en.bin)");
                return;
            }
            var wav = Path.Combine(scratch, "sermon.wav");
            if (!await Task.Run(() => SpeakWhisperSermon(wav)))
            {
                Skip("Whisper hearing a sermon", "Windows has no text-to-speech voice to make the test sermon with");
                return;
            }
            await WhisperHearsASermon(real, wav, windows);
            await WhisperFallsBackToWindows(scratch, wav, windows);
        }
        finally
        {
            model.StopSpotter();
            foreach (var open in windows) open.Close();
            model.Settings.SpeechEngine = engineBefore;
            model.SetWhisperModel(modelBefore);
            model.ClearAllCommand.Execute(null);
            model.Scripture.Query = "";
            try { Directory.Delete(scratch, recursive: true); }
            catch (IOException) { }
        }
    }

    /// <summary>The model, if this PC has it. Never downloaded.</summary>
    private static string? WhisperModelOnThisPc()
    {
        if (Environment.GetEnvironmentVariable("MXU_WHISPER_MODEL") is { Length: > 0 } set) return File.Exists(set) ? set : null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "models", SpeechEngines.DefaultModelFile);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    // Made-up sermon words, with three references said three different ways.
    private static bool SpeakWhisperSermon(string wav)
    {
        using var voice = new SpeechSynthesizer();
        if (voice.GetInstalledVoices().Count == 0) return false;
        voice.Rate = -1;
        voice.SetOutputToWaveFile(wav, SpeechWorker.Format);
        voice.Speak("Good morning church. This week we have been thinking about the gift that nobody can earn. "
            + "Open your Bibles with me. We will read John chapter three verse sixteen. "
            + "Then Habakkuk chapter two, verse four, and Romans eight twenty eight.");
        return true;
    }

    private async Task<(BibleWindow Panel, SpotterStrip Strip)> OpenSpotter(List<Window> windows)
    {
        var panel = BibleWindow.Open(window, model);
        windows.Add(panel);
        await Delay(600);
        var strip = Descendants<SpotterStrip>(panel).First();
        return (panel, strip);
    }

    private static ComboBoxItem? WhisperItem(SpotterStrip strip) =>
        strip.EnginePicker.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is SpeechEngine.Whisper);

    // MARK: No model

    private async Task WhisperGreyedWithoutAModel(string scratch, List<Window> windows)
    {
        model.Settings.SpeechEngine = null;
        model.SetWhisperModel(Path.Combine(scratch, "missing", SpeechEngines.DefaultModelFile));
        var (panel, strip) = await OpenSpotter(windows);
        var whisper = WhisperItem(strip);
        Check("the strip offers Windows (built in) and Whisper, with Windows chosen by default",
            strip.EnginePicker.Items.Count == 2 && (strip.EnginePicker.SelectedItem as ComboBoxItem)?.Tag is SpeechEngine.Windows && model.SpeechEngineChosen == SpeechEngine.Windows);
        Check("with no model file Whisper is greyed, and says why",
            whisper is { IsEnabled: false } && whisper.ToolTip?.ToString()?.Contains("no Whisper model", StringComparison.Ordinal) == true
            && strip.EnginePicker.ToolTip?.ToString()?.Contains("can't be used", StringComparison.Ordinal) == true);
        Save(panel, "wh-1-whisper-greyed-without-a-model");
        panel.Close();

        var settings = new SettingsWindow(model, model.Outputs!) { Owner = window };
        windows.Add(settings);
        settings.Show();
        await Delay(500);
        var speech = settings.AssistantPanel.Speech;
        speech.BringIntoView();
        await Delay(300);
        Check("Settings › Assistant shows where the model is looked for, with a Browse button, and why it can't be used",
            speech.State.Text.Contains("can't be used", StringComparison.Ordinal)
            && Descendants<Button>(speech).Any(b => b.Content as string == "Browse…")
            && Descendants<TextBox>(speech).Any(t => t.Text.EndsWith(SpeechEngines.DefaultModelFile, StringComparison.Ordinal)));
        Save(settings, "wh-4-settings-whisper-model");
        Check("Whisper's English-only limit (no Yoruba) is said in Settings",
            Descendants<TextBlock>(speech).Any(t => t.Text.Contains("Yoruba", StringComparison.Ordinal)));
        settings.Close();
    }

    // MARK: The real model

    private async Task WhisperHearsASermon(string real, string wav, List<Window> windows)
    {
        model.SetWhisperModel(real);
        var (panel, strip) = await OpenSpotter(windows);
        var whisper = WhisperItem(strip);
        Check("with the model file Whisper can be chosen", whisper is { IsEnabled: true });
        strip.EnginePicker.SelectedItem = whisper; // the operator's pick
        await Delay(200);
        Check("choosing Whisper is kept in this PC's settings", model.Settings.SpeechEngine == "whisper" && model.SpeechEngineChosen == SpeechEngine.Whisper);

        var sound = await File.ReadAllBytesAsync(wav);
        var seconds = (sound.Length - 44) / 32000.0;
        var listening = Stopwatch.StartNew();
        await model.StartSpotterAsync(feed => new WavAtSpeakingSpeed(sound, feed));
        var ready = await Until(() => model.SpotterStatus, status => status.StartsWith("Listening", StringComparison.Ordinal) || !model.SpotterListening, 60000);
        var loaded = listening.Elapsed;
        Check($"the spotter starts Whisper in the low-priority speech worker ({ready}, {loaded.TotalSeconds:0.0} s to load)",
            model.SpotterListening && model.SpotterEngine == SpeechEngine.Whisper && ready.Contains("Whisper small.en", StringComparison.Ordinal)
            && Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName).Any(p => p.Id != Environment.ProcessId && Priority(p) == ProcessPriorityClass.BelowNormal));

        string[] expected = ["John 3:16", "Habakkuk 2:4", "Romans 8:28"];
        await Until(() => model.Spots.Count(s => expected.Contains(s.Display)), count => count == 3, (int)(seconds * 1000) + 40000);
        var took = listening.Elapsed;
        var heard = model.Spots.Select(s => s.Display).Reverse().ToList();
        Check($"Whisper spots the references in a {seconds:0}-second sermon, said three ways (heard: {string.Join(", ", heard)})", expected.All(heard.Contains));
        Check("a spotted passage waits in the Bible window's box; nothing is shown by itself",
            model.Show.Live is null && model.Spots.Any(s => s.Display == model.Scripture.Query));
        var (pace, dropped, cpu) = (model.SpotterPace, model.SpotterDropped, model.SpotterCpuTotal);
        var share = cpu.TotalSeconds / took.TotalSeconds * 100;
        report.AppendLine($"NOTE  Whisper: {pace:0.00} s of work per second of speech on {WhisperWorker.Threads} threads; {dropped} pieces dropped; "
            + $"{cpu.TotalSeconds:0.0} s of processor time over {took.TotalSeconds:0} s ({share:0}% of one core, {share / Environment.ProcessorCount:0.0}% of this PC's {Environment.ProcessorCount}); model loaded in {loaded.TotalSeconds:0.0} s");
        Check($"Whisper keeps up with speech ({pace:0.00} s of work a second, {dropped} dropped)", pace is > 0 and < 1 && dropped == 0);
        await Delay(2100); // one more reading of the CPU meter for the picture
        Save(panel, "wh-2-whisper-spotted-passages");
        model.StopSpotter();
        panel.Close();
    }

    // MARK: Falling back

    private async Task WhisperFallsBackToWindows(string scratch, string wav, List<Window> windows)
    {
        if (SpeechWorker.Recognizer() is null)
        {
            Skip("Whisper falling back to Windows' recognizer", "Windows has no English speech pack on this PC");
            return;
        }
        // A file that passes the quick look (big enough, starts "ggml") but isn't a model.
        var broken = Path.Combine(scratch, "broken.bin");
        var bytes = new byte[2_000_000];
        BitConverter.GetBytes(0x67676d6cu).CopyTo(bytes, 0);
        new Random(3).NextBytes(bytes.AsSpan(4, 4096));
        await File.WriteAllBytesAsync(broken, bytes);
        model.SetWhisperModel(broken);
        model.Spots.Clear(); // so a spot below is the Windows recognizer's own
        model.Scripture.Query = "";
        var (panel, _) = await OpenSpotter(windows);
        var sound = await File.ReadAllBytesAsync(wav);
        await model.StartSpotterAsync(feed => new WavAtSpeakingSpeed(sound, feed));
        var ready = await Until(() => model.SpotterStatus, status => status.StartsWith("Listening", StringComparison.Ordinal) || !model.SpotterListening, 30000);
        await Until(() => model.SpotterNote, note => note is not null, 5000);
        Check($"a model that won't load: Windows' recognizer listens instead ({ready})",
            model.SpotterListening && model.SpotterEngine == SpeechEngine.Windows && !ready.Contains("Whisper", StringComparison.Ordinal));
        Check($"and the strip says why (“{model.SpotterNote}”)", model.SpotterNote?.Contains("Whisper", StringComparison.Ordinal) == true);
        await Until(() => model.Spots.Count, count => count > 0, 40000);
        Check("Windows' recognizer still spots a passage after the fall-back", model.Spots.Count > 0);
        Save(panel, "wh-3-whisper-fell-back-to-windows");
        model.StopSpotter();
        panel.Close();
    }
}
