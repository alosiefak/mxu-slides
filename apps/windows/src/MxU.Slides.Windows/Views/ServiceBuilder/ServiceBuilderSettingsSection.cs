using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MxU.Slides.Assistant.Builder;
using MxU.Slides.Core.Automation;
using MxU.Slides.Core.Scripture;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views.ServiceBuilder;

/// <summary>
/// Settings › Service builder: the motion library folder (the church's motion subscription, a
/// synced Google Drive folder, say), when services start, how early the doors open, and the
/// readings' second translation. All of it is this PC's (settings.json), never the library's.
/// Placed by one line of the Settings window's XAML; finds the view model itself.
/// </summary>
public sealed class ServiceBuilderSettingsSection : UserControl
{
    private readonly StackPanel body = new();
    private readonly TextBlock count = EditorKit.Muted("", 11, 4);
    private MainViewModel? model;

    public ServiceBuilderSettingsSection()
    {
        var panel = new StackPanel();
        panel.Children.Add(EditorKit.Section("SERVICE BUILDER", 18));
        panel.Children.Add(body);
        Content = panel;
        Loaded += (_, _) =>
        {
            if (Application.Current?.MainWindow?.DataContext is not MainViewModel found) return;
            model = found;
            Draw();
        };
        // Settings closed mid-read: the folder read stops too.
        Unloaded += (_, _) => reading?.Cancel();
    }

    private CancellationTokenSource? reading;

    private void Draw()
    {
        if (model is null) return;
        var settings = model.Settings;
        body.Children.Clear();
        body.Children.Add(EditorKit.Muted("The motion library is the folder of countdowns, mini-movies and backgrounds from the church's subscription. The builder reads the files' names and lengths (a countdown 5 min, a Christmas mini-movie, a calm loop) and uses them first; without a folder it makes its own openers and backgrounds.", 11, 6));
        var folder = settings.MotionLibraryFolder ?? "No folder chosen";
        body.Children.Add(EditorKit.Row("Motion library", new TextBlock { Text = folder, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }, 130));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(130, 0, 0, 4) };
        buttons.Children.Add(EditorKit.Button("Choose folder…", ChooseFolder, "The folder holding the motion files (it can be a synced Google Drive folder)"));
        if (settings.MotionLibraryFolder is not null)
        {
            buttons.Children.Add(new Border { Width = 8 });
            buttons.Children.Add(EditorKit.Button("Read it again", async () => await Count(rescan: true), "Reads the folder again now (it is also read again by itself when files change)"));
            buttons.Children.Add(new Border { Width = 8 });
            buttons.Children.Add(EditorKit.Button("No folder", () => { model.SetMotionLibraryFolder(null); Draw(); }, "Openers and backgrounds will be made here"));
        }
        body.Children.Add(buttons);
        body.Children.Add(count);

        var start = EditorKit.CommitBox(settings.ServiceBuilderStart, text =>
        {
            if (TimeOnly.TryParse(text, CultureInfo.InvariantCulture, out var time)) settings.ServiceBuilderStart = time.ToString("HH:mm", CultureInfo.InvariantCulture);
            settings.Save();
            return settings.ServiceBuilderStart;
        }, width: 70);
        start.HorizontalAlignment = HorizontalAlignment.Left;
        body.Children.Add(EditorKit.Row("Services start at", start, 130));
        body.Children.Add(EditorKit.Row("Doors open", EditorKit.NumberBox(settings.ServiceBuilderDoorsOpen, value =>
        {
            settings.ServiceBuilderDoorsOpen = Math.Clamp(value, 0, 120);
            settings.Save();
            return settings.ServiceBuilderDoorsOpen;
        }, value => $"{value} min before"), 130));

        var two = new CheckBox { Content = "Show readings in two translations side by side", IsChecked = settings.ServiceBuilderTwoTranslations, Margin = new Thickness(130, 4, 0, 4) };
        two.Click += (_, _) =>
        {
            settings.ServiceBuilderTwoTranslations = two.IsChecked == true;
            settings.Save();
        };
        body.Children.Add(two);
        var choices = new List<EditorChoice> { new("", "The first Bible added on this PC") };
        choices.AddRange(BibleCatalog.BuiltIn.Translations.Select(t => new EditorChoice(t.Id, $"{t.Name} ({t.Abbreviation})")));
        body.Children.Add(EditorKit.Row("Second translation", EditorKit.Picker(choices, settings.ServiceBuilderSecondTranslation ?? "", id =>
        {
            settings.ServiceBuilderSecondTranslation = id.Length == 0 ? null : id;
            settings.Save();
        }), 130));
        _ = Count(rescan: false);
    }

    private void ChooseFolder()
    {
        if (model is null) return;
        var dialog = new OpenFolderDialog { Title = "The motion library folder" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        model.SetMotionLibraryFolder(dialog.FolderName);
        Draw();
    }

    private async Task Count(bool rescan)
    {
        if (model?.Settings.MotionLibraryFolder is null)
        {
            count.Text = "";
            return;
        }
        if (model.MotionLibraryMissing)
        {
            count.Text = "That folder can't be found right now (is Google Drive running and signed in?). The builder makes its own openers and backgrounds until it's back.";
            return;
        }
        count.Text = "Reading the folder…";
        reading?.Cancel();
        reading = new CancellationTokenSource();
        MotionIndex index;
        try { index = await model.MotionLibraryAsync(rescan, reading.Token); }
        catch (OperationCanceledException) { return; }
        string Of(string name, params MotionKind[] kinds)
        {
            var n = kinds.Sum(k => index.OfKind(k).Count());
            return $"{n} {name}{(n == 1 ? "" : "s")}";
        }
        count.Text = index.Files.Count == 0
            ? "No videos or pictures were found in that folder."
            : string.Join(" · ", Of("countdown", MotionKind.Countdown), Of("mini-movie", MotionKind.MiniMovie), Of("background", MotionKind.Background),
                Of("overlay", MotionKind.Overlay), Of("still", MotionKind.Still, MotionKind.Title));
    }
}
