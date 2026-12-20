using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Automation;
using MxU.Slides.Core.Branding;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;
using MxU.Slides.Windows.Rendering;
using MxU.Slides.Windows.ViewModels;
using SceneTransition = MxU.Slides.Windows.Rendering.SceneTransition;

namespace MxU.Slides.Windows.Views;

/// <summary>
/// The corner logo's window (Overlays › Corner logo…): switch it on, add the logo pictures, and
/// choose the corner, the size, how long each stays, how it arrives and what sits behind it. A
/// small picture at the top plays the logo over a sample background as you change things; the
/// real screens follow a moment after you stop. The work is done by
/// <see cref="MainViewModel.SetCornerLogo"/>; this is only the form. Windows only.
/// </summary>
public sealed class CornerLogoWindow : Window
{
    private static CornerLogoWindow? open;

    private readonly MainViewModel model;
    private readonly CheckBox on = new() { Content = "Show the logo on the screens", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) };
    private readonly CheckBox cutOut = new()
    {
        Content = "Cut out a white background", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0),
        ToolTip = "A logo drawn on a white page is cut out like a sticker, so the white doesn't cover the video. A see-through PNG or a photo is left as it is.",
    };
    private readonly WrapPanel tiles = new();
    private readonly StackPanel controls = new();
    private readonly SceneView preview = new() { PlaysVideo = false };
    private readonly DispatcherTimer commit = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private CornerLogoSettings settings;
    private int previewSerial;
    private bool refreshing;

    /// <summary>Opens the window, or brings it forward if it is already open.</summary>
    public static void Open(Window owner, MainViewModel model)
    {
        if (open is not null)
        {
            open.Activate();
            return;
        }
        open = new CornerLogoWindow(owner, model);
        open.Closed += (_, _) => open = null;
        open.Show();
    }

    private CornerLogoWindow(Window owner, MainViewModel model)
    {
        this.model = model;
        settings = model.CornerLogo;
        EditorKit.Dress(this, owner, "Corner logo", 470, double.NaN);
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        preview.Media = model.Media;

        on.Click += (_, _) => Change(settings with { On = on.IsChecked == true }, now: true);
        commit.Tick += (_, _) => Commit();

        var frame = new Border
        {
            CornerRadius = new CornerRadius(4), ClipToBounds = true, Background = Brushes.Black, Child = preview, Margin = new Thickness(0, 0, 0, 4),
            BorderBrush = EditorKit.Res<Brush>("MutedText"), BorderThickness = new Thickness(1),
        };
        frame.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) preview.Height = Math.Max(0, (frame.ActualWidth - 2) * 9 / 16);
        };

        var add = EditorKit.Button("Add logo pictures…", AddPictures, "PNG, JPEG or any picture the media library takes. Add two or more and they take turns.");
        var adding = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Children = { add, cutOut } };

        var done = EditorKit.Button("Done", Close, accent: true);
        done.IsDefault = true;
        done.MinWidth = 90;
        done.HorizontalAlignment = HorizontalAlignment.Right;
        done.Margin = new Thickness(0, 14, 0, 0);

        var body = new StackPanel { Margin = new Thickness(18, 16, 18, 14) };
        body.Children.Add(new TextBlock { Text = "Corner logo", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        body.Children.Add(EditorKit.Muted(
            "A small logo in a corner of every audience screen. It sits over the background and any video, and a key feed carries it over the camera. "
            + "Clear (F1) leaves it up: this switch is the only thing that takes it off.", 11, 10));
        body.Children.Add(on);
        body.Children.Add(frame);
        body.Children.Add(EditorKit.Faint("A sample background. The logo here is the same size and place as on the screens."));
        body.Children.Add(EditorKit.Section("LOGOS"));
        body.Children.Add(tiles);
        body.Children.Add(adding);
        body.Children.Add(EditorKit.Section("LOOK AND MOVEMENT"));
        body.Children.Add(controls);
        body.Children.Add(done);
        Content = new Grid { Children = { body } };

        Loaded += (_, _) => Refresh();
        Closed += (_, _) =>
        {
            Commit();
            preview.Present((AnimatedScene?)null, SceneTransition.Cut);
        };
    }

    /// <summary>For the self-test: the switch, how many logo tiles are drawn, and the sample picture.</summary>
    internal CheckBox Switch => on;
    internal int TileCount => tiles.Children.OfType<Border>().Count();
    internal SceneView Preview => preview;
    internal static CornerLogoWindow? Current => open;

    /// <summary>Takes a change: the sample picture shows it at once, the screens when the hand stops (or at once with <paramref name="now"/>).</summary>
    private void Change(CornerLogoSettings next, bool now = false)
    {
        if (refreshing) return;
        settings = next.Tidied();
        commit.Stop();
        if (now) Commit();
        else commit.Start();
        ShowPreview();
    }

    private void Commit()
    {
        commit.Stop();
        if (settings.Matches(model.CornerLogo)) return;
        model.SetCornerLogo(settings);
    }

    private void Refresh()
    {
        refreshing = true;
        try
        {
            on.IsChecked = settings.On;
            DrawTiles();
            DrawControls();
        }
        finally
        {
            refreshing = false;
        }
        ShowPreview();
    }

    // MARK: The logos

    private IReadOnlyList<MediaItem> Pictures =>
        [.. settings.Ids.Select(id => model.Library.Get<MediaItem>(id)).OfType<MediaItem>().Where(item => item.MediaKind == MediaKind.Image)];

    private void DrawTiles()
    {
        tiles.Children.Clear();
        var pictures = Pictures;
        if (pictures.Count == 0)
        {
            tiles.Children.Add(EditorKit.Muted("No logo yet. Add your church's logo to begin.", 11, 0));
            return;
        }
        foreach (var picture in pictures)
        {
            var image = new Image { Height = 56, MaxWidth = 120, Stretch = Stretch.Uniform, Source = Thumbnail(picture), Margin = new Thickness(6) };
            var remove = EditorKit.Ghost("✕", "Take this logo out of the list (it stays in the media library)", () =>
            {
                settings = settings with { Logos = [.. settings.Ids.Where(id => id != picture.Id)] };
                Commit();
                Refresh();
            }, 10);
            remove.HorizontalAlignment = HorizontalAlignment.Right;
            remove.VerticalAlignment = VerticalAlignment.Top;
            var name = new TextBlock
            {
                Text = picture.Name, FontSize = 10, MaxWidth = 120, TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(4, 0, 4, 4), Foreground = EditorKit.Res<Brush>("MutedText"),
            };
            // Mid-grey behind it, so a white edge and a dark logo both show.
            var stage = new Grid { Background = new SolidColorBrush(Color.FromRgb(0x5A, 0x62, 0x70)), Children = { image, remove } };
            tiles.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(4), ClipToBounds = true, Margin = new Thickness(0, 0, 8, 8), ToolTip = picture.Name,
                BorderBrush = EditorKit.Res<Brush>("MutedText"), BorderThickness = new Thickness(1),
                Child = new StackPanel { Children = { stage, name } },
            });
        }
    }

    private ImageSource? Thumbnail(MediaItem picture)
    {
        if (model.Library.BlobPath(picture) is not { } path) return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelHeight = 112;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is System.IO.IOException or NotSupportedException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    private async void AddPictures()
    {
        var extensions = string.Join(";", Core.Library.LibraryStore.SupportedMediaExtensions.Where(e => Core.Library.LibraryStore.MediaKindOf("x" + e) == MediaKind.Image).Select(e => "*" + e));
        var dialog = new OpenFileDialog { Title = "Choose logo pictures", Multiselect = true, Filter = $"Pictures|{extensions}|All files|*.*" };
        if (dialog.ShowDialog(this) != true) return;
        Commit();
        IsEnabled = false;
        try
        {
            var added = await model.AddCornerLogoPicturesAsync(dialog.FileNames, cutOut.IsChecked == true);
            if (added == 0) model.Notice = "No picture was added: the files chosen aren't pictures the media library can open.";
        }
        finally
        {
            IsEnabled = true;
        }
        settings = model.CornerLogo;
        Refresh();
    }

    // MARK: The controls

    private void DrawControls()
    {
        controls.Children.Clear();
        controls.Children.Add(EditorKit.Row("Corner", EditorKit.Picker(
        [
            new EditorChoice(nameof(LogoCorner.TopRight), "Top right"), new EditorChoice(nameof(LogoCorner.TopLeft), "Top left"),
            new EditorChoice(nameof(LogoCorner.BottomRight), "Bottom right"), new EditorChoice(nameof(LogoCorner.BottomLeft), "Bottom left"),
        ], settings.Corner.ToString(), id => Change(settings with { Corner = Enum.Parse<LogoCorner>(id) }), 160)));
        controls.Children.Add(EditorKit.Row("Size", Slider(settings.Size * 100, CornerLogoSettings.MinimumSize * 100, CornerLogoSettings.MaximumSize * 100, "%",
            "The logo's height, as a share of the screen's height", value => settings with { Size = value / 100 })));
        controls.Children.Add(EditorKit.Row("From the edge", Slider(settings.Margin * 100, 0, 20, "%",
            "The gap between the logo and the corner", value => settings with { Margin = value / 100 })));
        controls.Children.Add(EditorKit.Row("Each stays", Slider(settings.Seconds, CornerLogoSettings.MinimumSeconds, 120, "s",
            "How long each logo stays before the next takes its turn. With one logo, it leaves and comes back this often.", value => settings with { Seconds = value })));
        controls.Children.Add(EditorKit.Row("Arrives", EditorKit.Picker(
        [
            new EditorChoice(nameof(LogoMotion.Spin), "Spin (turns in like a coin)"), new EditorChoice(nameof(LogoMotion.Zoom), "Zoom (grows in)"),
            new EditorChoice(nameof(LogoMotion.Slide), "Slide (from the side)"), new EditorChoice(nameof(LogoMotion.Fade), "Fade (the quietest)"),
        ], settings.Motion.ToString(), id => Change(settings with { Motion = Enum.Parse<LogoMotion>(id) }), 220)));
        controls.Children.Add(EditorKit.Row("Behind it", EditorKit.Picker(
        [
            new EditorChoice(nameof(LogoPlate.None), "Nothing (a cut-out or see-through logo)"), new EditorChoice(nameof(LogoPlate.White), "A white card"),
            new EditorChoice(nameof(LogoPlate.Glass), "A dark glass card"),
        ], settings.Plate.ToString(), id => Change(settings with { Plate = Enum.Parse<LogoPlate>(id) }), 220)));
        controls.Children.Add(EditorKit.Row("Strength", Slider(settings.Opacity * 100, 20, 100, "%",
            "100% is solid; lower lets the picture behind show through, like a TV channel's watermark", value => settings with { Opacity = value / 100 })));
    }

    private DockPanel Slider(double value, double low, double high, string unit, string tooltip, Func<double, CornerLogoSettings> apply)
    {
        var slider = new Slider
        {
            Minimum = low, Maximum = high, Value = Math.Clamp(value, low, high), VerticalAlignment = VerticalAlignment.Center, ToolTip = tooltip,
            SmallChange = 1, LargeChange = 5, IsSnapToTickEnabled = true, TickFrequency = 1, IsMoveToPointEnabled = true,
        };
        var label = new TextBlock
        {
            Width = 48, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Foreground = EditorKit.Res<Brush>("MutedText"),
            Text = $"{slider.Value:0} {unit}",
        };
        slider.ValueChanged += (_, _) =>
        {
            label.Text = $"{slider.Value:0} {unit}";
            Change(apply(slider.Value));
        };
        DockPanel.SetDock(label, Dock.Right);
        return new DockPanel { Children = { label, slider } };
    }

    // MARK: The sample picture

    /// <summary>Plays the first logo arriving, over a sample background, with the settings as they are in the window.</summary>
    private void ShowPreview()
    {
        if (!IsLoaded) return;
        var show = new ShowState();
        if (Pictures.FirstOrDefault(p => p.Id == model.CornerLogoShowing?.Id) is { } picture || (picture = Pictures.FirstOrDefault()) is not null)
        {
            var shown = settings;
            var id = $"corner-logo-preview-{++previewSerial}";
            show.ShowCornerLogo(canvas => CornerLogos.Overlay(shown, picture, canvas, id));
        }
        var scene = show.AnimatedScene(SceneSize.Hd);
        scene.AddItem(new RenderItem
        {
            Id = "corner-logo-preview-backdrop", Frame = new SceneRect(SceneSize.Hd),
            Content = new ItemContent.Shape(new ShapeStyle(SceneShapeKind.Rect, new SceneFill.LinearGradient(35,
            [
                new SceneGradientStop(new SceneColor(0.05, 0.09, 0.22), 0), new SceneGradientStop(new SceneColor(0.10, 0.36, 0.45), 0.6),
                new SceneGradientStop(new SceneColor(0.78, 0.55, 0.25), 1),
            ]))),
        }, LayerKind.StillGraphics);
        preview.Present(scene, SceneTransition.Cut);
    }
}
