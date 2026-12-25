using MxU.Slides.Core.Flowing;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;
using MxU.Slides.Windows.Rendering;

namespace MxU.Slides.Windows.ViewModels;

/// <summary>
/// Flowing lyrics (Phase 29, Windows only): the choice of how songs look, for all of them and for
/// one. The drawing is Core's (ShowState.LyricsFlow.cs); slides are run exactly as before.
/// </summary>
public sealed partial class MainViewModel
{
    public event Action? LyricsFlowChanged;

    public LyricsFlowSettings LyricsFlow => Settings.LyricsFlow ?? new LyricsFlowSettings();

    /// <summary>Gives the show the choices and the app's text measuring; cheap enough for every render.</summary>
    private void WireLyrics()
    {
        Show.TextHeight ??= (text, width) => TextLayout.Build(text, new SceneRect(0, 0, width, 1e6), 1).Bounds.Height;
        Show.LyricsStyleFor ??= id => Settings.LyricsFlowSongs.TryGetValue(id, out var style) ? style : null;
        Show.LyricsFlow = LyricsFlow;
    }

    public void SetLyricsFlow(LyricsFlowSettings choice)
    {
        Settings.LyricsFlow = choice;
        LyricsFlowSaved();
    }

    /// <summary>The open song's own style; null when it does what the others do.</summary>
    public LyricsStyle? SongLyricsStyle => CurrentPresentation is { } song && Settings.LyricsFlowSongs.TryGetValue(song.Id, out var style) ? style : null;

    public bool CurrentIsSong => CurrentPresentation is { } song && LyricLines.For(song, SelectedArrangement?.Id) is not null;

    public void SetSongLyricsStyle(LyricsStyle? style)
    {
        if (CurrentPresentation is not { } song) return;
        if (style is { } own) Settings.LyricsFlowSongs[song.Id] = own;
        else Settings.LyricsFlowSongs.Remove(song.Id);
        LyricsFlowSaved();
    }

    private void LyricsFlowSaved()
    {
        Settings.Save();
        WireLyrics();
        Show.LyricsChanged();
        // A song that is up changes over with a soft dissolve.
        if (Show.Live is not null) RenderOutputs(new SceneTransition(TransitionStyle.Dissolve, 0.5));
        LyricsFlowChanged?.Invoke();
    }
}
