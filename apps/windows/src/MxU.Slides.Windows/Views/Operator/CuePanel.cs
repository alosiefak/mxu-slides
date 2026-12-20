using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MxU.Slides.Windows.Rendering;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views;

/// <summary>
/// The "Next up" box under the live preview (Windows only, see MainViewModel.Cue.cs). It always
/// shows the <b>Preview first</b> switch. With the switch on, a clicked slide or media item
/// appears here first: a picture of it (a video plays, silently, on players of its own), what it
/// is, and the Take and Cancel buttons.
/// </summary>
public sealed class CuePanel : UserControl
{
    private static readonly Brush Amber = Frozen(Color.FromRgb(0xFF, 0x9F, 0x0A));

    private readonly CheckBox toggle = new()
    {
        Content = "Preview first", FontSize = 11, VerticalAlignment = VerticalAlignment.Center,
        ToolTip = "On: a click on a slide, a picture or a video shows it here first, on this laptop only and without sound.\n"
            + "Take (or Space, Enter, the right arrow, or a second click on it) then puts it on the screens.\n"
            + "Off: one click shows it straight away.",
    };
    private readonly TextBlock hint = new()
    {
        Text = "Click a slide or a video to see it here first.", FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
    };
    private readonly StackPanel box = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock title = new() { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock detail = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    private readonly SceneView picture = new() { PlaysVideo = true, PlaybackScope = MainViewModel.CueScope, IsAudible = _ => false };
    private readonly Button take;
    private MainViewModel? model;

    public CuePanel()
    {
        hint.Foreground = detail.Foreground = EditorKit.Res<Brush>("MutedText");
        toggle.Click += (_, _) =>
        {
            if (model is not null) model.PreviewFirst = toggle.IsChecked == true;
        };

        var badge = new Border
        {
            Background = Amber, CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "NEXT UP", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.Black },
        };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(badge, Dock.Left);
        DockPanel.SetDock(detail, Dock.Right);
        header.Children.Add(badge);
        header.Children.Add(detail);
        header.Children.Add(title);

        // 16:9, like the live preview above it.
        var frame = new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true, Background = Brushes.Black, BorderBrush = Amber, BorderThickness = new Thickness(2), Child = picture };
        frame.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) picture.Height = Math.Max(0, (frame.ActualWidth - 4) * 9 / 16);
        };

        var cancel = new Button { Content = "Cancel", Padding = new Thickness(8), Margin = new Thickness(0, 0, 4, 0), ToolTip = "Take it out of Next up without showing it" };
        cancel.Click += (_, _) => model?.CancelCueCommand.Execute(null);
        take = new Button
        {
            Content = "Take  (Space)", Padding = new Thickness(8), Margin = new Thickness(4, 0, 0, 0), FontWeight = FontWeights.SemiBold,
            Style = EditorKit.Res<Style>("AccentButton"), ToolTip = "Put it on the screens now (Space, Enter, the right arrow, or click it again)",
        };
        take.Click += (_, _) => model?.TakeCommand.Execute(null);
        var buttons = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        buttons.ColumnDefinitions.Add(new ColumnDefinition());
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        Grid.SetColumn(take, 1);
        buttons.Children.Add(cancel);
        buttons.Children.Add(take);

        box.Children.Add(header);
        box.Children.Add(frame);
        box.Children.Add(buttons);
        Content = new StackPanel { Children = { toggle, hint, box } };
        DataContextChanged += (_, _) => Attach(OperatorKit.Model(this));
        Unloaded += (_, _) =>
        {
            Watch(false);
            picture.Present((Core.Animation.AnimatedScene?)null, SceneTransition.Cut); // lets its video player go
        };
        Loaded += (_, _) =>
        {
            Watch(true);
            Refresh();
        };
    }

    /// <summary>The Next-up picture and the Take button, for the self-test.</summary>
    internal SceneView Picture => picture;
    internal Button TakeButton => take;
    internal CheckBox Toggle => toggle;

    private void Attach(MainViewModel? next)
    {
        if (ReferenceEquals(model, next)) return;
        Watch(false);
        model = next;
        if (model is not null) picture.Media = model.Media;
        Watch(IsLoaded);
        Refresh();
    }

    /// <summary>Listens to the model only while on screen, so a panel that has gone (Volunteer Mode makes a new one each time) lets go.</summary>
    private void Watch(bool on)
    {
        if (model is null) return;
        model.PropertyChanged -= OnModelChanged;
        if (on) model.PropertyChanged += OnModelChanged;
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.Cued) or nameof(MainViewModel.PreviewFirst) or nameof(MainViewModel.IsEditing)) Refresh();
    }

    private void Refresh()
    {
        if (model is null) return;
        var cue = model.Cued;
        toggle.IsChecked = model.PreviewFirst;
        hint.Visibility = model.PreviewFirst && cue is null && !model.IsEditing ? Visibility.Visible : Visibility.Collapsed;
        box.Visibility = cue is null ? Visibility.Collapsed : Visibility.Visible;
        title.Text = cue?.Title ?? "";
        detail.Text = cue?.Detail ?? "";
        if (IsLoaded || cue is null) picture.Present(cue?.Scene, SceneTransition.Cut);
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
