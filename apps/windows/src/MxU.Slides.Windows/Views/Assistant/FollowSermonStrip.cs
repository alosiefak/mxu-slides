using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MxU.Slides.Core.Sermon;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views.Assistant;

/// <summary>
/// Phase 22, <b>Follow the sermon</b>, under the scripture spotter in the Bible window. It uses the
/// spotter's listening (same recognizer, input and channel). Its switch, the experimental
/// "Show by itself when sure", how point cards look (full screen or lower third, still), the
/// preacher's name for beneath the cards, then the notes' points as they are heard and shown,
/// or, with no notes, the points the preacher marked out loud as drafts to Use, Edit, Distil or
/// Dismiss. A heard point flashes amber, with no chime. Nothing here shows anything by itself
/// (except auto-show, when switched on and every guard agrees: MainViewModel.FollowSermon.cs).
/// </summary>
public sealed class FollowSermonStrip : UserControl
{
    private readonly MainViewModel model;
    private readonly ToggleButton follow = new() { Content = "Follow the sermon", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 8, 0) };
    private readonly CheckBox auto = new() { Content = "Show by itself when sure (experimental)", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
    private readonly TextBlock status = new() { FontSize = 11, Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock flashText = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button showNow;
    private readonly Border flashLine;
    private readonly SolidColorBrush flash = new(Colors.Transparent);
    private readonly WrapPanel points = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly StackPanel drafts = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly StackPanel options = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };

    public FollowSermonStrip(MainViewModel model)
    {
        this.model = model;
        follow.ToolTip = "Listens with the scripture listener above and offers the sermon's points as they are preached: "
            + "from the notes' slides in this service, or, with no notes, the points the preacher marks out loud. You press Enter to show one.";
        follow.Click += async (_, _) =>
        {
            if (follow.IsChecked == true) await model.StartFollowingAsync();
            else model.StopFollowing();
        };
        auto.ToolTip = "Experimental. A point heard with a very strong match goes up by itself: never two within 20 seconds, "
            + "and never over a video, a song or scripture (then it waits in Next up). Off: you always press Enter.";
        auto.Click += (_, _) => model.FollowAutoShow = auto.IsChecked == true;

        var top = new DockPanel();
        DockPanel.SetDock(follow, Dock.Left);
        top.Children.Add(follow);
        DockPanel.SetDock(auto, Dock.Left);
        top.Children.Add(auto);
        top.Children.Add(new FrameworkElement());

        // How the cards made here look, and who preaches (for the small line beneath).
        var look = EditorKit.Picker([new("full", "Quote card: full screen"), new("lower", "Quote card: lower third")],
            model.Settings.QuoteLowerThird ? "lower" : "full", id => Save(() => model.Settings.QuoteLowerThird = id == "lower"), minWidth: 190);
        look.Margin = new Thickness(0, 0, 10, 0);
        look.ToolTip = "How the cards made from points marked out loud look. The lower third also works on the switcher's key feed.";
        var still = new CheckBox { Content = "Still (no motion)", IsChecked = model.Settings.QuoteStill, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        still.Click += (_, _) => Save(() => model.Settings.QuoteStill = still.IsChecked == true);
        var preacher = EditorKit.CommitBox(model.Settings.SermonPreacher ?? "", text =>
        {
            Save(() => model.Settings.SermonPreacher = text.Trim().Length == 0 ? null : text.Trim());
            return text.Trim();
        }, "Preacher's name, for beneath the cards", 220);
        options.Children.Add(look);
        options.Children.Add(still);
        options.Children.Add(preacher);

        showNow = EditorKit.Button("Show it", () => model.TakeCue(), "Shows what waits in Next up, as Enter does in the main window.", accent: true);
        showNow.Margin = new Thickness(10, 0, 0, 0);
        ShowButtons.AnswerOnPress(showNow); // a show button: acts on the press, like the Bible window's Show
        var flashRow = new DockPanel();
        DockPanel.SetDock(showNow, Dock.Right);
        flashRow.Children.Add(showNow);
        flashRow.Children.Add(flashText);
        flashLine = new Border { Child = flashRow, Background = flash, CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(0, 6, 0, 0) };

        var panel = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(new Separator { Margin = new Thickness(0, 0, 0, 6), Opacity = 0.4 });
        panel.Children.Add(top);
        panel.Children.Add(options);
        panel.Children.Add(status);
        panel.Children.Add(flashLine);
        panel.Children.Add(points);
        panel.Children.Add(drafts);
        Content = panel;
        Loaded += (_, _) =>
        {
            model.FollowSermonChanged += Draw;
            model.FollowSermonHeard += Flash;
            model.SpotterChanged += Draw;
            model.PropertyChanged += OnModelChanged;
            Draw();
        };
        Unloaded += (_, _) =>
        {
            model.FollowSermonChanged -= Draw;
            model.FollowSermonHeard -= Flash;
            model.SpotterChanged -= Draw;
            model.PropertyChanged -= OnModelChanged;
        };
    }

    private void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.Cued)) Draw();
    }

    private void Save(Action change)
    {
        change();
        model.Settings.Save();
    }

    /// <summary>The words of the last flash (the self-test reads them).</summary>
    public string Flashed => flashText.Text;

    /// <summary>The draft rows' buttons, by draft (the self-test presses them).</summary>
    public Dictionary<string, (Button Use, Button Edit, Button Distil, Button Dismiss)> DraftButtons { get; } = [];

    private void Flash(string words)
    {
        flashText.Text = words;
        // A point is waiting: the line glows amber and fades to a soft amber (no chime: a sound could reach the hall).
        flash.BeginAnimation(SolidColorBrush.ColorProperty,
            new ColorAnimation(Color.FromArgb(0xD0, 0xE0, 0xA0, 0x20), Color.FromArgb(0x30, 0xE0, 0xA0, 0x20), TimeSpan.FromSeconds(1.6)));
        Draw();
    }

    private void Draw()
    {
        using var _ = Infrastructure.UiWork.Doing("Follow the sermon: drawing the strip");
        follow.IsChecked = model.FollowingSermon;
        auto.IsChecked = model.FollowAutoShow;
        options.Visibility = model.FollowingSermon ? Visibility.Visible : Visibility.Collapsed;
        status.Text = !model.FollowingSermon ? ""
            : model.SpotterListening ? model.FollowStatus
            : $"{model.FollowStatus}. Not listening: press Listen for scripture above.";
        status.Foreground = EditorKit.Res<Brush>(model.FollowingSermon && !model.SpotterListening ? "Warn" : "MutedText");
        status.Visibility = status.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        flashLine.Visibility = model.FollowingSermon && flashText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        showNow.IsEnabled = model.HasCue;

        points.Children.Clear();
        foreach (var point in model.FollowingSermon ? model.FollowPoints : [])
        {
            var (mark, brush) = point.State switch
            {
                MainViewModel.FollowState.Shown => ("✓ ", "FaintText"),
                MainViewModel.FollowState.Heard => ("● ", "Warn"),
                _ => ("", "MutedText"),
            };
            var chip = new Border
            {
                BorderBrush = EditorKit.Res<Brush>(point.State == MainViewModel.FollowState.Heard ? "Warn" : "Border"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 4),
                Child = new TextBlock { Text = $"{mark}{point.Point.Number}  {Short(point.Point.Text)}", FontSize = 11, Foreground = EditorKit.Res<Brush>(brush) },
                ToolTip = point.Point.Text,
            };
            points.Children.Add(chip);
        }

        drafts.Children.Clear();
        DraftButtons.Clear();
        foreach (var draft in model.FollowingSermon ? model.SermonDrafts : [])
            drafts.Children.Add(DraftRow(draft));
    }

    private static string Short(string text) => text.Length <= 34 ? text : text[..34].TrimEnd() + "…";

    // A draft card: the line with its gold word, what marked it, and Use / Edit / Distil / Dismiss.
    private Border DraftRow(MainViewModel.SermonDraft draft)
    {
        var line = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(0, 0, 0, 2) };
        foreach (var (word, gold) in Words(draft.Line))
            line.Inlines.Add(new Run(word) { FontWeight = gold ? FontWeights.Bold : FontWeights.Normal, Foreground = gold ? new SolidColorBrush(Color.FromRgb(0xCD, 0xAE, 0x72)) : EditorKit.Res<Brush>("Text") });
        var about = string.Join(" · ", new[] { draft.Wording, draft.Line.Kicker, draft.Line.Reference, $"“{draft.Heard.Marker}”" }.Where(s => !string.IsNullOrEmpty(s)));
        var info = new TextBlock { Text = about, FontSize = 10, Foreground = EditorKit.Res<Brush>("FaintText") };
        var use = EditorKit.Button("Use", () => model.UseDraft(draft), "Makes the Quote card and puts it in Next up. Enter shows it.", accent: true);
        var edit = EditorKit.Button("Edit", () => EditDraft(draft), "Change the line, the gold word or the label.");
        var feedback = new TextBlock { FontSize = 10, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = EditorKit.Res<Brush>("FaintText") };
        var distil = EditorKit.Button("Distil", async () =>
        {
            feedback.Text = "Asking the assistant…";
            feedback.Text = await model.DistilDraftAsync(draft, CancellationToken.None);
        }, "Optional: asks the assistant to word this one point in the house style. Only this point's words are sent.");
        distil.IsEnabled = model.AssistantUnavailable is null;
        if (!distil.IsEnabled) distil.ToolTip = $"Distil needs the assistant: {model.AssistantUnavailable}";
        ToolTipService.SetShowOnDisabled(distil, true);
        var dismiss = EditorKit.Button("Dismiss", () => model.DismissDraft(draft), "Takes it out of the list.");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        foreach (var b in new[] { use, edit, distil, dismiss })
        {
            b.Margin = new Thickness(0, 0, 6, 0);
            buttons.Children.Add(b);
        }
        buttons.Children.Add(feedback);
        DraftButtons[draft.Id] = (use, edit, distil, dismiss);
        var stack = new StackPanel();
        stack.Children.Add(line);
        stack.Children.Add(info);
        stack.Children.Add(buttons);
        return new Border
        {
            Child = stack, BorderBrush = EditorKit.Res<Brush>("Border"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 6),
        };
    }

    // The line's words, with the emphasis word marked.
    private static IEnumerable<(string Word, bool Gold)> Words(QuoteLine line)
    {
        var done = false;
        foreach (var word in line.Text.Split(' '))
        {
            var gold = !done && line.Emphasis is { } e && string.Equals(word.Trim(',', ';', ':', '.', '?'), e, StringComparison.OrdinalIgnoreCase);
            done |= gold;
            yield return (word + " ", gold);
        }
    }

    private void EditDraft(MainViewModel.SermonDraft draft)
    {
        var editor = new QuoteLineEditor(draft.Line) { Owner = Window.GetWindow(this) };
        if (editor.ShowDialog() == true) model.EditDraft(draft, editor.Line);
    }
}

/// <summary>Edit a point card's line, its gold word and its label.</summary>
public sealed class QuoteLineEditor : Window
{
    private readonly TextBox text, emphasis, kicker;

    public QuoteLine Line { get; private set; }

    public QuoteLineEditor(QuoteLine line)
    {
        Line = line;
        Title = "Edit the point";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = EditorKit.Res<Brush>("BasePlane");
        text = new TextBox { Text = line.Text, TextWrapping = TextWrapping.Wrap, AcceptsReturn = false, MinHeight = 48 };
        emphasis = new TextBox { Text = line.Emphasis ?? "" };
        kicker = new TextBox { Text = line.Kicker ?? "" };
        var ok = EditorKit.Button("OK", () =>
        {
            var words = text.Text.Trim();
            var gold = emphasis.Text.Trim();
            Line = line with
            {
                Text = words,
                Emphasis = gold.Length == 0 || !words.Contains(gold, StringComparison.OrdinalIgnoreCase) ? MxU.Slides.Assistant.Following.AsSaid.EmphasisOf(words) : gold,
                Kicker = kicker.Text.Trim().Length == 0 ? null : kicker.Text.Trim(),
            };
            DialogResult = true;
        }, accent: true);
        ok.IsDefault = true;
        var cancel = EditorKit.Button("Cancel", () => DialogResult = false);
        cancel.IsCancel = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        cancel.Margin = new Thickness(0, 0, 6, 0);
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(EditorKit.Row("Line", text, 90));
        panel.Children.Add(EditorKit.Row("Gold word", emphasis, 90));
        panel.Children.Add(EditorKit.Row("Label", kicker, 90));
        panel.Children.Add(EditorKit.Muted("Keep it to one truth in 6–14 words. The gold word must be in the line."));
        panel.Children.Add(buttons);
        Content = panel;
    }
}
