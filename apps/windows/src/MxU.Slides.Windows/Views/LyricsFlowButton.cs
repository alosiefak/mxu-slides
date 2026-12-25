using System.Windows;
using System.Windows.Controls;
using MxU.Slides.Core.Flowing;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views;

/// <summary>"Lyrics: …" under the slides: how songs look on the church screens, for all of them and for the open one.</summary>
public sealed class LyricsFlowButton : UserControl
{
    private readonly Button button;
    private MainViewModel? model;

    public LyricsFlowButton()
    {
        button = EditorKit.Button("Lyrics", Open, "How songs look on the church screens: slide by slide, or the whole song flowing line by line");
        button.MinHeight = 22;
        button.Padding = new Thickness(8, 2, 8, 2);
        button.FontSize = 11;
        Content = button;
        Opacity = 0.9;
        DataContextChanged += (_, _) =>
        {
            if (model is not null)
            {
                model.LyricsFlowChanged -= Draw;
                model.PropertyChanged -= OnModelChanged;
            }
            model = OperatorKit.Model(this);
            if (model is not null)
            {
                model.LyricsFlowChanged += Draw;
                model.PropertyChanged += OnModelChanged;
            }
            Draw();
        };
    }

    internal string Words => button.Content as string ?? "";

    private void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.CurrentPresentation) or nameof(MainViewModel.IsEditing)) Draw();
    }

    private static string Label(LyricsStyle style) => style switch
    {
        LyricsStyle.Column => "Scrolling",
        LyricsStyle.Space => "Floating",
        LyricsStyle.Tunnel => "Zoom",
        _ => "Slides",
    };

    private void Draw()
    {
        if (model is null) return;
        button.Content = model.SongLyricsStyle is { } own ? $"Lyrics: {Label(own)} (this song) ▾" : $"Lyrics: {Label(model.LyricsFlow.Style)} ▾";
        Visibility = model.IsEditing ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Open() => EditorKit.Open(Menu(), button);

    internal ContextMenu Menu()
    {
        var menu = new ContextMenu();
        if (model is not { } m) return menu;
        MenuItem Choice(string title, bool chosen, Action pick, bool enabled = true)
        {
            var item = EditorKit.Command(title, pick, enabled);
            item.IsChecked = chosen;
            return item;
        }
        var now = m.LyricsFlow;
        foreach (var (style, title) in new[]
                 {
                     (LyricsStyle.Slides, "Slide by slide, as designed"), (LyricsStyle.Column, "Scrolling: the song moves up line by line"),
                     (LyricsStyle.Space, "Floating: lines drift in from the distance"), (LyricsStyle.Tunnel, "Zoom: each line flies forward"),
                 })
            menu.Items.Add(Choice(title, now.Style == style, () => m.SetLyricsFlow(now with { Style = style })));
        menu.Items.Add(EditorKit.Separator());
        var size = EditorKit.Command("Size of the words", () => { });
        foreach (var (points, title) in new[] { (LyricsFlowSettings.Normal, "Normal"), (LyricsFlowSettings.Large, "Large"), (LyricsFlowSettings.ExtraLarge, "Extra large") })
            size.Items.Add(Choice(title, now.Size == points, () => m.SetLyricsFlow(now with { Size = points })));
        menu.Items.Add(size);
        var song = EditorKit.Command("Only this song", () => { }, m.CurrentIsSong);
        song.Items.Add(Choice("Same as the others", m.SongLyricsStyle is null, () => m.SetSongLyricsStyle(null)));
        foreach (var style in Enum.GetValues<LyricsStyle>()) song.Items.Add(Choice(Label(style), m.SongLyricsStyle == style, () => m.SetSongLyricsStyle(style)));
        menu.Items.Add(song);
        return menu;
    }
}
