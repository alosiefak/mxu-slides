using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views;

/// <summary>
/// The slim bar across the top of the main window when a new version is out: "Update available:
/// 2026.12.22.1 · What's new · Update now · Later", then the backup, the download's progress (with
/// Cancel) and the unpacking. Never a popup over the show: it's a bar, and the operator chooses
/// when. Placed by one line of MainWindow.xaml; finds the view model itself.
/// </summary>
public sealed class UpdateBanner : UserControl
{
    private MainViewModel? model;

    public UpdateBanner()
    {
        Visibility = Visibility.Collapsed;
        Loaded += (_, _) =>
        {
            if (Application.Current?.MainWindow?.DataContext is not MainViewModel found || model is not null) return;
            model = found;
            model.UpdatesChanged += () => Dispatcher.BeginInvoke(Draw);
            Draw();
        };
    }

    /// <summary>The bar's buttons by label (the self-test presses them).</summary>
    public IReadOnlyDictionary<string, Button> Buttons => buttons;

    private readonly Dictionary<string, Button> buttons = [];

    /// <summary>The bar's status line ("Something is showing on the screens…").</summary>
    public string? StatusText { get; private set; }

    private void Draw()
    {
        buttons.Clear();
        if (model is null || model.UpdateStage == UpdateStage.None || model.AvailableUpdate is not { } offer)
        {
            Content = null;
            Visibility = Visibility.Collapsed;
            return;
        }
        var row = new DockPanel { LastChildFill = true };
        void Add(string label, Action click, bool accent = false, string? tip = null)
        {
            var button = EditorKit.Button(label, click, tip, accent);
            button.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
            buttons[label] = button;
        }
        // Added right to left: the first one added sits furthest right.
        if (model.UpdateBusy)
        {
            if (model.UpdateStage == UpdateStage.Downloading) Add("Cancel", model.CancelUpdate, tip: "Stop the download (what's done is kept for next time)");
        }
        else
        {
            Add("Later", model.HideUpdateUntilNext, tip: "Hide this until the next version, or the next time MxU Slides starts");
            Add("Update now", () => _ = UpdateNow(), accent: true, tip: "Backs up the library, downloads the new version and restarts MxU Slides with it");
            Add("What's new", () => WhatsNewWindow.Open(Window.GetWindow(this), offer));
        }
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = model.UpdateBusy ? $"Updating to {offer.Version}" : $"Update available: {offer.Version}";
        text.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        StatusText = model.UpdateStatus ?? $"You have {MainViewModel.VersionText}. Best done on a Saturday, not on a Sunday morning.";
        text.Children.Add(new TextBlock { Text = StatusText, FontSize = 11, Opacity = 0.8, TextWrapping = TextWrapping.Wrap });
        if (model.UpdateStage == UpdateStage.Downloading)
            text.Children.Add(new ProgressBar { Value = model.UpdateProgress, Maximum = 1, Height = 5, Margin = new Thickness(0, 4, 0, 0), MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, Width = 420 });
        else if (model.UpdateBusy)
            text.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 5, Margin = new Thickness(0, 4, 0, 0), Width = 420, HorizontalAlignment = HorizontalAlignment.Left });
        row.Children.Add(text);
        Content = new Border
        {
            // The app's blue, mixed into the toolbar's dark grey as one solid colour (as FollowBanner does).
            Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x2C, 0x45)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(14, 7, 14, 7),
            Child = row,
        };
        Visibility = Visibility.Visible;
    }

    private async Task UpdateNow()
    {
        if (model is null) return;
        var why = await model.UpdateNowAsync();
        // Not the installed copy: offer the release page instead (the bar already says why).
        if (why == Core.Updates.UpdateRules.NotInstalled
            && MessageBox.Show(Window.GetWindow(this), why + "\n\nOpen the release page in the browser?", "MxU Slides", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
            model.OpenReleasePage();
    }
}

/// <summary>What's new in a version: its notes, in plain words, from the release's update.json.</summary>
public sealed class WhatsNewWindow : Window
{
    private WhatsNewWindow(Core.Updates.UpdateOffer offer)
    {
        Title = $"What's new in {offer.Version}";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 640;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = EditorKit.Res<Brush>("BasePlane");
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = $"MxU Slides {offer.Version}", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = EditorKit.Res<Brush>("Text") });
        panel.Children.Add(EditorKit.Muted($"You have {MainViewModel.VersionText}.", 11, 10));
        Notes = new TextBlock
        {
            Text = offer.Manifest.Notes.Length > 0 ? offer.Manifest.Notes : "This release didn't say what's new.",
            TextWrapping = TextWrapping.Wrap, Foreground = EditorKit.Res<Brush>("Text"), LineHeight = 20,
        };
        panel.Children.Add(new ScrollViewer { Content = Notes, MaxHeight = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        panel.Children.Add(EditorKit.Muted("Updating closes MxU Slides for a minute or two, after a backup of the library. Best done on a Saturday.", 11, 0));
        var done = EditorKit.Button("Close", Close, accent: true);
        done.IsDefault = done.IsCancel = true;
        done.HorizontalAlignment = HorizontalAlignment.Right;
        done.MinWidth = 90;
        done.Margin = new Thickness(0, 14, 0, 0);
        panel.Children.Add(done);
        // Padding, not a margin: the window's content then fills it edge to edge (and pictures of it aren't cut off).
        Content = new Border { Padding = new Thickness(18), Child = panel };
    }

    public TextBlock Notes { get; }

    public static WhatsNewWindow Open(Window? owner, Core.Updates.UpdateOffer offer)
    {
        var window = new WhatsNewWindow(offer) { Owner = owner };
        window.Show();
        return window;
    }
}
