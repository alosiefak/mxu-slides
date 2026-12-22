using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using MxU.Slides.Core.Automation;
using MxU.Slides.Core.Countdown;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views;

/// <summary>
/// The midnight countdown's window (Media › Midnight countdown…): choose the film, see when it
/// lands, press one button; below it, practice. The work is done by MainViewModel.Countdown.cs.
/// </summary>
public sealed class CountdownWindow : Window
{
    private static CountdownWindow? open;
    private readonly MainViewModel model;
    private readonly StackPanel form = new();
    private readonly TextBlock lands = new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 2) };
    private readonly TextBlock checks = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, LineHeight = 20, Margin = new Thickness(0, 4, 0, 10) };
    private readonly Button ready;
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromMilliseconds(500) };

    public static void Open(Window owner, MainViewModel model)
    {
        if (model.IsVolunteer) return;
        if (open is not null)
        {
            open.Activate();
            return;
        }
        open = new CountdownWindow(owner, model);
        open.Closed += (_, _) => open = null;
        open.Show();
    }

    private CountdownWindow(Window owner, MainViewModel model)
    {
        this.model = model;
        EditorKit.Dress(this, owner, "Midnight countdown", 560, double.NaN);
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;

        ready = EditorKit.Button("Get ready for midnight", () => { if (model.MidnightPlan.Armed) model.StopCountdown(); else model.ArmCountdown(); }, accent: true);
        ready.FontSize = 15;
        ready.Padding = new Thickness(18, 9, 18, 9);
        ready.HorizontalAlignment = HorizontalAlignment.Left;

        var practise = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
        practise.Children.Add(EditorKit.Button("Last 30 seconds", () => model.PractiseCountdown(30), "Plays the last 30 seconds and the new year"));
        practise.Children.Add(EditorKit.Button("Started late", () => model.PractiseCountdown(150), "What you see if the app is opened with 2 minutes 30 left"));
        practise.Children.Add(EditorKit.Button("From the start", () => model.PractiseCountdown(model.MidnightPlan.ZeroAt + 5), "Waits five seconds, then starts as it will on the night"));

        var done = EditorKit.Button("Close", Close);
        done.HorizontalAlignment = HorizontalAlignment.Right;
        done.IsCancel = true;
        done.Margin = new Thickness(0, 14, 0, 0);

        var body = new StackPanel { Margin = new Thickness(18, 16, 18, 14) };
        body.Children.Add(new TextBlock { Text = "Midnight countdown", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        body.Children.Add(EditorKit.Muted("The film starts by itself and reaches zero at exactly the time below. If the app is opened late, it joins at the right place.", 11, 10));
        body.Children.Add(form);
        body.Children.Add(lands);
        body.Children.Add(checks);
        body.Children.Add(ready);
        body.Children.Add(EditorKit.Section("PRACTICE", 20));
        body.Children.Add(EditorKit.Muted("Plays on the church screens with a PRACTICE label. It never changes the real time above.", 11, 6));
        body.Children.Add(practise);
        body.Children.Add(done);
        Content = new Grid { Children = { body } };

        DrawForm();
        clock.Tick += (_, _) => Refresh();
        Loaded += (_, _) => { model.CountdownChanged += Refresh; clock.Start(); Refresh(); };
        Closed += (_, _) => { model.CountdownChanged -= Refresh; clock.Stop(); };
    }

    internal static CountdownWindow? Current => open;
    internal Button Ready => ready;
    internal string Words => $"{lands.Text}\n{checks.Text}";

    private void DrawForm()
    {
        form.Children.Clear();
        var plan = model.MidnightPlan;
        var films = model.Library.All<MediaItem>().Where(m => m.MediaKind == MediaKind.Video).OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(m => new EditorChoice(m.Id, m.Name)).ToList();
        var pick = EditorKit.Picker([new EditorChoice("", films.Count == 0 ? "No videos in the library yet" : "Choose a film…"), .. films], plan.MediaId, id =>
        {
            model.SetCountdown(model.MidnightPlan with { MediaId = id.Length == 0 ? null : id });
            Refresh();
        }, 260);
        var choosing = new StackPanel { Orientation = Orientation.Horizontal, Children = { pick, EditorKit.Button("Add a film…", AddFilm, "Copies a video file into the media library and chooses it") } };
        pick.Margin = new Thickness(0, 0, 6, 0);
        form.Children.Add(EditorKit.Row("Film", choosing, 120));

        form.Children.Add(Line("Date", EditorKit.CommitBox(Date(plan.Lands), typed =>
        {
            if (DateTime.TryParse(typed, CultureInfo.GetCultureInfo("en-GB"), DateTimeStyles.None, out var day))
                model.SetCountdown(model.MidnightPlan with { LandsOn = day.Date + model.MidnightPlan.Lands.TimeOfDay });
            Refresh();
            return Date(model.MidnightPlan.Lands);
        }, width: 170)));
        form.Children.Add(Line("Reaches zero at", EditorKit.CommitBox(Time(plan.Lands), typed =>
        {
            if (DateTime.TryParse(typed, CultureInfo.GetCultureInfo("en-GB"), DateTimeStyles.NoCurrentDateDefault, out var at))
                model.SetCountdown(model.MidnightPlan with { LandsOn = model.MidnightPlan.Lands.Date + at.TimeOfDay });
            Refresh();
            return Time(model.MidnightPlan.Lands);
        }, width: 170)));
        var zero = EditorKit.CommitBox(CountdownText.Clock(plan.ZeroAt), typed =>
        {
            if (MainViewModel.ParseTime(typed) is { } seconds and > 0) model.SetCountdown(model.MidnightPlan with { ZeroAt = seconds });
            Refresh();
            return CountdownText.Clock(model.MidnightPlan.ZeroAt);
        }, width: 80);
        zero.ToolTip = "How far into the film its own countdown reaches zero. The crossover film: 5:00.";
        form.Children.Add(Line("Zero in the film", zero));
    }

    private static FrameworkElement Line(string label, TextBox box)
    {
        box.HorizontalAlignment = HorizontalAlignment.Left;
        return EditorKit.Row(label, box, 120);
    }

    private static string Date(DateTime at) => at.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
    private static string Time(DateTime at) => at.ToString("h:mm tt", CultureInfo.InvariantCulture);

    private async void AddFilm()
    {
        var extensions = string.Join(";", LibraryStore.SupportedMediaExtensions.Where(e => LibraryStore.MediaKindOf("x" + e) == MediaKind.Video).Select(e => "*" + e));
        var dialog = new OpenFileDialog { Title = "Choose the countdown film", Filter = $"Videos|{extensions}|All files|*.*" };
        if (dialog.ShowDialog(this) != true) return;
        IsEnabled = false;
        try
        {
            if ((await model.ImportMediaFilesAsync([dialog.FileName])).FirstOrDefault(m => m.MediaKind == MediaKind.Video) is { } film)
                model.SetCountdown(model.MidnightPlan with { MediaId = film.Id });
        }
        finally
        {
            IsEnabled = true;
        }
        DrawForm();
        Refresh();
    }

    private void Refresh()
    {
        var plan = model.MidnightPlan;
        var zone = plan.ZoneInfo;
        var before = plan.Lands.AddSeconds(-1);
        lands.Text = plan.Lands.TimeOfDay == TimeSpan.Zero
            ? $"Midnight at the end of {before.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture)}. The film starts at {CountdownText.Wall(plan.Deadline.AddSeconds(-plan.ZeroAt), zone)}."
            : $"{plan.Lands.ToString("dddd d MMMM yyyy, h:mm tt", CultureInfo.InvariantCulture)}. The film starts at {CountdownText.Wall(plan.Deadline.AddSeconds(-plan.ZeroAt), zone)}.";
        var problem = model.CountdownProblem(plan);
        var screens = model.Outputs?.IsShowing(Outputs.OutputRole.Audience) == true;
        checks.Text = $"{(problem is null ? "✓  The film is ready to play." : "✗  " + problem)}\n"
            + (screens ? "✓  The church screen is on.\n" : "✗  The church screen is off. Turn it on with Audience at the top.\n")
            + $"•  This laptop's clock says {CountdownText.Wall(model.CountdownNow(), zone)}. Check it against your phone.";
        ready.Content = plan.Armed ? "Cancel: don't start by itself" : plan.Lands.TimeOfDay == TimeSpan.Zero ? "Get ready for midnight" : "Get ready";
        // Once it is ready, stopping it shouldn't be the button that stands out.
        if (plan.Armed) ready.ClearValue(StyleProperty);
        else ready.Style = (Style)FindResource("AccentButton");
        ready.IsEnabled = plan.Armed || problem is null;
    }
}
