using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MxU.Slides.Windows.Views;

/// <summary>
/// The only window the updater shows while it swaps the app's folders: what's going on, and a
/// moving bar so nobody thinks the laptop has frozen. Drawn with plain colours: the updater doesn't
/// load the app's look (Themes/), so the window can't depend on it.
/// </summary>
internal sealed class UpdatingWindow : Window
{
    private readonly TextBlock line = new() { Foreground = Brushes.Gainsboro, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };

    public UpdatingWindow(string title)
    {
        Title = "MxU Slides";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        Background = new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x18));
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = title, Foreground = Brushes.White, FontSize = 15, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(line);
        panel.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 6, Margin = new Thickness(0, 12, 0, 0) });
        panel.Children.Add(new TextBlock
        {
            Text = "Your library isn't touched. This takes a minute or two.", Foreground = Brushes.Gray, FontSize = 11, Margin = new Thickness(0, 10, 0, 0),
        });
        Content = panel;
    }

    public void Say(string text) => line.Text = text;
}
