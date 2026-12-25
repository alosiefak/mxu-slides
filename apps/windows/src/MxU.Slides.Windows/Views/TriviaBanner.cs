using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views;

/// <summary>
/// The bar across the top while the Bible trivia countdown is ready, running, finished or taken off
/// (volunteer mode has its own). The midnight countdown's bar, for the trivia.
/// </summary>
public sealed class TriviaBanner : UserControl
{
    private MainViewModel? model;
    private readonly Dictionary<string, Button> buttons = [];
    private readonly TextBlock title = new() { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock status = new() { FontSize = 11, Opacity = 0.85, TextWrapping = TextWrapping.Wrap };
    private string drawn = "";

    public TriviaBanner()
    {
        Visibility = Visibility.Collapsed;
        Loaded += (_, _) =>
        {
            if (Application.Current?.MainWindow?.DataContext is not MainViewModel found || model is not null) return;
            model = found;
            model.TriviaChanged += Draw;
            Draw();
        };
        Unloaded += (_, _) =>
        {
            if (model is not null) model.TriviaChanged -= Draw;
            model = null;
        };
    }

    public IReadOnlyDictionary<string, Button> Buttons => buttons;
    public string Words => $"{title.Text} {status.Text}";

    private void Draw()
    {
        if (model is null) return;
        var state = model.TriviaState;
        if (state == CountdownState.Off)
        {
            Visibility = Visibility.Collapsed;
            Content = null;
            drawn = "";
            return;
        }
        var practice = model.TriviaPractising;
        title.Text = practice ? "Bible trivia PRACTICE" : state switch
        {
            CountdownState.Ready => "Bible trivia is ready",
            CountdownState.Running => "Bible trivia is on the screens",
            CountdownState.TakenOff => "Bible trivia stopped",
            _ => "Bible trivia",
        };
        status.Text = model.TriviaStatus();
        Visibility = Visibility.Visible;
        // The words change every second; the buttons only when the state does (so a click is never lost).
        var key = $"{state}|{practice}|{model.IsVolunteer}";
        if (key == drawn) return;
        drawn = key;
        buttons.Clear();
        (title.Parent as Panel)?.Children.Clear();
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, status } };
        var row = new DockPanel { LastChildFill = true };
        void Add(string label, Action click, string tip, bool accent = false)
        {
            var button = EditorKit.Button(label, click, tip, accent);
            button.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
            buttons[label] = button;
        }
        if (practice) Add("Stop practice", model.StopTrivia, "Takes the practice off the screens", accent: true);
        else if (state == CountdownState.Ready) Add("Cancel", model.StopTrivia, "It won't start by itself any more");
        else if (state == CountdownState.Running) Add("Stop", model.StopTrivia, "Takes the trivia off the screens now");
        else
        {
            Add("Close", model.DismissTrivia, "Puts this bar away");
            if (model.TriviaCanGoBack) Add("Put it back", model.PutTriviaBack, "Shows it again, at the right place", accent: true);
        }
        if (!model.IsVolunteer) Add("Open…", () => model.OpenTriviaCommand.Execute(null), "The time, the look, your own questions and practice");
        row.Children.Add(text);
        Content = new Border
        {
            Background = new SolidColorBrush(practice ? Color.FromRgb(0x7A, 0x12, 0x3C) : Color.FromRgb(0x4A, 0x0A, 0x32)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xC9, 0x9A, 0x4E)),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(14, 7, 14, 7),
            Child = row,
        };
    }
}
