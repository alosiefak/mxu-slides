using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using MxU.Slides.Core.Media;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;
using MxU.Slides.Core.Trivia;
using MxU.Slides.Windows.ViewModels;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows.Infrastructure;

// The Bible trivia countdown (MainViewModel.Trivia.cs) on a stand-in screen, against a pretend clock. Pictures 14-trivia-….
public sealed partial class SelfTest
{
    private async Task TriviaCheck()
    {
        if (model.Outputs is not { } outputs) return;
        var config = outputs.Config;
        var sink = new CountingSink();
        var factory = outputs.DeviceSinkFactory;
        outputs.DeviceSinkFactory = device => device == "ndi:MxU trivia test" ? sink : factory?.Invoke(device);
        var screen = config.AddScreen("Trivia test: TV", 1280, 720)!;
        var clock = model.TriviaNow;
        var bar = (window as MainWindow)?.TriviaBar;
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"MxU Slides trivia test {Guid.NewGuid():N}")).FullName;
        MediaItem? film = null;
        var at = new DateTimeOffset(new DateTime(2027, 1, 3, 9, 0, 0));
        var began = DateTime.UtcNow;
        void SetClock(DateTimeOffset now) => (at, began) = (now, DateTime.UtcNow);
        DateTimeOffset Now() => at + (DateTime.UtcNow - began);
        var service = new DateTimeOffset(new DateTime(2027, 1, 3, 11, 0, 0));
        void SetLeft(double seconds) => SetClock(service.AddSeconds(-seconds));
        bool Shows(string id) => model.Show.LiveOverlays.Any(o => o.Id == id);
        void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        try
        {
            config.AssignDevice(screen.Id, "ndi:MxU trivia test", "Trivia test");
            outputs.Apply();
            model.ClearAllCommand.Execute(null);
            model.TriviaNow = Now;
            model.SetTrivia(new TriviaSettings { Church = "Our Church, Corby" });

            model.OpenTriviaCommand.Execute(null);
            await Delay(500);
            var panel = TriviaWindow.Current;
            Check($"the trivia window says when it starts ({panel?.Words})", panel?.Words.Contains("Sunday at 10:50 AM") == true && panel.Words.Contains("11:00 AM"));
            if (panel is not null)
            {
                Click(panel.Ready);
                await Delay(300);
                Save(panel, "14-trivia-1-window");
                panel.Close();
            }
            Check($"one press gets it ready ({bar?.Words})", model.TriviaState == CountdownState.Ready && bar?.Visibility == Visibility.Visible && AppSettings.Load().Trivia?.Deadline == service);

            SetLeft(601.5);
            await Delay(200);
            Check("early, nothing has started", !Shows(TriviaCards.BackId));
            Check("it starts by itself", await Until(() => Shows(TriviaCards.QuestionId(0)), TimeSpan.FromSeconds(4)));
            await Delay(3200);
            await KeyFeedFrame(outputs, screen.Id, sink, "14-trivia-2-question");
            Save(window, "14-trivia-3-app");

            // Part-way through a later question: it joins where the clock says, with the answer showing.
            var plan = model.TriviaPlan;
            SetLeft(plan.Length - plan.Turn * 4 - plan.RevealAt - 3);
            await Until(() => Shows(TriviaCards.QuestionId(4)), TimeSpan.FromSeconds(2));
            await Delay(900);
            await KeyFeedFrame(outputs, screen.Id, sink, "14-trivia-4-answer");
            Check($"moved on, it is on the right question ({bar?.Words}) and only that one",
                model.TriviaMoment.Question == 4 && model.Show.LiveOverlays.Count(o => o.Id.Contains("question")) == 1);

            foreach (var look in TriviaLook.All.Skip(1))
            {
                model.StopTriviaCommand.Execute(null);
                model.SetTrivia(model.TriviaChoices with { Look = look.Id });
                model.ArmTrivia();
                await Delay(900);
                await KeyFeedFrame(outputs, screen.Id, sink, $"14-trivia-5-{look.Id}");
            }
            Check("it can be stopped and got ready again part-way, and joins in", model.TriviaState == CountdownState.Running && model.TriviaMoment.Question == 4);
            model.StopTriviaCommand.Execute(null);
            Check("Stop takes everything of it off", model.TriviaState == CountdownState.TakenOff && model.Show.LiveOverlays.Count == 0);
            model.SetTrivia(model.TriviaChoices with { Look = "plum" });
            Click(bar!.Buttons["Put it back"]);
            Check("Put it back does", model.TriviaState == CountdownState.Running);

            SetLeft(61.5);
            await Until(() => Shows(TriviaCards.FinalId), TimeSpan.FromSeconds(4));
            await Delay(1200);
            await KeyFeedFrame(outputs, screen.Id, sink, "14-trivia-6-last-minute");
            Check("in the last minute the time has the screen to itself", !Shows(TriviaCards.ClockId) && model.Show.LiveOverlays.All(o => !o.Id.Contains("question")));
            SetLeft(4);
            await Delay(500);
            await KeyFeedFrame(outputs, screen.Id, sink, "14-trivia-7-four");
            Check("at zero it welcomes", await Until(() => model.TriviaState == CountdownState.Over, TimeSpan.FromSeconds(6)));
            await Delay(900);
            await KeyFeedFrame(outputs, screen.Id, sink, "14-trivia-8-welcome");
            Check($"it won't start again, and next week's questions are new (from {model.TriviaChoices.NextQuestion})", model.TriviaChoices is { Deadline: null, NextQuestion: 20 });
            Click(bar.Buttons["Close"]);
            Check("closing the bar leaves the welcome up", bar.Visibility == Visibility.Collapsed && Shows(TriviaCards.FinalId));

            // A slide takes the screens from it.
            SetLeft(300);
            model.ArmTrivia();
            await Delay(400);
            model.Show.Fire(new Slide { Id = "trivia-test-slide", Name = "Words", Objects = [] });
            await Delay(500);
            Check($"a slide going live takes it off ({bar.Words})", model.TriviaState == CountdownState.TakenOff && model.Show.LiveOverlays.Count == 0);
            model.ClearAllCommand.Execute(null);
            model.DismissTrivia();

            // Volunteer mode has the bar too; practice never changes what is saved.
            SetLeft(3600);
            model.ArmTrivia();
            model.PractiseTrivia(plan.Length);
            model.EnterVolunteer();
            await Delay(700);
            var theirs = Descendant<TriviaBanner>(window);
            Check($"volunteer mode has the bar ({theirs?.Words})", theirs is { IsVisible: true } && theirs.Buttons.ContainsKey("Stop practice") && !theirs.Buttons.ContainsKey("Open…"));
            await KeyFeedFrame(outputs, screen.Id, sink, "14-trivia-9-practice");
            if (theirs is not null) Click(theirs.Buttons["Stop practice"]);
            model.TryLeaveVolunteer(null);
            await Delay(300);
            Check("after practice the real one is still waiting", model.TriviaState == CountdownState.Ready && !model.TriviaPractising && model.TriviaChoices.Deadline == service && model.Show.LiveOverlays.Count == 0);

            // The opener takes over at zero.
            if (await CountdownTestFilm(folder, 4) is { } path)
            {
                film = (await model.ImportMediaFilesAsync([path])).FirstOrDefault();
                model.SetTrivia(model.TriviaChoices with { ThenPlayId = film?.Id });
                SetLeft(1.5);
                Check("at zero the chosen opener plays and the cards are gone",
                    await Until(() => model.Show.LiveMedia.TryGetValue(LayerKind.Videos, out var live) && live.MediaId == film?.Id, TimeSpan.FromSeconds(5))
                    && model.Show.LiveOverlays.Count == 0 && model.TriviaState == CountdownState.Off);
            }
            else Skip("the opener at zero", "Windows couldn't make a test film on this PC");
        }
        catch (Exception ex)
        {
            failures++;
            report.AppendLine($"FAIL  the trivia checks crashed: {ex}");
        }
        finally
        {
            TriviaWindow.Current?.Close();
            model.StopTrivia();
            model.DismissTrivia();
            model.TriviaNow = clock;
            model.Settings.Trivia = null;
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
