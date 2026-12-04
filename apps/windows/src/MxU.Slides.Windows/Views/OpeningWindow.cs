using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MxU.Slides.Windows.Views;

/// <summary>
/// The small "Opening your library… 2,300 of 4,356" window (Phase 18, HOW-IT-WORKS section 69).
/// It's on screen within a moment of starting the app and stays until the main window is, so
/// nobody watches an empty desktop and starts the app a second time. The library is read on
/// another thread while this window shows how far it has got.
/// <para>
/// It's the plainest window in the app on purpose: no title bar to drag, nothing to click, and
/// nothing it needs from the library or the settings, so it can be shown before either is read.
/// </para>
/// </summary>
public sealed class OpeningWindow : Window
{
    private readonly TextBlock status = new() { FontSize = 13, Margin = new Thickness(0, 6, 0, 12) };
    private readonly ProgressBar bar = new() { Height = 4, Minimum = 0, Maximum = 1, IsIndeterminate = true };
    private readonly Stopwatch sinceShown = Stopwatch.StartNew();
    private long lastShown = -1000;

    public OpeningWindow()
    {
        Title = "MxU Slides";
        Width = 380;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true; // so it can be found again behind another window
        Background = Brush("Card", Color.FromRgb(0x1C, 0x1C, 0x1E));
        var name = new TextBlock { Text = "MxU Slides", FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Brush("Text", Colors.White) };
        status.Foreground = Brush("MutedText", Colors.LightGray);
        bar.Foreground = Brush("Accent", Colors.DodgerBlue);
        bar.Background = Brush("Field", Colors.DimGray);
        bar.BorderThickness = new Thickness(0);
        var stack = new StackPanel();
        stack.Children.Add(name);
        stack.Children.Add(status);
        stack.Children.Add(bar);
        Content = new Border
        {
            BorderBrush = Brush("BorderStrong", Colors.Gray), BorderThickness = new Thickness(1),
            Padding = new Thickness(22, 18, 22, 20), Child = stack,
        };
        Say("Opening your library…");
    }

    /// <summary>What the window says under the app's name.</summary>
    public string StatusText => status.Text;

    /// <summary>Changes the line of text (UI thread).</summary>
    public void Say(string text) => status.Text = text;

    /// <summary>
    /// How far the library has got. Called from the threads reading it, thousands of times a
    /// second, so only about twenty a second are passed on to the window; the last always is.
    /// </summary>
    public void Report(int done, int total)
    {
        var now = sinceShown.ElapsedMilliseconds;
        if (done < total && now - Interlocked.Read(ref lastShown) < 50) return;
        Interlocked.Exchange(ref lastShown, now);
        Dispatcher.BeginInvoke(() =>
        {
            if (done < bar.Value * total) return; // a later report got here first
            bar.IsIndeterminate = false;
            bar.Value = total == 0 ? 1 : (double)done / total;
            Say(Line(done, total));
        });
    }

    /// <summary>"Opening your library… 2,300 of 4,356" (a small library just says it's opening).</summary>
    public static string Line(int done, int total) =>
        total < 200 ? "Opening your library…" : $"Opening your library… {done:N0} of {total:N0}";

    private static Brush Brush(string key, Color fallback) =>
        Application.Current?.TryFindResource(key) as Brush ?? new SolidColorBrush(fallback);
}
