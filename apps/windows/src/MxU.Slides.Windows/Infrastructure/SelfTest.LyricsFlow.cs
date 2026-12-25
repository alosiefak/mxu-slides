using MxU.Slides.Core.Flowing;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows.Infrastructure;

// Flowing lyrics (Core/Flowing, MainViewModel.LyricsFlow.cs) on a stand-in screen. Pictures 15-lyrics-….
public sealed partial class SelfTest
{
    private async Task LyricsFlowCheck()
    {
        if (model.Outputs is not { } outputs) return;
        var config = outputs.Config;
        var sink = new CountingSink();
        var factory = outputs.DeviceSinkFactory;
        outputs.DeviceSinkFactory = device => device == "ndi:MxU lyrics test" ? sink : factory?.Invoke(device);
        var screen = config.AddScreen("Lyrics test: TV", 1280, 720)!;
        Slide Lyric(int n, string section, string text) => new()
        {
            Id = $"selftest-flow-{n}", Name = "", SectionId = section, ThemeSlideName = "Lyrics",
            Objects = [new SlideObject { Id = $"selftest-flow-{n}-lyrics", ObjectKind = SlideObjectKind.Text, Name = "Lyrics", Text = text }],
        };
        var song = new Presentation
        {
            Id = "selftest-flow", Name = "Amazing Grace (flowing)", PresentationKind = PresentationKind.Song,
            ThemeId = model.Library.All<Theme>().FirstOrDefault(t => t.Name == "Arena")?.Id ?? "",
            Sections = [new() { Id = "f1", Name = "Verse 1" }, new() { Id = "f2", Name = "Verse 2" }],
            Slides =
            [
                Lyric(1, "f1", "Amazing grace! How sweet the sound"), Lyric(2, "f1", "That saved a wretch like me!"),
                Lyric(3, "f1", "I once was lost, but now am found;\nWas blind, but now I see."),
                Lyric(4, "f2", "'Twas grace that taught my heart to fear"), Lyric(5, "f2", "And grace my fears relieved"),
                Lyric(6, "f2", "How precious did that grace appear\nThe hour I first believed"),
            ],
        };
        string Lit() => outputsLit(model.Show);
        static string outputsLit(ShowState show) => string.Join("|", Core.Animation.AnimationEvaluator.Resolve(show.AnimatedScene(), ShowState.HostClock())[LayerKind.Slide].Items
            .Where(i => i.Item.Render.Opacity > 0.9).Select(i => i.Item.Render.Content is ItemContent.Text t ? t.Styled.String : ""));
        MediaItem[] borrowed = [];
        try
        {
            config.AssignDevice(screen.Id, "ndi:MxU lyrics test", "Lyrics test");
            outputs.Apply();
            model.ClearAllCommand.Execute(null);
            model.SetLyricsFlow(new LyricsFlowSettings());
            model.Library.Save(song);
            var (worship, camera) = await LooksBackdrops();
            borrowed = [worship, camera];
            model.FireMedia(worship);
            FireSlide(song, 2);
            await Delay(900);
            await KeyFeedFrame(outputs, screen.Id, sink, "15-lyrics-0-slides");

            foreach (var style in new[] { LyricsStyle.Column, LyricsStyle.Space, LyricsStyle.Tunnel })
            {
                model.SetLyricsFlow(new LyricsFlowSettings(style));
                FireSlide(song, 1);
                await Delay(1300);
                await KeyFeedFrame(outputs, screen.Id, sink, $"15-lyrics-{style}-1");
                FireSlide(song, 2);
                await Delay(130);
                await KeyFeedFrame(outputs, screen.Id, sink, $"15-lyrics-{style}-2-moving");
                await Delay(1200);
                await KeyFeedFrame(outputs, screen.Id, sink, $"15-lyrics-{style}-3");
                Check($"{style}: the live words are the lit ones ({Lit().ReplaceLineEndings(" / ")})", Lit().StartsWith("I once was lost", StringComparison.Ordinal));
            }

            // Smooth: the screen goes on drawing while a song is run quickly.
            using (var watcher = new FreezeWatcher(window.Dispatcher))
            {
                var frames = sink.Frames;
                var from = ShowState.HostClock();
                for (var i = 0; i < 8; i++)
                {
                    FireSlide(song, i % 6);
                    await Delay(700);
                }
                var rate = (sink.Frames - frames) / (ShowState.HostClock() - from);
                Check($"it stays smooth ({rate:0} pictures a second; {watcher.Summary})", rate > 20 && watcher.Longest < 250);
            }

            // Next goes line by line as before, and the button under the slides says and changes the style.
            FireSlide(song, 0);
            await Delay(300);
            model.NextCommand.Execute(null);
            await Delay(1100);
            Check($"Next moves to the next line ({Lit()})", Lit().StartsWith("That saved", StringComparison.Ordinal));
            var pick = (window as MainWindow)?.LyricsFlowPick;
            Check($"the button says the style ({pick?.Words})", pick?.Words.Contains("Zoom") == true && pick.Menu().Items.Count >= 6);
            Save(window, "15-lyrics-app");
            model.SetLyricsFlow(new LyricsFlowSettings());
            await Delay(900);
            Check("back to slides, the slide is as it was designed", model.Show.AnimatedScene()[LayerKind.Slide].Items.All(i => i.Glide is null));
        }
        catch (Exception ex)
        {
            failures++;
            report.AppendLine($"FAIL  the flowing lyrics checks crashed: {ex}");
        }
        finally
        {
            model.Settings.LyricsFlow = null;
            model.Settings.Save();
            model.ClearAllCommand.Execute(null);
            model.Library.Delete<Presentation>(song.Id);
            // Put the borrowed pictures away: a later check imports a file with the same name.
            foreach (var item in borrowed) model.Library.Delete<MediaItem>(item.Id);
            model.RefreshMedia();
            config.RemoveScreen(screen.Id);
            outputs.Apply();
            outputs.DeviceSinkFactory = factory;
        }
    }
}
