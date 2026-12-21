using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using MxU.Slides.Assistant.Spotting;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views.Assistant;

/// <summary>
/// Settings › Assistant › Speech (Phase 20): where Whisper's model file is. It needs no API key and
/// sends nothing anywhere, so it shows whether or not the assistant is set up. The app never
/// downloads a model: the church copies the file onto the laptop and points here at it (or puts
/// it in a Models folder beside the app, where it is found by itself).
/// </summary>
public sealed class SpeechModelSettings : UserControl
{
    private readonly StackPanel body = new();
    private MainViewModel? model;

    /// <summary>The line saying whether the model can be used (the self-test reads it).</summary>
    public TextBlock State { get; } = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 2, 0, 4) };

    public SpeechModelSettings()
    {
        var panel = new StackPanel();
        panel.Children.Add(EditorKit.Section("SPEECH (SCRIPTURE SPOTTER AND CAPTIONS)", 14));
        panel.Children.Add(body);
        Content = panel;
        Loaded += (_, _) =>
        {
            if (Application.Current?.MainWindow?.DataContext is not MainViewModel found) return;
            model = found;
            model.SpeechEngineChanged += Draw;
            Draw();
        };
        Unloaded += (_, _) =>
        {
            if (model is not null) model.SpeechEngineChanged -= Draw;
        };
    }

    private void Draw()
    {
        if (model is null) return;
        body.Children.Clear();
        var path = new TextBox { Text = model.WhisperModelFile, IsReadOnly = true, ToolTip = "The Whisper model file (a whisper.cpp .bin)" };
        var row = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(EditorKit.Button("Browse…", Browse, "Choose the model file on this computer"));
        if (model.Settings.WhisperModelPath is not null)
            buttons.Children.Add(EditorKit.Button("Default", () => model.SetWhisperModel(null), $"Look in {SpeechEngines.ModelsFolder}\\{SpeechEngines.DefaultModelFile} beside the app"));
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.Add(buttons);
        row.Children.Add(path);
        body.Children.Add(EditorKit.Row("Whisper model", row, 110));

        var why = model.WhisperUnavailable;
        State.Text = why is null
            ? "Whisper can be chosen beside Listen in the Bible window. It runs on this computer only."
            : $"Whisper can't be used: {why}. Listen uses Windows' recognizer.";
        State.Foreground = EditorKit.Res<Brush>(why is null ? "MutedText" : "Warn");
        body.Children.Add(State);
        body.Children.Add(EditorKit.Muted(
            $"Whisper hears preaching far better than Windows' own recognizer, and spells the Bible's books. The church's model is {SpeechEngines.DefaultModelFile} "
            + "(about 470 MB, English only: it does not understand Yoruba). The app never downloads it; copy it onto this computer. "
            + "It uses several processor cores while listening, at low priority, so the show comes first."));
    }

    private void Browse()
    {
        if (model is null) return;
        var dialog = new OpenFileDialog { Title = "Choose the Whisper model file", Filter = "Whisper models (*.bin)|*.bin|All files|*.*" };
        if (File.Exists(model.WhisperModelFile)) dialog.InitialDirectory = Path.GetDirectoryName(model.WhisperModelFile);
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        model.SetWhisperModel(dialog.FileName);
    }
}
