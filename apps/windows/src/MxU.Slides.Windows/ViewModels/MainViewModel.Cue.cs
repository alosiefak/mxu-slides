using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;

namespace MxU.Slides.Windows.ViewModels;

/// <summary>
/// Preview first (Windows only; the Mac has no such step). Normally one click on a slide or a
/// media tile puts it on the screens. With <see cref="PreviewFirst"/> on, the click only
/// <b>cues</b> it: it appears in the "Next up" box under the live preview, on the laptop alone
/// and without sound, so the operator can check it. <b>Take</b> (the button, Space, Enter, the
/// right arrow, or a second click on the same tile) then shows it exactly as a plain click would
/// have. Nothing about a cue is saved or sent anywhere: it lives only in this window.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>
    /// What is waiting to be shown. A media cue has a <see cref="MediaId"/>; a slide cue has the
    /// presentation, the arrangement, the place in it and the service row it was clicked in, which
    /// is everything <c>Fire</c> needs later, even if another song has been opened since.
    /// </summary>
    public sealed record ShowCue(string Title, string Detail, AnimatedScene Scene, string? MediaId = null,
        string? PresentationId = null, string? ArrangementId = null, int Occurrence = 0, string? ItemId = null, string? SlideId = null)
    {
        public bool IsMedia => MediaId is not null;
    }

    /// <summary>The slide or media waiting for Take, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCue))]
    public partial ShowCue? Cued { get; set; }

    public bool HasCue => Cued is not null;

    /// <summary>The setting: a click cues instead of showing (kept in this PC's settings).</summary>
    public bool PreviewFirst
    {
        get => Settings.PreviewFirst;
        set
        {
            if (Settings.PreviewFirst == value) return;
            Settings.PreviewFirst = value;
            Settings.Save();
            if (!value) Cued = null;
            OnPropertyChanged();
        }
    }

    /// <summary>True when a click on a tile should cue it rather than show it.</summary>
    private bool CuesClicks => PreviewFirst && !IsEditing;

    partial void OnCuedChanged(ShowCue? value) => MarkCuedTiles();

    /// <summary>Cues a slide, or takes it if it is the one already cued (a second click).</summary>
    private void CueSlide(SlideTileViewModel tile, Presentation presentation, string? arrangementId, string? itemId)
    {
        if (Cued is { IsMedia: false } cue && cue.PresentationId == presentation.Id && cue.ArrangementId == arrangementId
            && cue.Occurrence == tile.Index && cue.ItemId == itemId)
        {
            TakeCue();
            return;
        }
        var count = SlideSceneBuilder.ArrangedSlides(presentation, arrangementId).Count;
        var group = GroupNames.For(tile.Slide, presentation);
        Cued = new ShowCue(presentation.Name, $"{group ?? "Slide"} · {tile.Index + 1} of {count}", AnimatedScene.From(tile.Scene),
            PresentationId: presentation.Id, ArrangementId: arrangementId, Occurrence: tile.Index, ItemId: itemId, SlideId: tile.Slide.Id);
    }

    /// <summary>
    /// Cues a picture or a video, or takes it if it is the one already cued. From a service row
    /// (<paramref name="rowId"/>), Take fires it as that row, with the row's preset and auto-advance.
    /// </summary>
    private void CueMedia(MediaItem item, string? rowId = null)
    {
        if (Cued is { } cue && cue.MediaId == item.Id && cue.ItemId == rowId)
        {
            TakeCue();
            return;
        }
        Cued = new ShowCue(item.Name, CueDetail(item), CueScene(item), MediaId: item.Id, ItemId: rowId);
    }

    /// <summary>"Video · 2:35 · plays once", "Video · 0:30 · loops" or "Image": what Take will do.</summary>
    public static string CueDetail(MediaItem item)
    {
        if (item.MediaKind != MediaKind.Video) return "Image";
        var length = item.DurationSeconds is > 0 and var seconds ? $" · {(int)(seconds / 60)}:{(int)(seconds % 60):00}" : "";
        return $"Video{length} · {(item.Loops == true ? "loops" : "plays once")}";
    }

    /// <summary>
    /// The item full screen in its effects and look, for the Next-up box. The blend is left out
    /// (there is nothing under it there), and a video loops so it can be watched more than once.
    /// </summary>
    private AnimatedScene CueScene(MediaItem item)
    {
        var scene = new RenderScene(SceneSize.Hd);
        scene.AddItem(new RenderItem
        {
            Id = CueItemId, Frame = new SceneRect(SceneSize.Hd), Content = new ItemContent.Media(item.Id, SceneMediaScaleMode.Fill), Loops = true,
        }, item.MediaKind == MediaKind.Video ? LayerKind.Videos : LayerKind.StillGraphics);
        return Core.Media.MediaDressing.Dress(AnimatedScene.From(scene),
            _ => new Core.Media.MediaDress(item.Effects, MediaLooks.For(item) with { Blend = Core.Library.MediaLookBlend.Normal }));
    }

    /// <summary>The Next-up box's players are apart from the live ones (SceneView's "scope:item:media" key).</summary>
    public const string CueScope = "cue";
    public const string CueItemId = "cued";

    /// <summary>
    /// Shows what is cued, exactly as a plain click would have. False when nothing was cued, so
    /// Next can go on to its ordinary step.
    /// </summary>
    public bool TakeCue()
    {
        if (Cued is not { } cue) return false;
        Cued = null;
        if (cue.MediaId is { } mediaId)
        {
            if (Library.Get<MediaItem>(mediaId) is not { } item) Problem = $"“{cue.Title}” is no longer in the library.";
            else if (cue.ItemId is { } rowId && ServiceItems.FirstOrDefault(r => r.Item.Id == rowId) is { } row) FireMediaRow(row.Item, item);
            else FireMedia(item);
            return true;
        }
        if (cue.PresentationId is not { } presentationId || Library.Get<Presentation>(presentationId) is not { } presentation)
        {
            Problem = $"“{cue.Title}” is no longer in the library.";
            return true;
        }
        // The song may have been edited since the click: the slide is found again by its id.
        var arranged = SlideSceneBuilder.ArrangedSlides(presentation, cue.ArrangementId);
        var index = cue.Occurrence < arranged.Count && arranged[cue.Occurrence].Id == cue.SlideId
            ? cue.Occurrence
            : arranged.FindIndex(slide => slide.Id == cue.SlideId);
        if (index < 0) Problem = $"That slide is no longer in “{presentation.Name}”.";
        else Fire(presentation, cue.ArrangementId, index, cue.ItemId);
        return true;
    }

    [RelayCommand]
    private void Take() => TakeCue();

    [RelayCommand]
    private void CancelCue() => Cued = null;

    /// <summary>Outlines the cued tile in the slide grid, the continuous view and the media bin.</summary>
    private void MarkCuedTiles()
    {
        var cue = Cued;
        foreach (var tile in Slides)
            tile.IsCued = cue is { IsMedia: false } && CurrentPresentation?.Id == cue.PresentationId
                && SelectedArrangement?.Id == cue.ArrangementId && tile.Index == cue.Occurrence && CurrentContextItemId == cue.ItemId;
        foreach (var tile in MediaItems) tile.IsCued = cue?.MediaId == tile.Item.Id;
        foreach (var card in ContinuousCards) MarkCuedCard(card);
    }

    /// <summary>The continuous view's tiles are its own (not <see cref="Slides"/>), and are rebuilt with their card.</summary>
    private void MarkCuedCard(ContinuousCardViewModel card)
    {
        var here = Cued is { IsMedia: false } cue && card.Presentation?.Id == cue.PresentationId
            && card.ArrangementId == cue.ArrangementId && card.ItemId == cue.ItemId ? cue : null;
        foreach (var tile in card.Tiles) tile.IsCued = here is not null && tile.Index == here.Occurrence;
    }
}
