using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;
using MxU.Slides.Core.Scripture;
using MxU.Slides.Windows.Rendering;
using MxU.Slides.Windows.ViewModels;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows.Infrastructure;

/// <summary>
/// Three faults from a live show on the church TV (December 2026), each driven the way the
/// operator's hand drove it. Pictures 180–186.
/// <list type="number">
/// <item><b>Overlays make room.</b> "Speaker" goes up from the gallery's "Add and go live"
/// button; a click on the "Celebration" tile in the Overlays bin takes Speaker down (its own
/// exit) as Celebration comes up. A LIVE bug in the corner stays up through both.</item>
/// <item><b>The Clear buttons answer.</b> Each of the six, and Clear All, is given a mouse
/// <i>press</i> (button down, never released) and must clear at once, also when the button is
/// half out of view in the scrolled column and the press scrolls it.</item>
/// <item><b>The Bible window's Show answers.</b> After each change of Design, Theme, Per slide
/// and translation, one press on Show puts the new slide on screen.</item>
/// </list>
/// A press here is the mouse-down event sent to the button itself, so the button's own mouse
/// code runs (taking the focus, scrolling into view). It is not a real mouse: nothing moves the
/// pointer, so the self-test never clicks on another program.
/// <para>
/// What this does and doesn't show: faults 2 and 3 were never reproduced on the development PC
/// (with the real mouse, each button answered the first click), so these checks guard the
/// hardening (the buttons act on the press, and say so in the log) rather than replay a known cause.
/// </para>
/// </summary>
public sealed partial class SelfTest
{
    /// <summary>The left mouse button going down on <paramref name="target"/> (and nothing more).</summary>
    private static void MouseDownOn(UIElement target) =>
        target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });

    /// <summary>The left mouse button coming up on <paramref name="target"/> (the bin's tiles act on this).</summary>
    private static void MouseUpOn(UIElement target) =>
        target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent });

    private Button ClearButtonFor(ShowFunction function) =>
        Descendants<Button>(window.LiveControls).First(b => b.DataContext is ClearButtonViewModel { Function: { } f } && f == function);

    private async Task LiveShowCheck()
    {
        model.ClearAllCommand.Execute(null);
        await Delay(400);
        var made = new List<string>();
        try
        {
            await OverlaysMakeRoom(made);
            await ClearButtonsAnswer(made);
        }
        finally
        {
            model.ClearAllCommand.Execute(null);
            model.ShowingOverlays = false;
            foreach (var id in made) model.Library.Delete<Overlay>(id);
            model.RefreshOverlays();
        }
        await BibleShowAnswers();
    }

    // MARK: 1. Overlays make room

    private async Task OverlaysMakeRoom(List<string> made)
    {
        model.ShowingOverlays = true;
        var gallery = LowerThirdGalleryWindow.Open(window, model);
        Overlay? speaker = null;
        try
        {
            await Delay(700);
            gallery.Pick(LowerThirdGallery.All.Single(t => t.Id == "gallery.speaker.covenant"));
            await Delay(300);
            // The gallery's own button, as clicked ("Add and go live").
            var goLive = Descendants<Button>(gallery).First(b => b.Content as string == "Add and go live");
            goLive.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            speaker = gallery.Model.Added;
            if (speaker is not null) made.Add(speaker.Id);
            Check("the gallery's Add and go live puts Speaker up", speaker is not null && model.IsOverlayLive(speaker.Id));
        }
        finally
        {
            gallery.Close();
        }
        if (speaker is null) return;

        // A LIVE bug (top corner) and a Celebration (the same bottom band as Speaker), added to the same pack.
        var bug = LowerThirdGallery.Instantiate(LowerThirdGallery.All.Single(t => t.Id == "gallery.live.covenant"));
        var celebration = LowerThirdGallery.Instantiate(LowerThirdGallery.All.Single(t => t.Id == "gallery.celebration.covenant"));
        foreach (var overlay in new[] { bug, celebration })
        {
            model.SaveOverlayNow(overlay);
            made.Add(overlay.Id);
        }
        model.SelectedOverlayPack = OverlayLibrary.PackOf(celebration);
        model.RefreshOverlays();
        await Delay(1500);

        Border? TileOf(Overlay overlay) => Descendants<Border>(window)
            .FirstOrDefault(b => b.Cursor == Cursors.Hand && b.DataContext is OverlayTileViewModel tile && tile.Overlay.Id == overlay.Id);

        if (TileOf(bug) is not { } bugTile || TileOf(celebration) is not { } celebrationTile)
        {
            Check("the Overlays bin shows the new overlays' tiles", false);
            return;
        }
        MouseUpOn(bugTile);
        Check("a LIVE bug in the corner goes up beside the name (different parts of the screen)",
            model.IsOverlayLive(bug.Id) && model.IsOverlayLive(speaker.Id) && !model.Show.IsLeaving(speaker.Id));
        await Delay(1300);
        await Snapshot("180-live-speaker-and-bug", model.ProgramScene());

        MouseUpOn(celebrationTile);
        Check("clicking the Celebration tile takes Speaker down with its own exit (they share the bottom of the screen)",
            model.IsOverlayLive(celebration.Id) && !model.Show.IsLeaving(celebration.Id) && model.Show.IsLeaving(speaker.Id));
        Check("…and leaves the LIVE bug up", model.IsOverlayLive(bug.Id) && !model.Show.IsLeaving(bug.Id));
        var stillUp = await Until(() => model.IsOverlayLive(speaker.Id), up => !up, 5000);
        Check("Speaker is gone once its exit finishes", !stillUp);
        await Delay(900);
        var seen = VisibleAudienceText();
        Check("only Celebration's words and the bug are on screen, nothing showing through",
            !seen.Contains("Lead Pastor", StringComparison.Ordinal) && seen.Contains("LIVE", StringComparison.OrdinalIgnoreCase)
            && celebration.Objects.Where(o => o.ObjectKind == SlideObjectKind.Text && o.Text.Trim().Length > 3).Any(o => seen.Contains(o.Text, StringComparison.Ordinal)));
        await Snapshot("181-live-celebration-took-speakers-place", model.ProgramScene());
        Check("the bin marks what's up", model.Overlays.Where(t => t.IsLive).Select(t => t.Overlay.Id).Order().SequenceEqual(new[] { bug.Id, celebration.Id }.Order()));

        // Clicking the tile of the one that's up still just takes it down.
        MouseUpOn(celebrationTile);
        Check("clicking a live overlay's tile still takes only that one down", model.Show.IsLeaving(celebration.Id) && !model.Show.IsLeaving(bug.Id));
        await Until(() => model.IsOverlayLive(celebration.Id), up => !up, 5000);
    }

    // MARK: 2. The Clear buttons

    private async Task ClearButtonsAnswer(List<string> made)
    {
        var buttons = Descendants<Button>(window.LiveControls).Where(b => b.DataContext is ClearButtonViewModel).ToList();
        Check($"all six Clear buttons, and Clear All, act on the press ({buttons.Count} function buttons)",
            buttons.Count(b => b.DataContext is ClearButtonViewModel { Function: not null }) == 6
            && buttons.All(b => b.ClickMode == ClickMode.Press && b.IsEnabled && b.Command?.CanExecute(b.CommandParameter) == true)
            && window.LiveControls.ClearAllButton is { ClickMode: ClickMode.Press, IsEnabled: true });

        var overlay = model.Library.All<Overlay>().FirstOrDefault(o => made.Contains(o.Id) && o.Name.Contains("Speaker", StringComparison.Ordinal))
            ?? model.Library.All<Overlay>().First();
        var song = model.Library.Get<Presentation>(StarterContent.SampleSongId)!;
        void Slide() => model.Show.Fire(SlideSceneBuilder.ArrangedSlides(song, song.DefaultArrangementId)[1], song, model.ThemeFor(song.Slides[0], song));

        // Overlays F4: the button from the report. With an exit, "cleared" is "leaving at once".
        model.SetOverlayLive(overlay, up: true);
        await Delay(1200);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        MouseDownOn(ClearButtonFor(ShowFunction.Overlays));
        report.AppendLine($"      the press on Overlays F4 took {clock.Elapsed.TotalMilliseconds:0} ms");
        Check("a press on Overlays F4 takes the overlay down at once (its exit starts)",
            model.Show.LiveOverlays.All(o => model.Show.IsLeaving(o.Id)));
        var cleared = await Until(() => model.Show.LiveOverlays.Count, count => count == 0, 5000);
        Check("…and it is gone when the exit ends", cleared == 0);

        // Slides F2 (an animated lyric slide plays its Out, or goes at once).
        Slide();
        model.RenderOutputs(SceneTransition.Cut);
        MouseDownOn(ClearButtonFor(ShowFunction.Slides));
        Check("a press on Slides F2 clears the slide (or starts its exit)", model.Show.Live is null || model.Show.HasPendingExits);
        await Until(() => model.Show.Live, live => live is null, 5000);

        // Media F3.
        if (model.Library.All<MediaItem>().FirstOrDefault(m => m.MediaKind == MediaKind.Image) is { } picture)
        {
            model.FireMedia(picture);
            var up = model.HasContent(ShowFunction.Media);
            MouseDownOn(ClearButtonFor(ShowFunction.Media));
            Check("a press on Media F3 clears the media", up && !model.HasContent(ShowFunction.Media));
        }
        else Skip("a press on Media F3 clears the media", "no picture in the library");

        // Alerts F6.
        model.AlertText = "Press check";
        model.AlertOnAudience = true;
        model.ShowAlertCommand.Execute(null);
        var alertUp = model.Show.HasAlert;
        MouseDownOn(ClearButtonFor(ShowFunction.Alerts));
        Check("a press on Alerts F6 clears the message (or starts its exit)", alertUp && (!model.Show.HasAlert || model.Show.HasPendingExits));
        await Until(() => model.Show.HasAlert, has => !has, 5000);

        // Music F5 and Inputs: nothing of theirs is up here, so the press must simply arrive and do no harm.
        Slide();
        model.RenderOutputs(SceneTransition.Cut);
        MouseDownOn(ClearButtonFor(ShowFunction.Audio));
        MouseDownOn(ClearButtonFor(ShowFunction.Inputs));
        Check("presses on Music F5 and Inputs leave the slide alone", model.Show.Live is not null && !model.Show.HasPendingExits);

        // Clear All F1.
        model.SetOverlayLive(overlay, up: true);
        MouseDownOn(window.LiveControls.ClearAllButton);
        Check("a press on Clear All empties the screen", model.Show.Live is null && model.Show.LiveOverlays.Count == 0);

        // The laptop case: the window is short, the right-hand column scrolls, and the buttons sit
        // on the fold. A press on a half-hidden button scrolls it into view; it must still clear.
        var state = window.WindowState;
        var (width, height) = (window.Width, window.Height);
        try
        {
            window.WindowState = WindowState.Normal;
            window.Width = 1366;
            window.Height = 728;
            await Delay(700);
            var button = ClearButtonFor(ShowFunction.Overlays);
            var column = Ancestors(button).OfType<ScrollViewer>().FirstOrDefault(s => s.ScrollableHeight > 0);
            if (column?.Content is Visual content)
            {
                var top = button.TransformToAncestor(content).Transform(new Point(0, 0)).Y;
                column.ScrollToVerticalOffset(Math.Max(0, top + 8 - column.ViewportHeight)); // 8 px of it showing
                await Delay(400);
                var before = column.VerticalOffset;
                model.SetOverlayLive(overlay, up: true);
                await Delay(1200);
                Save(window, "182-live-clear-buttons-on-the-fold");
                MouseDownOn(button);
                await Delay(300);
                Check($"a press on a half-hidden Overlays F4 still clears (the column scrolled {column.VerticalOffset - before:0} px to show it)",
                    model.Show.LiveOverlays.All(o => model.Show.IsLeaving(o.Id)) && column.VerticalOffset > before);
                await Until(() => model.Show.LiveOverlays.Count, count => count == 0, 5000);
                Save(window, "183-live-clear-buttons-after-the-press");
            }
            else Skip("a press on a half-hidden Overlays F4 still clears", "the right-hand column doesn't scroll at this size");
        }
        finally
        {
            window.Width = width;
            window.Height = height;
            window.WindowState = state;
        }
    }

    private static IEnumerable<DependencyObject> Ancestors(DependencyObject from)
    {
        for (var at = VisualTreeHelper.GetParent(from); at is not null; at = VisualTreeHelper.GetParent(at)) yield return at;
    }

    // MARK: 3. The Bible window's Show

    private async Task BibleShowAnswers()
    {
        var bible = model.Scripture;
        var themeBefore = bible.Theme?.Id;
        BibleWindow? panel = null;
        try
        {
            panel = BibleWindow.Open(window, model);
            await Until(() => BibleCatalog.BuiltIn.Loaded("kjv"), b => b is not null, 10000);
            bible.Translation = BibleCatalog.BuiltIn.Find("kjv")!;
            bible.Compare = null;
            bible.Layout = ScriptureLayout.FullScreen;
            bible.VersesPerSlide = 0;
            await Type(panel, "John 3:16-17");
            // By name: the spotter card above holds other "Show…" buttons (Follow the sermon's "Show it").
            var show = Descendants<Button>(panel).First(b => b.Name == "BibleShow");
            Check("the Bible window's Show, Clear and ◀ ▶ act on the press",
                Descendants<Button>(panel).Count(b => b.ClickMode == ClickMode.Press) >= 4 && show.ClickMode == ClickMode.Press);

            var slowestShow = 0.0;
            // One press on Show, once the preview has rebuilt, as the operator did. True when the new slides went up.
            async Task<bool> PressShow()
            {
                await bible.Ready;
                await Delay(250);
                var before = bible.LivePresentation;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                MouseDownOn(show);
                // How long the press kept the UI thread (the slide is fired and drawn inside it).
                slowestShow = Math.Max(slowestShow, clock.Elapsed.TotalMilliseconds);
                await Until(() => bible.LivePresentation, deck => !ReferenceEquals(deck, before), 3000);
                return !ReferenceEquals(bible.LivePresentation, before) && bible.IsLive
                    && ReferenceEquals(model.Show.Live?.Presentation, bible.Preview);
            }

            Check("Show puts the passage on screen", await PressShow() && AudienceText().Contains("For God so loved", StringComparison.Ordinal));

            // Where the verse sits tells the designs apart: the lower third's is in the bottom of the
            // screen, the side third's in the right-hand third.
            SceneRect Verse() => model.Show.Scene().AllItems
                .Where(i => i.Content is ItemContent.Text t && t.Styled.String.Contains("For God so loved", StringComparison.Ordinal))
                .Select(i => i.Frame).FirstOrDefault();
            var full = Verse();

            foreach (var (layout, picture) in new[] { (ScriptureLayout.LowerThird, "184-live-bible-lower-third-first-press"), (ScriptureLayout.SideThird, "185-live-bible-side-third-first-press"), (ScriptureLayout.FullScreen, "") })
            {
                // The Design button itself, as clicked.
                Descendants<ToggleButton>(panel).First(b => b.Tag is ScriptureLayout l && l == layout).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                var went = await PressShow();
                var verse = Verse();
                var placed = layout switch
                {
                    ScriptureLayout.LowerThird => verse.Y > 540,
                    ScriptureLayout.SideThird => verse.X > 960,
                    _ => verse == full,
                };
                Check($"after Design → {layout}, the first press on Show shows it (verse box at {verse.X:0},{verse.Y:0}, {verse.Width:0}×{verse.Height:0})", went && placed);
                if (picture.Length > 0)
                {
                    await Delay(1200);
                    await Snapshot(picture, model.Show.Scene());
                }
            }

            var other = bible.Themes.FirstOrDefault(t => t.Id != bible.Theme?.Id);
            if (other is not null)
            {
                bible.ChooseTheme(other.Id);
                Check($"after Theme → {other.Name}, the first press on Show shows it", await PressShow() && model.Show.Live?.Theme?.Id == other.Id);
            }

            bible.VersesPerSlide = 1;
            Check("after Per slide → 1 verse, the first press on Show shows it",
                await PressShow() && bible.Preview is { Slides.Count: 2 } && !AudienceText().Contains("For God sent not", StringComparison.Ordinal));

            bible.Translation = BibleCatalog.BuiltIn.Find("web")!;
            await Until(() => bible.Preview?.Name.Contains("WEB", StringComparison.Ordinal) == true, ok => ok, 10000);
            Check("after the translation → WEB, the first press on Show shows it",
                await PressShow() && model.Show.Live?.Presentation?.Name.Contains("WEB", StringComparison.Ordinal) == true);
            report.AppendLine($"      the slowest press on Show took {slowestShow:0} ms to put its slide up");
            await Delay(600);
            Save(panel, "186-live-bible-window");
        }
        finally
        {
            panel?.Close();
            model.ClearAllCommand.Execute(null);
            bible.Translation = BibleCatalog.BuiltIn.Find("kjv")!;
            bible.Layout = ScriptureLayout.FullScreen;
            bible.VersesPerSlide = 0;
            if (themeBefore is not null) bible.ChooseTheme(themeBefore);
        }
    }
}
