using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using MxU.Slides.Core.Automation;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Trivia;
using MxU.Slides.Windows.Infrastructure;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views;

/// <summary>The Bible trivia countdown's window (Media › Bible trivia…). The work is done by MainViewModel.Trivia.cs.</summary>
public sealed class TriviaWindow : Window
{
    private static TriviaWindow? open;
    private readonly MainViewModel model;
    private readonly TextBlock summary = new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 10) };
    private readonly TextBlock problems = EditorKit.Muted("", 11, 0);
    private readonly Button ready;

    public static void Open(Window owner, MainViewModel model)
    {
        if (model.IsVolunteer) return;
        if (open is not null)
        {
            open.Activate();
            return;
        }
        open = new TriviaWindow(owner, model);
        open.Closed += (_, _) => open = null;
        open.Show();
    }

    internal static TriviaWindow? Current => open;
    internal Button Ready => ready;
    internal string Words => summary.Text;

    private TriviaWindow(Window owner, MainViewModel model)
    {
        this.model = model;
        EditorKit.Dress(this, owner, "Bible trivia", 580, double.NaN);
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ready = EditorKit.Button("Get ready", () => { if (model.TriviaState == CountdownState.Ready && !model.TriviaPractising) model.StopTrivia(); else model.ArmTrivia(); }, "It starts by itself so that it ends when the service starts", accent: true);
        var now = EditorKit.Button("Start now", model.StartTriviaNow, "Puts it on the church screens now, for the whole length");

        var body = new StackPanel { Margin = new Thickness(18, 16, 18, 14) };
        body.Children.Add(new TextBlock { Text = "Bible trivia countdown", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        body.Children.Add(EditorKit.Muted("Simple Bible questions while people arrive, then a full-screen last minute and a welcome.", 11, 10));

        var c = model.TriviaChoices;
        Box("Service starts at", Time(c.ServiceAt), typed =>
        {
            if (DateTime.TryParse(typed, CultureInfo.GetCultureInfo("en-GB"), DateTimeStyles.NoCurrentDateDefault, out var at)) Change(s => s with { ServiceAt = at.TimeOfDay });
            return Time(model.TriviaChoices.ServiceAt);
        }, 120);
        body.Children.Add(EditorKit.Row("Length", EditorKit.NumberBox(c.Minutes, typed =>
        {
            Change(s => s with { Minutes = Math.Clamp(typed, 2, 60) });
            return model.TriviaChoices.Minutes;
        }, _ => $"minutes, {model.TriviaPlan.Questions} questions"), 130));
        body.Children.Add(EditorKit.Row("Colours", EditorKit.Picker([.. TriviaLook.All.Select(l => new EditorChoice(l.Id, l.Name))], c.Look, id => Change(s => s with { Look = id }), 260), 130));

        var videos = model.Library.All<MediaItem>().Where(m => m.MediaKind == MediaKind.Video).OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(m => new EditorChoice(m.Id, m.Name)).ToList();
        body.Children.Add(EditorKit.Row("Behind it", EditorKit.Picker([new EditorChoice("", "Just the colour"), .. videos], c.BackgroundId, id => Change(s => s with { BackgroundId = id.Length == 0 ? null : id }), 260), 130));
        body.Children.Add(EditorKit.Row("At zero", EditorKit.Picker([new EditorChoice("", "The welcome stays up"), .. videos.Select(v => v with { Name = "Play " + v.Name })], c.ThenPlayId, id => Change(s => s with { ThenPlayId = id.Length == 0 ? null : id }), 260), 130));
        Box("Welcome words", c.Welcome, typed => { Change(s => s with { Welcome = typed.Trim() }); return typed.Trim(); }, 260);
        Box("Church name", c.Church, typed => { Change(s => s with { Church = typed.Trim() }); return typed.Trim(); }, 260);

        var own = new TextBox
        {
            Text = c.Own, AcceptsReturn = true, Height = 110, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.Wrap,
            VerticalContentAlignment = VerticalAlignment.Top,
        };
        own.LostKeyboardFocus += (_, _) => { if (own.Text != model.TriviaChoices.Own) Change(s => s with { Own = own.Text }); };
        body.Children.Add(EditorKit.Section("YOUR OWN QUESTIONS (OPTIONAL)", 10));
        body.Children.Add(EditorKit.Muted("One line for the question, one for each answer with a * before the right one, then a Bible reference if you like. Leave an empty line between questions. Yours come first.", 11, 6));
        body.Children.Add(own);
        body.Children.Add(problems);

        body.Children.Add(summary);
        body.Children.Add(new WrapPanel { Children = { ready, now } });
        body.Children.Add(EditorKit.Section("PRACTICE", 16));
        body.Children.Add(new WrapPanel
        {
            Children =
            {
                EditorKit.Button("The questions", () => model.PractiseTrivia(model.TriviaPlan.Length), "From the first question, with a PRACTICE label"),
                EditorKit.Button("The last minute", () => model.PractiseTrivia(TriviaPlan.FinalSeconds + 8), "The end of the questions, the last minute and the welcome"),
                EditorKit.Button("The welcome", () => model.PractiseTrivia(6), "The last six seconds and what happens at zero"),
            },
        });
        var done = EditorKit.Button("Close", Close);
        done.HorizontalAlignment = HorizontalAlignment.Right;
        done.IsCancel = true;
        body.Children.Add(done);
        Content = new Grid { Children = { body } };
        Loaded += (_, _) => { model.TriviaChanged += Refresh; Refresh(); };
        Closed += (_, _) => model.TriviaChanged -= Refresh;

        void Box(string label, string text, Func<string, string> commit, double width)
        {
            var box = EditorKit.CommitBox(text, commit, width: width);
            box.HorizontalAlignment = HorizontalAlignment.Left;
            body.Children.Add(EditorKit.Row(label, box, 130));
        }
    }

    private static string Time(TimeSpan at) => (DateTime.Today + at).ToString("h:mm tt", CultureInfo.InvariantCulture);

    private void Change(Func<TriviaSettings, TriviaSettings> change)
    {
        model.SetTrivia(change(model.TriviaChoices));
        Refresh();
    }

    private void Refresh()
    {
        var waiting = model.TriviaState == CountdownState.Ready && !model.TriviaPractising;
        var service = model.NextTriviaService.LocalDateTime;
        var starts = service.AddSeconds(-model.TriviaPlan.Length);
        summary.Text = string.Create(CultureInfo.InvariantCulture, $"Get ready starts it by itself on {starts:dddd} at {starts:h:mm tt} and it ends at {service:h:mm tt}.");
        problems.Text = string.Join("\n", MainViewModel.OwnTrivia(model.TriviaChoices.Own).Problems);
        ready.Content = waiting ? "Cancel: don't start by itself" : "Get ready";
        if (waiting) ready.ClearValue(StyleProperty);
        else ready.Style = (Style)FindResource("AccentButton");
    }
}
