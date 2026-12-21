using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using MxU.Slides.Core.Outputs;
using MxU.Slides.Production.Devices;
using MxU.Slides.Windows.Rendering;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views.Stream;

/// <summary>
/// The Stream strip (Phase 23): the one control the stream adds to the main window, under the live
/// preview. A small live picture of what the stream sends, three big buttons (Stream graphics On/Off,
/// Clear stream, Logo), and a picture of how songs look on the stream now, which opens the cards.
/// It is hidden until a stream output is set up, and the red ON AIR shows only when the ATEM itself
/// says its key is on air.
/// </summary>
public sealed class StreamStrip : UserControl
{
    private static readonly Brush Red = StreamPictures.Frozen(Color.FromRgb(0xDC, 0x26, 0x26));
    private static readonly Brush Green = StreamPictures.Frozen(Color.FromRgb(0x22, 0xC5, 0x5E));
    private static readonly Brush Amber = StreamPictures.Frozen(Color.FromRgb(0xF5, 0x9E, 0x0B));

    private readonly SceneView picture = new() { PlaysVideo = true, PlaybackScope = "live", IsAudible = _ => false };
    private readonly Border badge = new() { CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock badgeText = new() { FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.White };
    private readonly TextBlock atem = new() { FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
    private readonly Ellipse light = new() { Width = 8, Height = 8, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Button graphics = Big("Stream graphics: On", "On: the stream shows the words and pictures as the rules say.\nOff: nothing from this laptop on the stream; the camera is clean. Press again to bring it all back.");
    private readonly Button clear = Big("Clear stream", "Takes down everything that is on the stream only (stream-only overlays and the logo) right now. The church screens don't change.");
    private readonly Button logo = Big("Logo: Off", "The church logo in the corner of the stream, on or off.");
    private readonly Button songs = new() { Padding = new Thickness(4), Margin = new Thickness(0, 8, 0, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly Popup cards = new() { StaysOpen = false, Placement = PlacementMode.Bottom, AllowsTransparency = true };
    private MainViewModel? model;

    public StreamStrip()
    {
        badge.Child = badgeText;
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(badge, Dock.Left);
        header.Children.Add(badge);
        var link = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        link.Children.Add(light);
        link.Children.Add(atem);
        header.Children.Add(link);

        var frame = new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true, Background = Brushes.Black, Child = picture, Width = 176 };
        picture.Height = 99;
        var buttons = new UniformGrid { Rows = 3, Margin = new Thickness(8, 0, 0, 0) };
        buttons.Children.Add(graphics);
        buttons.Children.Add(clear);
        buttons.Children.Add(logo);
        var row = new DockPanel();
        DockPanel.SetDock(frame, Dock.Left);
        row.Children.Add(frame);
        row.Children.Add(buttons);

        graphics.Click += (_, _) => model?.ToggleStreamGraphics();
        clear.Click += (_, _) => model?.ClearStream();
        logo.Click += (_, _) => model?.ToggleStreamLogo();
        songs.Click += (_, _) => OpenCards();
        cards.PlacementTarget = songs;

        Content = new Border
        {
            BorderBrush = EditorKit.Res<Brush>("Border"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 10, 0, 0),
            Child = new StackPanel { Children = { header, row, songs, cards } },
        };
        Visibility = Visibility.Collapsed;
        DataContextChanged += (_, _) => Attach(OperatorKit.Model(this));
        Loaded += (_, _) =>
        {
            Watch(true);
            Refresh();
        };
        Unloaded += (_, _) => Watch(false);
    }

    /// <summary>For the self-test.</summary>
    internal SceneView Picture => picture;
    internal Button GraphicsButton => graphics;
    internal Button ClearButton => clear;
    internal Button LogoButton => logo;
    internal Button SongsButton => songs;
    internal Popup Cards => cards;

    private static Button Big(string text, string tooltip) => new()
    {
        Content = text, Padding = new Thickness(6, 5, 6, 5), Margin = new Thickness(0, 0, 0, 4), FontWeight = FontWeights.SemiBold, ToolTip = tooltip,
    };

    private void Attach(MainViewModel? next)
    {
        if (ReferenceEquals(model, next)) return;
        Watch(false);
        model = next;
        if (model is not null) picture.Media = model.Media;
        Watch(IsLoaded);
        Refresh();
    }

    private void Watch(bool on)
    {
        if (model is null) return;
        model.StreamChanged -= Refresh;
        if (on) model.StreamChanged += Refresh;
        model.Outputs?.Watch(picture, () => model.Stream?.ScreenId, on && model.IsStreamSetUp);
        if (!on) picture.Present((Core.Animation.AnimatedScene?)null, SceneTransition.Cut);
    }

    private bool watching;

    private void Refresh()
    {
        if (model is null) return;
        var setUp = model.IsStreamSetUp && !model.IsEditing;
        Visibility = setUp ? Visibility.Visible : Visibility.Collapsed;
        if (!setUp)
        {
            if (watching) model.Outputs?.Watch(picture, () => null, false);
            watching = false;
            return;
        }
        if (!watching && IsLoaded) model.Outputs?.Watch(picture, () => model.Stream?.ScreenId, true);
        watching = IsLoaded;

        var onAir = model.StreamOnAir;
        var graphicsOn = model.StreamGraphicsOn;
        badge.Background = onAir ? Red : EditorKit.Res<Brush>("Raised");
        badgeText.Text = onAir ? "● ON AIR" : graphicsOn ? "STREAM" : "STREAM · CAMERA CLEAN";
        badgeText.Foreground = onAir ? Brushes.White : EditorKit.Res<Brush>("Text");
        var status = model.StreamAtemStatus;
        light.Visibility = atem.Visibility = status is null ? Visibility.Collapsed : Visibility.Visible;
        light.Fill = status?.State switch
        {
            DeviceState.Online => Green,
            DeviceState.Connecting => Amber,
            _ => Red,
        };
        atem.Text = status?.State switch
        {
            DeviceState.Online => "ATEM connected",
            DeviceState.Connecting => "Finding the ATEM…",
            _ => "ATEM not answering",
        };
        atem.Foreground = EditorKit.Res<Brush>("MutedText");
        atem.ToolTip = status?.Detail;

        graphics.Content = graphicsOn ? "Stream graphics: On" : "Stream graphics: Off";
        graphics.Style = graphicsOn ? EditorKit.Res<Style>("AccentButton") : null;
        logo.Content = model.StreamLogoOn ? "Logo: On" : "Logo: Off";
        logo.IsEnabled = model.HasStreamLogo;
        logo.ToolTip = model.HasStreamLogo ? "The church logo in the corner of the stream, on or off." : "Add the church logo first: Overlays › Corner logo…";

        if (model.StreamCards is { } current)
        {
            var line = new DockPanel();
            var pictureOf = StreamPictures.For(current.Stream.Stream, null, 64);
            DockPanel.SetDock(pictureOf, Dock.Left);
            line.Children.Add(pictureOf);
            var words = new StackPanel { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(new TextBlock { Text = $"Songs on the stream: {current.Stream.Title}", FontWeight = FontWeights.SemiBold, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis });
            words.Children.Add(new TextBlock { Text = $"Church screens: {current.Church.Title}  ·  tap to change", FontSize = 10.5, Foreground = EditorKit.Res<Brush>("MutedText"), TextTrimming = TextTrimming.CharacterEllipsis });
            line.Children.Add(words);
            songs.Content = line;
        }
    }

    /// <summary>The picture cards: four for the stream, three for the church screens. One tap changes how songs show.</summary>
    internal void OpenCards()
    {
        if (model?.StreamCards is not { } current) return;
        var panel = new StackPanel { Margin = new Thickness(12) };
        void Row(string title, IReadOnlyList<StreamCard> list, StreamCard chosen)
        {
            panel.Children.Add(new TextBlock { Text = title, Style = EditorKit.Res<Style>("SectionLabel"), Margin = new Thickness(0, 0, 0, 6) });
            var wrap = new WrapPanel { MaxWidth = 660 };
            foreach (var card in list)
                wrap.Children.Add(StreamPictures.Card(card, card == chosen, () =>
                {
                    model.PickStreamCard(card);
                    cards.IsOpen = false;
                }));
            panel.Children.Add(wrap);
        }
        Row("SONGS ON THE STREAM", StreamCard.ForStream, current.Stream);
        Row("SONGS ON THE CHURCH SCREENS", StreamCard.ForChurch, current.Church);
        panel.Children.Add(new TextBlock
        {
            Text = "Your choice stays until you tap another card.", FontSize = 11, Foreground = EditorKit.Res<Brush>("MutedText"),
        });
        cards.Child = new Border
        {
            Background = EditorKit.Res<Brush>("Card"), BorderBrush = EditorKit.Res<Brush>("Border"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = panel,
        };
        cards.IsOpen = true;
    }
}
