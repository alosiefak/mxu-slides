using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Outputs;
using MxU.Slides.Core.Scene;
using MxU.Slides.Windows.Infrastructure;
using MxU.Slides.Windows.Outputs;
using MxU.Slides.Windows.Rendering;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views.Stream;

/// <summary>
/// Set up the stream… (Screens &amp; Settings), used once (Phase 23). Four steps, each a choice of
/// pictures: which display goes to the ATEM, the key colour, the style of the words, and done (with
/// the ATEM's own steps for that colour, and the optional "Let MxU Slides switch the stream keyer").
/// Nothing changes until Finish, so Cancel always leaves things as they were.
/// </summary>
internal sealed class StreamSetupWindow : Window
{
    private static readonly string[] Titles = ["The cable", "The colour", "The words", "Done"];

    private readonly MainViewModel model;
    private readonly StackPanel chips = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
    private readonly ContentControl page = new();
    private readonly Button back;
    private readonly Button next;
    private int step;

    // The choices, filled with what is set up now (or the recommended ones).
    private string? display;
    private string? displayName;
    private KeyFeedMode colour = KeyFeedMode.Blue;
    private string? styleId;
    private bool follows;
    private string? atemId;
    private int input = 2;

    public StreamSetupWindow(Window? owner, MainViewModel model)
    {
        this.model = model;
        EditorKit.Dress(this, owner, "Set up the stream", 760, 640);
        var setup = model.Settings.Stream;
        if (setup?.ScreenId is { } id && model.Outputs?.Config is { } config && config.Screen(id) is not null)
        {
            display = config.Device(id);
            displayName = config.DeviceName(id);
            colour = config.KeyFeed(id) is var mode and not KeyFeedMode.Off ? mode : KeyFeedMode.Blue;
        }
        styleId = setup?.StyleThemeId ?? Styles().FirstOrDefault()?.Id;
        follows = setup?.AtemFollows ?? false;
        atemId = setup?.AtemDeviceId ?? model.AtemDevices.FirstOrDefault()?.Id;
        input = setup?.AtemInput ?? 2;

        var header = new StackPanel { Margin = new Thickness(28, 20, 28, 14) };
        header.Children.Add(new TextBlock { Text = "Set up the stream", FontSize = 20, FontWeight = FontWeights.SemiBold });
        header.Children.Add(chips);
        var cancel = EditorKit.Button("Cancel", Close);
        back = EditorKit.Button("Back", () => Go(step - 1));
        back.Margin = new Thickness(0, 0, 8, 0);
        next = EditorKit.Button("Continue", () =>
        {
            if (step == Titles.Length - 1) Finish();
            else Go(step + 1);
        }, accent: true);
        next.IsDefault = true;
        var footer = new DockPanel { Margin = new Thickness(28, 12, 28, 18) };
        DockPanel.SetDock(cancel, Dock.Left);
        footer.Children.Add(cancel);
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        right.Children.Add(back);
        right.Children.Add(next);
        footer.Children.Add(right);
        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(new Border
        {
            BorderBrush = EditorKit.Res<Brush>("Border"), BorderThickness = new Thickness(0, 1, 0, 1), Padding = new Thickness(28, 18, 28, 18),
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = page },
        });
        Content = root;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        Go(0);
    }

    /// <summary>Which step it's on, and moving on (the self-test pictures each step).</summary>
    internal int Step => step;

    internal void Next() => Go(step + 1);

    internal void Choose(string? device, string? name, KeyFeedMode key, string? style)
    {
        display = device;
        displayName = name;
        colour = key;
        styleId = style;
        Go(step);
    }

    private void Go(int to)
    {
        step = Math.Clamp(to, 0, Titles.Length - 1);
        chips.Children.Clear();
        for (var i = 0; i < Titles.Length; i++)
        {
            var on = i == step;
            var chip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 0) };
            chip.Children.Add(new Border
            {
                Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = on ? EditorKit.Res<Brush>("Accent") : EditorKit.Res<Brush>("Raised"),
                Child = new TextBlock { Text = (i + 1).ToString(CultureInfo.InvariantCulture), FontSize = 11, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            });
            chip.Children.Add(new TextBlock { Text = Titles[i], Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = on ? EditorKit.Res<Brush>("Text") : EditorKit.Res<Brush>("MutedText") });
            chips.Children.Add(chip);
        }
        back.Visibility = step > 0 ? Visibility.Visible : Visibility.Collapsed;
        next.Content = step == Titles.Length - 1 ? "Finish" : "Continue";
        page.Content = step switch
        {
            0 => CableStep(),
            1 => ColourStep(),
            2 => StyleStep(),
            _ => DoneStep(),
        };
    }

    private static TextBlock Heading(string text) => new() { Text = text, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };

    private static TextBlock Body(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = EditorKit.Res<Brush>("MutedText"), Margin = new Thickness(0, 0, 0, 12), FontSize = 13 };

    private static Button Tile(UIElement picture, string title, string detail, bool chosen, bool enabled, Action pick, double width = 200)
    {
        var panel = new StackPanel { Width = width };
        panel.Children.Add(picture);
        panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = detail, FontSize = 11, Foreground = EditorKit.Res<Brush>("MutedText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        var button = new Button
        {
            Content = panel, Padding = new Thickness(6), Margin = new Thickness(0, 0, 10, 10), BorderThickness = new Thickness(2), IsEnabled = enabled,
            BorderBrush = chosen ? EditorKit.Res<Brush>("Accent") : Brushes.Transparent, Background = EditorKit.Res<Brush>("Raised"),
            HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top, Cursor = Cursors.Hand,
        };
        button.Click += (_, _) => pick();
        return button;
    }

    // MARK: 1. The cable

    private UIElement CableStep()
    {
        var panel = new StackPanel();
        panel.Children.Add(Heading("Which plug goes to the ATEM?"));
        panel.Children.Add(Body("Plug one cable from the laptop into an ATEM input. Windows sees it as another display. Pick it here. "
            + "Not sure which is which? Press Identify: each display shows its number for a few seconds."));
        var config = model.Outputs?.Config;
        var streamScreen = model.Settings.Stream?.ScreenId;
        var wrap = new WrapPanel();
        foreach (var d in Displays.All())
        {
            var device = OutputDevice.Display(d.DeviceName);
            // A display another screen already uses (the hall TV) can't be taken: that would blank the hall.
            var usedBy = config?.Screens.FirstOrDefault(s => s.Id != streamScreen && config.Device(s.Id) == device);
            var inUse = d.IsPrimary || usedBy is not null;
            var detail = d.IsPrimary ? "This laptop's own screen" : usedBy is not null ? $"In use: {usedBy.Name}" : $"{d.Width} × {d.Height} · free";
            wrap.Children.Add(Tile(Monitor(d.FriendlyName, inUse), d.FriendlyName, detail, display == device, !inUse, () => Choose(device, d.FriendlyName, colour, styleId), 160));
        }
        wrap.Children.Add(Tile(Monitor("No cable yet", false), "No cable yet", "Set it up now. Plug in later and pick the display in Screens or here.", display is null, true,
            () => Choose(null, null, colour, styleId), 160));
        panel.Children.Add(wrap);
        var identify = EditorKit.Button("Identify displays", OutputManager.Identify);
        identify.HorizontalAlignment = HorizontalAlignment.Left;
        panel.Children.Add(identify);
        return panel;
    }

    private static FrameworkElement Monitor(string name, bool dim)
    {
        var screen = new Border
        {
            Height = 80, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(4), BorderBrush = EditorKit.Res<Brush>("BorderStrong"),
            Background = dim ? EditorKit.Res<Brush>("Card") : new LinearGradientBrush(Color.FromRgb(0x1D, 0x4E, 0xD8), Color.FromRgb(0x0F, 0x23, 0x5E), 90),
            Child = new TextBlock { Text = name, Foreground = Brushes.White, FontSize = 11, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6) },
        };
        var stand = new Border { Width = 30, Height = 8, Background = EditorKit.Res<Brush>("BorderStrong"), HorizontalAlignment = HorizontalAlignment.Center };
        return new StackPanel { Children = { screen, stand } };
    }

    // MARK: 2. The colour

    private UIElement ColourStep()
    {
        var panel = new StackPanel();
        panel.Children.Add(Heading("Which colour does the ATEM take away?"));
        panel.Children.Add(Body("The laptop sends the words over one flat colour. The ATEM makes that colour see-through, so the camera shows through it."));
        var wrap = new WrapPanel();
        foreach (var (mode, title, detail) in new[]
                 {
                     (KeyFeedMode.Blue, "Blue (recommended)", "Best for most churches: green in the words or logo stays whole. Avoid pure blue in your words."),
                     (KeyFeedMode.Green, "Green", "The usual colour. Anything green in the words or logo turns see-through."),
                     (KeyFeedMode.Black, "Black", "Only for plain white words. Dark boxes and shadows vanish too."),
                 })
        {
            var sample = SceneFor(Styles().FirstOrDefault(t => t.Id == styleId), mode);
            wrap.Children.Add(Tile(Picture(sample), title, detail, colour == mode, true, () => Choose(display, displayName, mode, styleId)));
        }
        panel.Children.Add(wrap);
        return panel;
    }

    // MARK: 3. The words

    /// <summary>The looks that can style the stream: the house looks first, then any with a lyrics lower third.</summary>
    private List<Theme> Styles() =>
    [
        .. model.Library.All<Theme>().Where(StreamRules.CanStyle)
            .OrderBy(t => t.Id == StarterPack.Covenant.ThemeId() ? 0 : t.Id == StarterPack.Anthem.ThemeId() ? 1 : t.Id == StarterPack.Broadcast.ThemeId() ? 2 : 3)
            .ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase),
    ];

    private UIElement StyleStep()
    {
        var panel = new StackPanel();
        panel.Children.Add(Heading("How should the words look on the stream?"));
        panel.Children.Add(Body("Songs go low on the screen and Bible readings at the side, in this style. You can change what goes where later, with one tap."));
        var wrap = new WrapPanel();
        foreach (var theme in Styles().Take(9))
            wrap.Children.Add(Tile(Picture(SceneFor(theme, colour)), theme.Name, theme.Id == StarterPack.Covenant.ThemeId() ? "Calm and elegant (the house look)" : theme.Id == StarterPack.Anthem.ThemeId() ? "Bold and modern (the house look)" : "",
                theme.Id == styleId, true, () => Choose(display, displayName, colour, theme.Id)));
        panel.Children.Add(wrap);
        return panel;
    }

    /// <summary>A sample lyric through a style's lower third, over the key colour: what the ATEM will be sent.</summary>
    private static RenderScene SceneFor(Theme? theme, KeyFeedMode mode)
    {
        var slide = new Slide
        {
            Id = "stream-setup-sample", Name = "Verse", ThemeSlideName = "Lyrics",
            Objects = [new SlideObject { Id = "stream-setup-sample-text", ObjectKind = SlideObjectKind.Text, Name = "Lyrics", Text = "Amazing grace how sweet the sound\nThat saved a wretch like me" }],
        };
        var design = StreamRules.Design(theme, StreamKind.Song, StreamShape.LowerThird);
        var look = theme is not null && design is not null ? theme.ScopedToSlideId(design.Id) : theme;
        if (design is not null) slide.ThemeSlideName = design.Name;
        var keyed = KeyFeeds.Apply(SlideSceneBuilder.Scene(slide, look, null), mode);
        // As the stream really draws it: over a chroma key, the words stand on a solid panel.
        return mode is KeyFeedMode.Blue or KeyFeedMode.Green ? StreamTreatments.Solidify(keyed) : keyed;
    }

    private SceneView Picture(RenderScene scene) => new() { StaticScene = scene, PlaysVideo = false, Width = 196, Height = 110, Media = model.Media };

    // MARK: 4. Done

    private UIElement DoneStep()
    {
        var panel = new StackPanel();
        panel.Children.Add(Heading("Ready"));
        var style = Styles().FirstOrDefault(t => t.Id == styleId)?.Name ?? "as designed";
        panel.Children.Add(Body($"The stream goes to {(displayName ?? "a window on this laptop, until the cable is plugged in")}, over {colour.Raw()}, with words in {style}. "
            + "Songs show at the bottom, Bible readings at the side, announcements and videos full screen, and prayer on a clean camera. "
            + "The church screens don't change."));
        panel.Children.Add(new TextBlock { Text = "ON THE ATEM (ONCE)", Style = EditorKit.Res<Style>("SectionLabel"), Margin = new Thickness(0, 4, 0, 6) });
        panel.Children.Add(new TextBlock { Text = StreamAtemSteps.For(colour, input), TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 0, 0, 14) });

        panel.Children.Add(new TextBlock { Text = "LET MXU SLIDES SWITCH THE STREAM KEYER (OPTIONAL)", Style = EditorKit.Res<Style>("SectionLabel"), Margin = new Thickness(0, 4, 0, 6) });
        var follow = new CheckBox { Content = "Put the ATEM's key on air when the stream shows something, and off when it doesn't", IsChecked = follows };
        panel.Children.Add(follow);
        panel.Children.Add(Body("It only ever switches that one key on and off. It never changes cameras. If the ATEM can't be reached, the show carries on and the light on the Stream strip goes red."));
        var atems = new ComboBox { Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        void FillAtems()
        {
            atems.Items.Clear();
            foreach (var device in model.AtemDevices)
                atems.Items.Add(new ComboBoxItem { Content = $"{device.Name} ({device.Host})", Tag = device.Id, IsSelected = device.Id == atemId });
            if (atems.SelectedItem is null && atems.Items.Count > 0) atems.SelectedIndex = 0;
        }
        FillAtems();
        atems.SelectionChanged += (_, _) => atemId = (atems.SelectedItem as ComboBoxItem)?.Tag as string;
        var address = new TextBox { Width = 140, Text = "192.168.10.240", Margin = new Thickness(8, 0, 6, 0), ToolTip = "The ATEM's network address (an ATEM Mini starts as 192.168.10.240)" };
        var add = EditorKit.Button("Add this ATEM", () =>
        {
            if (address.Text.Trim().Length == 0) return;
            atemId = model.AddAtem(address.Text);
            FillAtems();
        });
        var atemRow = new StackPanel { Orientation = Orientation.Horizontal };
        atemRow.Children.Add(atems);
        atemRow.Children.Add(address);
        atemRow.Children.Add(add);
        var inputs = new ComboBox { Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
        for (var i = 1; i <= 4; i++) inputs.Items.Add(new ComboBoxItem { Content = $"Input {i}", Tag = i, IsSelected = i == input });
        inputs.SelectionChanged += (_, _) =>
        {
            input = (inputs.SelectedItem as ComboBoxItem)?.Tag as int? ?? 2;
            Go(step);
        };
        var details = new StackPanel { Margin = new Thickness(22, 0, 0, 0), IsEnabled = follows };
        details.Children.Add(EditorKit.Row("ATEM", atemRow, labelWidth: 110));
        details.Children.Add(EditorKit.Row("Laptop is on", inputs, labelWidth: 110));
        follow.Click += (_, _) =>
        {
            follows = follow.IsChecked == true;
            details.IsEnabled = follows;
        };
        panel.Children.Add(details);
        return panel;
    }

    internal void Finish()
    {
        model.SetUpStream(display, displayName, colour, styleId);
        model.SetStreamAtem(follows && atemId is not null, atemId, input);
        DialogResult = true;
    }

    /// <summary>Raised with the wizard just before it shows (the self-test pictures each step).</summary>
    internal static event EventHandler? Opened;

    public static bool? Open(Window? owner, MainViewModel model)
    {
        var window = new StreamSetupWindow(owner, model);
        Opened?.Invoke(window, EventArgs.Empty);
        return window.ShowDialog();
    }
}

/// <summary>The ATEM's own steps for a key colour, in plain words (the same as docs/phase23/stream-output.md).</summary>
internal static class StreamAtemSteps
{
    public static string For(KeyFeedMode colour, int input) => colour == KeyFeedMode.Black
        ? $"In ATEM Software Control, open Upstream Key 1 and choose Luma. Set Fill Source and Key Source to Input {input} (the laptop). Tick Pre Multiplied Key. "
          + "Press KEY 1 ON on the ATEM's panel when words should show (or let MxU Slides do it, below)."
        : $"In ATEM Software Control, open Upstream Key 1 and choose Chroma. Set Fill Source to Input {input} (the laptop). "
          + $"Use the colour picker on a patch of plain {colour.Raw()} (or set Hue to {(colour == KeyFeedMode.Blue ? "about 240°" : "about 120°")}), then raise Key Adjustments until the {colour.Raw()} has gone and the edges of the letters are clean. "
          + "Press KEY 1 ON on the ATEM's panel when words should show (or let MxU Slides do it, below).";
}
