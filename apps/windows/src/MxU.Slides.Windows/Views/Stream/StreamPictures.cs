using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MxU.Slides.Core.Outputs;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views.Stream;

/// <summary>
/// The small drawings the stream's cards use (Phase 23): a picture of what the stream or the church
/// screen will look like, so a volunteer chooses by looking, not by reading. Drawn with WPF shapes:
/// a dim "camera" picture with a person in it, and pale bars for words.
/// </summary>
internal static class StreamPictures
{
    private static readonly Brush Words = Frozen(Color.FromRgb(0xF4, 0xF1, 0xEA));
    private static readonly Brush Plate = Frozen(Color.FromArgb(0xC8, 0x10, 0x0C, 0x08));

    public static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Brush Camera()
    {
        var brush = new LinearGradientBrush(Color.FromRgb(0x4A, 0x3C, 0x2E), Color.FromRgb(0x1F, 0x1A, 0x16), 90);
        brush.Freeze();
        return brush;
    }

    private static Brush Background()
    {
        var brush = new LinearGradientBrush(Color.FromRgb(0x3B, 0x2A, 0x6E), Color.FromRgb(0x0E, 0x3A, 0x5A), 30);
        brush.Freeze();
        return brush;
    }

    /// <summary>A picture of the stream under one shape (or a church screen under one church shape).</summary>
    public static FrameworkElement For(StreamShape? stream, ChurchShape? church, double width = 132)
    {
        var height = width * 9 / 16;
        var canvas = new Canvas { Width = width, Height = height, ClipToBounds = true };
        void Box(double x, double y, double w, double h, Brush fill) =>
            canvas.Children.Add(new Rectangle { Width = w * width, Height = h * height, Fill = fill, RadiusX = 1.5, RadiusY = 1.5, Margin = new Thickness(x * width, y * height, 0, 0) });
        void Lines(double x, double y, double w, int count, double gap = 0.09)
        {
            for (var i = 0; i < count; i++) Box(x + (i % 2 == 1 ? w * 0.08 : 0), y + i * gap, w * (i % 2 == 1 ? 0.84 : 1), 0.045, Words);
        }
        if (stream is { } shape)
        {
            canvas.Background = shape is StreamShape.FullScreen ? Background() : Camera();
            if (shape != StreamShape.FullScreen)
            {
                // The preacher: a head and shoulders in the middle of the camera picture.
                canvas.Children.Add(new Ellipse { Width = width * 0.11, Height = width * 0.11, Fill = Frozen(Color.FromRgb(0xB8, 0x8B, 0x6A)), Margin = new Thickness(width * 0.445, height * 0.2, 0, 0) });
                canvas.Children.Add(new Rectangle { Width = width * 0.26, Height = height * 0.5, RadiusX = width * 0.08, RadiusY = width * 0.08, Fill = Frozen(Color.FromRgb(0x24, 0x34, 0x4F)), Margin = new Thickness(width * 0.37, height * 0.43, 0, 0) });
            }
            switch (shape)
            {
                case StreamShape.LowerThird:
                    Box(0.08, 0.72, 0.84, 0.2, Plate);
                    Lines(0.14, 0.76, 0.72, 2);
                    break;
                case StreamShape.SideThird:
                    Box(0.6, 0.12, 0.34, 0.76, Plate);
                    Lines(0.64, 0.24, 0.26, 5);
                    break;
                case StreamShape.FullScreen:
                    Lines(0.18, 0.34, 0.64, 3, 0.12);
                    break;
                case StreamShape.Corner:
                    Box(0.62, 0.62, 0.34, 0.34, Background());
                    Box(0.69, 0.75, 0.2, 0.08, Words);
                    break;
            }
        }
        else
        {
            canvas.Background = church == ChurchShape.Plain ? Brushes.Black : Background();
            if (church != ChurchShape.Hidden) Lines(0.16, 0.32, 0.68, 3, 0.13);
        }
        return new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true, Child = canvas, Width = width, Height = height };
    }

    /// <summary>One tappable card: its picture, its title, one line about it, and what the ATEM should be set to.</summary>
    public static Button Card(StreamCard card, bool chosen, Action tapped, double width = 150)
    {
        var panel = new StackPanel { Width = width };
        panel.Children.Add(For(card.Stream, card.Church, width - 8));
        panel.Children.Add(new TextBlock { Text = card.Title, FontWeight = FontWeights.SemiBold, FontSize = 12, Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = card.Detail, FontSize = 10.5, Foreground = EditorKit.Res<Brush>("MutedText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        panel.Children.Add(new TextBlock { Text = card.Atem, FontSize = 9.5, Foreground = EditorKit.Res<Brush>("MutedText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0), FontStyle = FontStyles.Italic });
        var button = new Button
        {
            Content = panel, Padding = new Thickness(4), Margin = new Thickness(0, 0, 8, 8), Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Left,
            VerticalContentAlignment = VerticalAlignment.Top, BorderThickness = new Thickness(2),
            BorderBrush = chosen ? EditorKit.Res<Brush>("Accent") : Brushes.Transparent, Background = EditorKit.Res<Brush>("Raised"),
            ToolTip = chosen ? "This is the choice now" : $"Tap to use: {card.Title}",
        };
        button.Click += (_, _) => tapped();
        return button;
    }
}

/// <summary>
/// The Church / Stream / Both chip on a service row or a tile, placed in XAML with its DataContext
/// bound to an <see cref="AudienceChip"/>. A click moves it on: Both → Church → Stream → Both.
/// </summary>
public sealed class AudienceChipView : Button
{
    private static readonly Brush StreamBrush = StreamPictures.Frozen(Color.FromRgb(0x25, 0x63, 0xEB));
    private static readonly Brush ChurchBrush = StreamPictures.Frozen(Color.FromRgb(0xB4, 0x53, 0x09));

    public AudienceChipView()
    {
        Padding = new Thickness(5, 0, 5, 0);
        Margin = new Thickness(4, 0, 0, 0);
        MinWidth = 0;
        FontSize = 9;
        FontWeight = FontWeights.SemiBold;
        Cursor = Cursors.Hand;
        Focusable = false;
        VerticalAlignment = VerticalAlignment.Center;
        ToolTip = "Where this goes. Both: the church screens and the stream. Church: the church screens only. Stream: the stream only. Click to change.";
        SetBinding(ContentProperty, new Binding(nameof(AudienceChip.Label)));
        SetBinding(VisibilityProperty, new Binding(nameof(AudienceChip.Shows)) { Converter = new BooleanToVisibilityConverter() });
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is AudienceChip old) old.PropertyChanged -= Changed;
            if (e.NewValue is AudienceChip chip) chip.PropertyChanged += Changed;
            Paint();
        };
        Click += (_, _) =>
        {
            if (DataContext is AudienceChip chip && Application.Current?.MainWindow?.DataContext is MainViewModel model)
                model.CycleAudienceCommand.Execute(chip);
        };
    }

    private void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Paint();

    private void Paint()
    {
        var value = (DataContext as AudienceChip)?.Value ?? StreamAudience.Both;
        Background = value switch
        {
            StreamAudience.Stream => StreamBrush,
            StreamAudience.Church => ChurchBrush,
            _ => EditorKit.Res<Brush>("Raised"),
        };
        Foreground = value == StreamAudience.Both ? EditorKit.Res<Brush>("MutedText") : Brushes.White;
    }
}
