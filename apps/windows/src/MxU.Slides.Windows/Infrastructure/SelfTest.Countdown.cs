using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using MxU.Slides.Core.Countdown;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;
using MxU.Slides.Windows.ViewModels;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows.Infrastructure;

// The midnight countdown (MainViewModel.Countdown.cs): a real film on a stand-in screen, against a
// pretend clock set to 31 December 2026. Give the real film's path in MXU_SLIDES_TEST_COUNTDOWN
// (it reaches zero at 5:00); without it a short made-up one is used. Pictures 13-midnight-….
public sealed partial class SelfTest
{
    private async Task<string?> CountdownTestFilm(string folder, int seconds)
    {
        using var limit = new CancellationTokenSource(TestVideoTimeLimit);
        try
        {
            var image = await Limited(global::Windows.Storage.StorageFile.GetFileFromPathAsync(LogoPicture(folder, "page.png", onWhite: true)), limit.Token);
            var composition = new global::Windows.Media.Editing.MediaComposition();
            composition.Clips.Add(await Limited(global::Windows.Media.Editing.MediaClip.CreateFromImageFileAsync(image, TimeSpan.FromSeconds(seconds)), limit.Token));
            var place = await Limited(global::Windows.Storage.StorageFolder.GetFolderFromPathAsync(folder), limit.Token);
            var target = await Limited(place.CreateFileAsync("Midnight.mp4", global::Windows.Storage.CreationCollisionOption.ReplaceExisting), limit.Token);
            var profile = global::Windows.Media.MediaProperties.MediaEncodingProfile.CreateMp4(global::Windows.Media.MediaProperties.VideoEncodingQuality.HD720p);
            var result = await Limited(composition.RenderToFileAsync(target, global::Windows.Media.Editing.MediaTrimmingPreference.Fast, profile), limit.Token);
            return result == global::Windows.Media.Transcoding.TranscodeFailureReason.None ? target.Path : null;
        }
        catch (Exception ex)
        {
            report.AppendLine($"NOTE  couldn't make a countdown film: {ex.Message}");
            return null;
        }
    }

    private async Task CountdownCheck()
    {
        if (model.Outputs is not { } outputs) return;
        var given = Environment.GetEnvironmentVariable("MXU_SLIDES_TEST_COUNTDOWN");
        var real = given is { Length: > 0 } && File.Exists(given);
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"MxU Slides midnight test {Guid.NewGuid():N}")).FullName;
        var path = real ? given : await CountdownTestFilm(folder, 32);
        if (path is null)
        {
            Skip("the midnight countdown", "Windows couldn't make a test film on this PC");
            return;
        }
        var zeroAt = real ? 300.0 : 20;
        var config = outputs.Config;
        var sink = new CountingSink();
        var factory = outputs.DeviceSinkFactory;
        outputs.DeviceSinkFactory = device => device == "ndi:MxU midnight test" ? sink : factory?.Invoke(device);
        var screen = config.AddScreen("Midnight test: TV", 1280, 720)!;
        var clock = model.CountdownNow;
        MediaItem? film = null;
        var banner = (window as MainWindow)?.CountdownBar;

        // The pretend clock: real seconds, moved to wherever a step needs it.
        var shift = TimeSpan.Zero;
        void SetLeft(double seconds) => shift = model.MidnightPlan.Deadline.AddSeconds(-seconds) - DateTimeOffset.Now;
        double Left() => (model.MidnightPlan.Deadline - model.CountdownNow()).TotalSeconds;
        async Task<double> Worst(double seconds)
        {
            var worst = 0.0;
            for (var until = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < until; await Delay(50))
                worst = Math.Max(worst, Math.Abs(model.CountdownDrift ?? 99));
            return worst;
        }
        Task<bool> Closed() => Until(() => model.Media.ActiveVideos.All(v => v.MediaId != film?.Id), TimeSpan.FromSeconds(6));
        void Click(string label) => banner!.Buttons[label].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        try
        {
            config.AssignDevice(screen.Id, "ndi:MxU midnight test", "Midnight test");
            outputs.Apply();
            model.ClearAllCommand.Execute(null);
            Check("nothing is set to begin with: no bar, and the plan is midnight at the start of 2027",
                model.CountdownState == CountdownState.Off && banner?.Visibility == Visibility.Collapsed
                && model.MidnightPlan.Deadline == new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero));
            Check("it can't be got ready without a film, and says so", !model.ArmCountdown() && model.CountdownProblem(model.MidnightPlan) == "Choose the countdown film first.");
            model.Problem = null;

            film = (await model.ImportMediaFilesAsync([path])).FirstOrDefault();
            if (film is null)
            {
                Check("the film is added to the media library", false);
                return;
            }
            model.CountdownNow = () => DateTimeOffset.Now + shift;
            model.SetCountdown(new CountdownPlan(film.Id, ZeroAt: zeroAt));
            SetLeft(3 * 3600 + 5 * 60);

            // The window, and the one button.
            model.OpenCountdownCommand.Execute(null);
            await Delay(700);
            var panel = CountdownWindow.Current;
            Check($"the window says when it lands and that the film is ready ({panel?.Words.Split('\n')[0]})",
                panel is not null && panel.Words.Contains("Midnight at the end of Thursday 31 December 2026") && panel.Words.Contains("✓  The film is ready") && panel.Ready.IsEnabled);
            if (panel is not null)
            {
                Save(panel, "13-midnight-1-window");
                panel.Ready.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Delay(400);
                Save(panel, "13-midnight-2-window-ready");
                panel.Close();
            }
            Save(window, "13-midnight-3-waiting");
            Check($"one press gets it ready, and the bar says so ({banner?.Words})",
                model.MidnightPlan.Armed && model.CountdownState == CountdownState.Ready && banner?.Visibility == Visibility.Visible
                && banner.Words.Contains("starts by itself") && AppSettings.Load().Countdown == model.MidnightPlan);

            // It starts by itself, over whatever was up.
            var slide = CountdownCard.Card("Song words", "", false);
            slide.Id = "midnight-test-overlay";
            model.Show.Fire(slide);
            SetLeft(zeroAt + 2);
            Check("two seconds early nothing has started", model.CountdownState == CountdownState.Ready && !model.Show.LiveMedia.ContainsKey(LayerKind.Videos));
            Check("it starts by itself", await Until(() => model.CountdownState == CountdownState.Running, TimeSpan.FromSeconds(5)));
            Check($"on the second ({zeroAt - Left():0.00} s after its time), and it takes down the overlay that was up",
                Math.Abs(zeroAt - Left()) < 0.6 && model.Show.LiveOverlays.Count == 0);
            await Delay(2500);
            var drift = await Worst(2);
            Check($"the film runs with the clock from the start (never more than {drift:0.00} s out)", drift < 0.3);
            await KeyFeedFrame(outputs, screen.Id, sink, "13-midnight-4-start");
            Save(window, "13-midnight-5-running");

            // Started late, or the PC slept, or its clock was put right: the same thing to the film.
            SetLeft(zeroAt / 2);
            await Delay(3500);
            drift = await Worst(1.5);
            Check($"joined half-way it is at the right place (never more than {drift:0.00} s out)", drift < 0.3 && !model.CountdownCovering);
            await KeyFeedFrame(outputs, screen.Id, sink, "13-midnight-6-joined-late");

            // The app closes and is opened again.
            model.ForgetCountdown();
            await Delay(300);
            Check("the app closed: the film is off, but the plan is still saved as ready", !model.Show.LiveMedia.ContainsKey(LayerKind.Videos) && AppSettings.Load().Countdown is { Armed: true });
            SetLeft(real ? 60 : 16);
            model.InitializeCountdown();
            await Delay(3500);
            drift = await Worst(1);
            Check($"opened again it carries on by itself at the right place (never more than {drift:0.00} s out)", model.CountdownState == CountdownState.Running && drift < 0.3);

            // A pause on the transport strip can't make it late.
            if (model.Media.ActiveVideos.FirstOrDefault(v => v.MediaId == film.Id).Key is { } key) model.Media.Pause(key);
            await Delay(2800);
            drift = await Worst(0.5);
            Check($"paused, it goes on by itself and catches up ({drift:0.00} s out)", drift < 0.3);

            // The last ten seconds, zero, and the year.
            SetLeft(real ? 14 : 11);
            await Until(() => Left() <= 9.5, TimeSpan.FromSeconds(8));
            await KeyFeedFrame(outputs, screen.Id, sink, "13-midnight-7-ten");
            var tenDrift = await Worst(6.5);
            await Until(() => Left() <= 0.6, TimeSpan.FromSeconds(8));
            await KeyFeedFrame(outputs, screen.Id, sink, "13-midnight-8-one");
            await Until(() => Left() <= 0.0, TimeSpan.FromSeconds(3));
            var atZero = Math.Abs(model.CountdownDrift ?? 99);
            await Until(() => Left() <= -0.4, TimeSpan.FromSeconds(3));
            await KeyFeedFrame(outputs, screen.Id, sink, "13-midnight-9-zero");
            Check($"through the last ten seconds it is never more than {tenDrift:0.00} s out, and {atZero:0.00} s at zero", tenDrift < 0.25 && atZero < 0.25);
            await Until(() => Left() <= -4, TimeSpan.FromSeconds(6));
            await KeyFeedFrame(outputs, screen.Id, sink, "13-midnight-10-year");
            Check("after zero the time stays at nothing", model.CountdownMoment is { SecondsLeft: 0, SinceZero: > 3 });

            // The clock is put back a minute: the year must not go away and come again.
            shift -= TimeSpan.FromMinutes(1);
            await Delay(1500);
            Check("a clock put back after zero doesn't count down again", model.CountdownMoment is { SecondsLeft: 0, Phase: CountdownPhase.AfterZero } && !model.CountdownCovering);
            shift += TimeSpan.FromMinutes(1);

            // The end: the last picture stays.
            await Until(() => model.CountdownState == CountdownState.Over, TimeSpan.FromSeconds(25));
            await Delay(2500);
            var end = await KeyFeedFrame(outputs, screen.Id, sink, "13-midnight-11-end-held");
            var lit = Enumerable.Range(0, end.Pixels.Length / 400).Count(i => end.Pixels[i * 400 + 1] > 40);
            Check($"when it is over the last picture stays up ({100.0 * lit / (end.Pixels.Length / 400):0}% of it lit) and it won't start again",
                model.CountdownState == CountdownState.Over && model.Show.LiveMedia.ContainsKey(LayerKind.Videos) && lit > end.Pixels.Length / 400 / 5 && !model.MidnightPlan.Armed);
            Click("Close");
            Check("closing the bar leaves the picture up", banner!.Visibility == Visibility.Collapsed && model.Show.LiveMedia.ContainsKey(LayerKind.Videos));

            // The operator always wins.
            SetLeft(zeroAt / 2);
            model.ArmCountdown();
            await Delay(1500);
            model.ClearMediaCommand.Execute(null);
            await Delay(600);
            Check($"clearing it takes it off for good ({banner.Words})", model.CountdownState == CountdownState.TakenOff && !model.MidnightPlan.Armed && !model.Show.LiveMedia.ContainsKey(LayerKind.Videos) && !model.CountdownCovering);
            Save(window, "13-midnight-12-taken-off");
            Click("Put it back");
            await Delay(3000);
            Check($"Put it back joins at the right place ({model.CountdownDrift:0.00} s out)", model.CountdownState == CountdownState.Running && Math.Abs(model.CountdownDrift ?? 99) < 0.3);
            model.EnterVolunteer();
            await Delay(700);
            var theirs = Descendant<CountdownBanner>(window);
            Save(window, "13-midnight-17-volunteer-mode");
            Check($"volunteer mode has the bar and its Stop too ({theirs?.Words})",
                model.IsVolunteer && theirs is { IsVisible: true } && theirs != banner && theirs.Buttons.ContainsKey("Stop") && !theirs.Buttons.ContainsKey("Open…"));
            theirs?.Buttons["Stop"].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            model.TryLeaveVolunteer(null);
            await Delay(500);
            Check("Stop takes it off", model.CountdownState == CountdownState.TakenOff && !model.Show.LiveMedia.ContainsKey(LayerKind.Videos));

            // Practice, while the real one waits.
            SetLeft(2 * 3600);
            model.ArmCountdown();
            var before = model.MidnightPlan;
            model.PractiseCountdown(9);
            await Delay(3000);
            await KeyFeedFrame(outputs, screen.Id, sink, "13-midnight-13-practice");
            Save(window, "13-midnight-14-practice-app");
            Check($"practice plays the last seconds with its label ({banner.Words})",
                model.CountdownPractising && banner.Words.Contains("PRACTICE") && model.Show.LiveOverlays.Any(o => o.Id == CountdownCard.PracticeId) && Math.Abs(model.CountdownDrift ?? 99) < 0.3);
            Click("Stop practice");
            await Delay(300);
            Check("stopping it goes back to waiting for the real one, whose plan never changed",
                !model.CountdownPractising && model.CountdownState == CountdownState.Ready && model.MidnightPlan == before && AppSettings.Load().Countdown == before && model.Show.LiveOverlays.Count == 0);
            model.PractiseCountdown(zeroAt / 2);
            await Delay(500);
            SetLeft(zeroAt - 1);
            await Delay(500);
            Check("the real one coming due ends a practice and takes the screens", !model.CountdownPractising && model.CountdownState == CountdownState.Running && model.Show.LiveOverlays.All(o => o.Id != CountdownCard.PracticeId));
            Click("Stop");
            Check("after Stop the film's player closes, sound and all", await Closed());

            // The film is gone from the disk: the time and the year still show.
            if (model.Library.BlobPath(film) is { } blob)
            {
                var away = Path.Combine(folder, "film away" + Path.GetExtension(blob));
                File.Move(blob, away);
                try
                {
                    SetLeft(5.5);
                    model.ArmCountdown();
                    await Delay(1200);
                    await KeyFeedFrame(outputs, screen.Id, sink, "13-midnight-15-no-film");
                    Check($"with the film missing the app shows the time itself ({banner.Words})",
                        model.CountdownCovering && model.Show.LiveOverlays.FirstOrDefault(o => o.Id == CountdownCard.CardId)?.Objects.Any(o => o.Text is "5" or "4") == true);
                    await Until(() => Left() < -0.7, TimeSpan.FromSeconds(8));
                    await KeyFeedFrame(outputs, screen.Id, sink, "13-midnight-16-no-film-year");
                    Check("and the year at zero", model.Show.LiveOverlays.FirstOrDefault(o => o.Id == CountdownCard.CardId)?.Objects.Any(o => o.Text == "2027") == true);
                }
                finally
                {
                    File.Move(away, blob);
                }
                Check("when the film comes back it gets the screen, still on time", await Until(() => !model.CountdownCovering && Math.Abs(model.CountdownDrift ?? 99) < 0.3, TimeSpan.FromSeconds(8)));
                model.StopCountdown();
                Check("stopping that one closes its player too", await Closed());

                // The file is there but Windows can't open it (its name has a wrong ending for a moment).
                var wrong = blob + ".wrong";
                File.Move(blob, wrong);
                SetLeft(18);
                model.ArmCountdown();
                Check("a film Windows can't play is covered too", await Until(() => model.CountdownCovering, TimeSpan.FromSeconds(4)));
                File.Move(wrong, blob);
                Check("and is tried again until it plays, on time", await Until(() => !model.CountdownCovering && Math.Abs(model.CountdownDrift ?? 99) < 0.3, TimeSpan.FromSeconds(14)));
            }
            else Check("the film's file is found", false);
        }
        catch (Exception ex)
        {
            failures++;
            report.AppendLine($"FAIL  the midnight countdown checks crashed: {ex}");
        }
        finally
        {
            CountdownWindow.Current?.Close();
            model.ForgetCountdown();
            model.CountdownNow = clock;
            model.Settings.Countdown = null;
            model.Settings.Save();
            model.ClearAllCommand.Execute(null);
            if (film is not null) model.Library.Delete<MediaItem>(film.Id);
            model.RefreshMedia();
            config.RemoveScreen(screen.Id);
            outputs.Apply();
            outputs.DeviceSinkFactory = factory;
            try { Directory.Delete(folder, recursive: true); }
            catch (IOException) { }
        }
    }
}
