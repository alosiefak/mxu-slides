using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MxU.Slides.Core.Outputs;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views.Stream;

/// <summary>
/// Screens &amp; Settings › STREAM (Phase 23): Set up the stream…, What the stream shows… (the rules
/// card) and Stop using the stream output. Placed in the Settings window by one line of its XAML; it
/// finds the app's view model itself. Volunteer mode hides it: a volunteer only gets the Stream strip.
/// </summary>
public sealed class StreamSettingsSection : UserControl
{
    private readonly StackPanel panel = new();

    public StreamSettingsSection()
    {
        Content = panel;
        Loaded += (_, _) => Fill();
    }

    private void Fill()
    {
        panel.Children.Clear();
        if (Application.Current?.MainWindow?.DataContext is not MainViewModel model || model.IsVolunteer)
        {
            Visibility = Visibility.Collapsed;
            return;
        }
        var owner = Window.GetWindow(this);
        panel.Children.Add(new TextBlock { Text = "STREAM", Style = EditorKit.Res<Style>("SectionLabel"), Margin = new Thickness(0, 18, 0, 6) });
        panel.Children.Add(new TextBlock
        {
            Text = model.IsStreamSetUp
                ? "A stream output is set up: the words go to the ATEM over a key colour, and the Stream strip is under the live picture."
                : "Send the words to the ATEM for the livestream, over a key colour, with one cable. The church screens don't change.",
            Style = EditorKit.Res<Style>("Muted"), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6),
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var setUp = EditorKit.Button(model.IsStreamSetUp ? "Change the stream setup…" : "Set up the stream…", () =>
        {
            StreamSetupWindow.Open(owner, model);
            Fill();
        }, accent: !model.IsStreamSetUp);
        setUp.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(setUp);
        if (model.IsStreamSetUp)
        {
            var rules = EditorKit.Button("What the stream shows…", () => StreamRulesWindow.Open(owner, model));
            rules.Margin = new Thickness(0, 0, 8, 0);
            buttons.Children.Add(rules);
            buttons.Children.Add(EditorKit.Button("Stop using the stream output", () =>
            {
                if (MessageBox.Show(owner, "Stop sending a stream output? Its screen is removed, and the church screens show everything again. You can set it up again any time.",
                        "Stream", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
                model.RemoveStream();
                Fill();
            }));
        }
        panel.Children.Add(buttons);
    }
}

/// <summary>
/// The rules card (Phase 23): one row per kind of thing, with a small picture for each way the
/// stream can show it, and how the church screens show it. A tap changes it straight away.
/// </summary>
internal sealed class StreamRulesWindow : Window
{
    private readonly MainViewModel model;
    private readonly StackPanel rows = new() { Margin = new Thickness(20, 16, 20, 16) };

    private StreamRulesWindow(Window? owner, MainViewModel model)
    {
        this.model = model;
        EditorKit.Dress(this, owner, "What the stream shows", 860, 700);
        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = rows };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        Fill();
    }

    internal static event EventHandler? Opened;

    public static void Open(Window? owner, MainViewModel model)
    {
        var window = new StreamRulesWindow(owner, model);
        Opened?.Invoke(window, EventArgs.Empty);
        window.ShowDialog();
    }

    private void Fill()
    {
        rows.Children.Clear();
        if (model.Stream is not { } setup) return;
        rows.Children.Add(new TextBlock
        {
            Text = "For each kind of thing, tap how the stream shows it. The church screens keep showing it as designed unless you change that too. "
                + "Videos and photos are full screen or not at all: there are no words to put over the camera.",
            TextWrapping = TextWrapping.Wrap, Foreground = EditorKit.Res<Brush>("MutedText"), Margin = new Thickness(0, 0, 0, 12),
        });
        foreach (var content in StreamRules.Contents)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var label = new StackPanel { Width = 170, VerticalAlignment = VerticalAlignment.Center };
            label.Children.Add(new TextBlock { Text = content.Name(), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            label.Children.Add(new TextBlock { Text = $"Usually: {StreamRules.Default(content).Name().ToLowerInvariant()}", FontSize = 10.5, Foreground = EditorKit.Res<Brush>("MutedText") });
            DockPanel.SetDock(label, Dock.Left);
            row.Children.Add(label);

            var church = new ComboBox { Width = 170, VerticalAlignment = VerticalAlignment.Center, ToolTip = "How the church screens show it" };
            foreach (var shape in Enum.GetValues<ChurchShape>())
                church.Items.Add(new ComboBoxItem { Content = "Church: " + shape.Name(), Tag = shape, IsSelected = shape == setup.Church(content) });
            church.SelectionChanged += (_, _) =>
            {
                if (church.SelectedItem is ComboBoxItem { Tag: ChurchShape shape }) model.SetStreamRule(content, null, shape);
            };
            DockPanel.SetDock(church, Dock.Right);
            row.Children.Add(church);

            var choices = new WrapPanel();
            foreach (var shape in StreamRules.Choices(content))
            {
                var chosen = setup.Shape(content) == shape;
                var tile = new StackPanel { Width = 92 };
                tile.Children.Add(StreamPictures.For(shape, null, 88));
                tile.Children.Add(new TextBlock { Text = shape.Name(), FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
                var button = new Button
                {
                    Content = tile, Padding = new Thickness(2), Margin = new Thickness(0, 0, 6, 0), BorderThickness = new Thickness(2), Cursor = Cursors.Hand,
                    BorderBrush = chosen ? EditorKit.Res<Brush>("Accent") : Brushes.Transparent, Background = EditorKit.Res<Brush>("Raised"),
                };
                button.Click += (_, _) =>
                {
                    model.SetStreamRule(content, shape, null);
                    Fill();
                };
                choices.Children.Add(button);
            }
            row.Children.Add(choices);
            rows.Children.Add(row);
        }
    }
}
