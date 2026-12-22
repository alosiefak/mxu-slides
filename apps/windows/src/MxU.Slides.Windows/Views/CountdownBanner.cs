using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MxU.Slides.Core.Countdown;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views;

/// <summary>
/// The bar across the top of the main window while a midnight countdown is ready, running, being
/// practised, finished or taken off. It is there in volunteer mode too, so Stop and Put it back are
/// always one click away. Placed by one line of MainWindow.xaml and one of VolunteerView.xaml.
/// </summary>
public sealed class CountdownBanner : UserControl
{
    private MainViewModel? model;
    private readonly Dictionary<string, Button> buttons = [];
    private readonly TextBlock title = new() { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock status = new() { FontSize = 11, Opacity = 0.85, TextWrapping = TextWrapping.Wrap };
    private string drawn = "";

    public CountdownBanner()
    {
        Visibility = Visibility.Collapsed;
        Loaded += (_, _) =>
        {
            if (Application.Current?.MainWindow?.DataContext is not MainViewModel found || model is not null) return;
            model = found;
            model.CountdownChanged += Draw;
            Draw();
        };
        // Volunteer mode swaps the window's whole content, so each layout has its own bar: only the one on show listens.
        Unloaded += (_, _) =>
        {
            if (model is not null) model.CountdownChanged -= Draw;
            model = null;
        };
    }

    /// <summary>The bar's buttons by label, and its words (for the self-test).</summary>
    public IReadOnlyDictionary<string, Button> Buttons => buttons;

    public string Words => $"{title.Text} {status.Text}";

    private void Draw()
    {
        if (model is null) return;
        var state = model.CountdownState;
        if (state == CountdownState.Off)
        {
            Visibility = Visibility.Collapsed;
            Content = null;
            drawn = "";
            return;
        }
        var practice = model.CountdownPractising;
        title.Text = practice ? "Countdown PRACTICE · not the real time"
            : state switch
            {
                CountdownState.Ready => "Midnight countdown is ready",
                CountdownState.Running => "Midnight countdown is on the screens",
                CountdownState.Over => "Midnight countdown",
                _ => "Midnight countdown stopped",
            };
        status.Text = model.CountdownStatus();
        Visibility = Visibility.Visible;
        // The words change every second; the buttons only when the state does (so a click is never lost).
        var key = $"{state}|{practice}|{model.IsVolunteer}";
        if (key == drawn) return;
        drawn = key;
        buttons.Clear();
        title.Tag = null;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        (title.Parent as Panel)?.Children.Clear();
        text.Children.Add(title);
        text.Children.Add(status);
        var row = new DockPanel { LastChildFill = true };
        void Add(string label, Action click, string tip, bool accent = false)
        {
            var button = EditorKit.Button(label, click, tip, accent);
            button.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
            buttons[label] = button;
        }
        if (practice) Add("Stop practice", model.StopCountdown, "Takes the practice off the screens", accent: true);
        else switch (state)
        {
            case CountdownState.Ready:
                Add("Cancel", model.StopCountdown, "It won't start by itself any more");
                break;
            case CountdownState.Running:
                Add("Stop", model.StopCountdown, "Takes the countdown off the screens now");
                break;
            case CountdownState.TakenOff:
                Add("Close", model.DismissCountdown, "Puts this bar away");
                if (model.CountdownProblem(model.MidnightPlan) is null)
                    Add("Put it back", () => model.ArmCountdown(), "Shows the countdown again, at the right time", accent: true);
                break;
            default:
                Add("Close", model.DismissCountdown, "Puts this bar away; the picture stays up");
                break;
        }
        if (!model.IsVolunteer) Add("Open…", () => model.OpenCountdownCommand.Execute(null), "The film, the time and practice");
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
