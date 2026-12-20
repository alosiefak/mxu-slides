using MxU.Slides.Core.Model;
using MxU.Slides.Windows.ViewModels;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows.Infrastructure;

// Preview first (MainViewModel.Cue.cs, HOW-IT-WORKS section 74): with the switch on, a click on a
// slide or a media tile only cues it in the Next-up box; Take, Next or a second click shows it.
// Pictures 12-cue-….
public sealed partial class SelfTest
{
    private async Task CueCheck()
    {
        var box = Descendant<CuePanel>(window);
        Check($"the Next-up box is under the live preview, with Preview first off to begin with (box {(box is null ? "missing" : "there")}, ticked {box?.Toggle.IsChecked}, setting {model.PreviewFirst}, waiting {model.HasCue})",
            box is not null && box.Toggle.IsChecked == false && !model.PreviewFirst && !model.HasCue);
        if (box is null) return;
        try
        {
            model.ClearAllCommand.Execute(null);
            model.SelectedServiceItem = model.ServiceItems.FirstOrDefault(r => r.Name == "Amazing Grace");
            await Delay(300);
            if (model.Slides.Count < 4)
            {
                Check("Amazing Grace is open for the preview-first checks", false);
                return;
            }
            box.BringIntoView();
            model.PreviewFirst = true;

            // A slide: clicked, it waits; the screens stay as they were.
            var second = model.Slides[1];
            await Step("12-cue-1-slide-waiting", () => model.SlideClickedCommand.Execute(second), settle: 700);
            Check("with Preview first on, a clicked slide is not shown", model.Show.Live is null && AudienceText().Length == 0);
            Check($"…it waits in Next up (“{model.Cued?.Title}”, {model.Cued?.Detail}), with its tile outlined",
                model.Cued is { IsMedia: false, Title: "Amazing Grace" } && second.IsCued && box.Picture.Scene is not null && box.Picture.Scene.AllItems.Any());
            var third = model.Slides[2];
            model.SlideClickedCommand.Execute(third);
            Check("clicking another slide swaps what waits, and still shows nothing", third.IsCued && !second.IsCued && model.Show.Live is null);
            model.CancelCueCommand.Execute(null);
            Check("Cancel empties Next up without showing anything", !model.HasCue && !third.IsCued && model.Show.Live is null);

            // Take, three ways: Next (Space, Enter, the arrow), the button, a second click.
            model.SlideClickedCommand.Execute(third);
            await Step("12-cue-2-slide-taken", () => model.NextCommand.Execute(null), settle: 900);
            Check("Next takes the waiting slide to the screens", !model.HasCue && model.Live?.Occurrence == third.Index && AudienceText().Length > 0);
            model.NextCommand.Execute(null);
            await Delay(400);
            // (To the next slide, or to this slide's next build if its theme has builds.)
            Check($"with nothing waiting, Next moves on as it always did ({model.LiveDetail})",
                model.Live?.Occurrence == third.Index + 1 || model.Show.SlideAnimationStep is { Consumed: > 0 });
            model.SlideClickedCommand.Execute(second);
            box.TakeButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Delay(400);
            Check("the Take button shows it", !model.HasCue && model.Live?.Occurrence == second.Index);
            model.SlideClickedCommand.Execute(third);
            model.SlideClickedCommand.Execute(third);
            await Delay(400);
            Check("a second click on the waiting slide shows it", !model.HasCue && model.Live?.Occurrence == third.Index);

            // A video: it plays in Next up, silently, and reaches no screen until Take.
            model.ClearAllCommand.Execute(null);
            if (model.MediaItems.FirstOrDefault(m => m.IsVideo) is { } video)
            {
                await Step("12-cue-3-video-waiting", () => model.MediaClickedCommand.Execute(video), settle: 2200);
                var key = $"{MainViewModel.CueScope}:{MainViewModel.CueItemId}:{video.Item.Id}";
                Check($"a clicked video waits too ({model.Cued?.Detail}): nothing on the screens",
                    model.Cued?.MediaId == video.Item.Id && video.IsCued && !video.IsLive && model.Show.LiveMedia.Count == 0);
                Check("…it plays in Next up", model.Media.Transport(key) is { Playing: true });
                Check("…without a sound (muted, and not through the app's sound engine)", model.Media.IsSilent(key));
                await Step("12-cue-4-video-taken", () => model.TakeCommand.Execute(null), settle: 1200);
                Check("Take puts the video on the screens", !model.HasCue && video.IsLive && model.Show.LiveMedia.Values.Any(m => m.MediaId == video.Item.Id));
                await Delay(600);
                Check("…and the Next-up player has gone", model.Media.Transport(key) is null);
            }
            else Skip("a clicked video waits in Next up", "the library has no video");

            // The continuous view (all that Volunteer Mode shows): its slide tiles and a video row's card wait too.
            model.ClearAllCommand.Execute(null);
            var clip = model.MediaItems.FirstOrDefault(m => m.IsVideo);
            if (clip is not null) model.AddMediaToService(clip.Item);
            model.ShowsContinuous = true;
            await Until(() => model.ContinuousCards.Count, n => n > 0, 8000);
            var songCard = model.ContinuousCards.FirstOrDefault(c => c.IsSlides && c.Presentation?.Name == "Amazing Grace");
            await Until(() => songCard?.Tiles.Count() ?? 0, n => n > 2, 5000);
            if (songCard is not null && songCard.Tiles.Count() > 2)
            {
                var (first, other) = (songCard.Tiles.ElementAt(1), songCard.Tiles.ElementAt(2));
                model.FireContinuous(songCard, first);
                model.FireContinuous(songCard, other);
                await Step("12-cue-5-continuous", () => { }, settle: 500);
                Check("in the continuous view a clicked slide waits, and only the last one clicked is outlined",
                    model.Cued?.SlideId == other.Slide.Id && other.IsCued && !first.IsCued && model.Show.Live is null);
                model.CancelCueCommand.Execute(null);
                Check("…and Cancel takes its outline off", !other.IsCued);
            }
            else Check("the continuous view has Amazing Grace's slides", false);
            var rowCard = clip is null ? null : model.ContinuousCards.FirstOrDefault(c => c.Card.Item is { ItemKind: ServiceItemKind.Media } item && item.RefId == clip.Item.Id);
            if (clip is not null && rowCard is not null)
            {
                model.FireContinuousRow(rowCard);
                Check("a video row's card waits too, remembering its row",
                    model.Cued?.MediaId == clip.Item.Id && model.Cued.ItemId == rowCard.ItemId && model.Show.LiveMedia.Count == 0);
                model.NextCommand.Execute(null);
                await Delay(600);
                Check("Take fires it as that row", !model.HasCue && model.Live?.ItemId == rowCard.ItemId && model.Show.LiveMedia.Values.Any(m => m.MediaId == clip.Item.Id));
            }
            else Skip("a video row's card waits in Next up", "no video row in the service");
            model.ShowsContinuous = false;
            if (clip is not null && model.ServiceItems.FirstOrDefault(r => r.Item.ItemKind == ServiceItemKind.Media && r.Item.RefId == clip.Item.Id) is { } added)
                model.RemoveServiceItemCommand.Execute(added);

            // Edit mode and the switch.
            model.ClearAllCommand.Execute(null);
            model.SlideClickedCommand.Execute(second);
            model.IsEditing = true;
            Check("going into Edit empties Next up", !model.HasCue);
            model.IsEditing = false;
            model.SlideClickedCommand.Execute(second);
            model.PreviewFirst = false;
            Check("switching Preview first off empties Next up", !model.HasCue && model.Show.Live is null);
            model.SlideClickedCommand.Execute(second);
            await Delay(400);
            Check("…and a click shows a slide straight away again", model.Live?.Occurrence == second.Index && model.Show.Live is not null);
        }
        catch (Exception ex)
        {
            failures++;
            report.AppendLine($"FAIL  the preview-first checks crashed: {ex}");
        }
        finally
        {
            model.IsEditing = false;
            model.PreviewFirst = false;
            model.ShowsContinuous = false;
            model.ClearAllCommand.Execute(null);
        }
    }
}
