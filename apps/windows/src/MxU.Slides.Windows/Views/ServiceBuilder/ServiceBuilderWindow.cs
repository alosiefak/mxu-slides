using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Win32;
using MxU.Slides.Assistant;
using MxU.Slides.Assistant.Builder;
using MxU.Slides.Core.Automation;
using MxU.Slides.Core.Openers;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views.ServiceBuilder;

/// <summary>
/// The Service builder window (toolbar "Service builder…", the Service menu, the SERVICE panel's
/// ⋯ menu). Three steps, one tab each: <b>Programme</b> (paste or open the order of programme, the
/// date and the extras), <b>Review</b> (a table of what each moment will show, with drop-downs of
/// the real alternatives, and the four rules' warnings), and <b>Cue sheet</b> (what the operator
/// reads on the day, with Open and Print). Nothing is saved until <b>Build service</b>.
/// It only draws; the thinking is in MxU.Slides.Assistant/Builder and the making in
/// MainViewModel.ServiceBuilder.cs. The <c>…Now</c> methods are what the buttons call; the
/// self-test calls them too.
/// </summary>
public sealed class ServiceBuilderWindow : Window
{
    private static ServiceBuilderWindow? open;

    private readonly MainViewModel model;
    private readonly Steps tabs = new();
    private readonly Step programmeTab = new("1  Programme");
    private readonly Step reviewTab = new("2  Review");
    private readonly Step cueTab = new("3  Cue sheet");

    private readonly TextBox programmeBox = Paper(220);
    private readonly TextBox namesBox = Paper(64);
    private readonly TextBox notesBox = Paper(90);
    private readonly TextBox announcementsBox = Paper(90);
    private readonly TextBox lyricsBox = Paper(90);
    private readonly DatePicker datePicker = new() { Width = 160, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox startBox = new() { Width = 70, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox doorsBox = new() { Width = 50, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ComboBox styleBox = new() { Width = 160, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock programmeLine = Line();

    private readonly StackPanel reviewRows = new();
    private readonly TextBlock reviewHead = Line(0);
    private readonly TextBlock reviewLine = Line();
    private readonly Button aiButton;
    private readonly Button buildButton;
    private readonly TextBlock cost = EditorKit.Muted("", 11, 0);

    private readonly StackPanel cueRows = new();
    private readonly TextBlock cueLine = Line();

    private BuilderChoices choices;
    private MotionIndex motion = MotionIndex.Empty;
    private ServiceDesign? design;
    private ServiceBuildJob? built;
    private CancellationTokenSource? aiJob;
    private readonly CancellationTokenSource closing = new();
    private readonly Button stopButton;
    private readonly Button cancelAiButton;
    private readonly Button useDateButton;
    private readonly TextBlock cuePath = EditorKit.Muted("", 11, 4);
    private readonly TextBlock notesLine = Line(4), lyricsLine = Line(4), announcementsLine = Line(4);
    private DateOnly? programmeDate;

    private ServiceBuilderWindow(Window owner, MainViewModel model)
    {
        this.model = model;
        choices = model.DefaultBuilderChoices();
        EditorKit.Dress(this, owner, "Service builder", 1180, 760);
        aiButton = EditorKit.Button("Design with AI", async () => await DesignWithAiNow(), "The assistant refines the choices below (it can only pick from them)");
        buildButton = EditorKit.Button("Build service", async () => await BuildNow(), "Makes everything in the table and saves the service, in one step Ctrl+Z takes back", accent: true);
        stopButton = EditorKit.Button("Stop making videos", () => model.StopServiceBuildVideos(), "Stops the video being made and the rest of the queue; their rows say they weren't made");
        cancelAiButton = EditorKit.Button("Cancel", () => aiJob?.Cancel(), "Stops waiting for the assistant; the table stays as it is");
        useDateButton = EditorKit.Button("Use the programme's date", UseProgrammeDate, "Sets the date to the one written in the programme and designs again");
        stopButton.Visibility = Visibility.Collapsed;
        cancelAiButton.Visibility = Visibility.Collapsed;
        useDateButton.Visibility = Visibility.Collapsed;
        programmeTab.Content = Scroll(ProgrammePage());
        reviewTab.Content = ReviewPage();
        cueTab.Content = Scroll(CuePage());
        tabs.Add(programmeTab);
        tabs.Add(reviewTab);
        tabs.Add(cueTab);
        tabs.SelectedItem = programmeTab;
        reviewTab.IsEnabled = false;
        cueTab.IsEnabled = false;
        Content = new Border { Padding = new Thickness(16), Child = tabs };
        model.AssistantChanged += DrawAi;
        Closed += (_, _) =>
        {
            model.AssistantChanged -= DrawAi;
            aiJob?.Cancel();
            closing.Cancel();
            if (built is not null) built.Changed -= JobChanged;
            if (ReferenceEquals(open, this)) open = null;
        };
        // Reopened while a build's videos are still being made: show that job, its progress and its cue sheet.
        if (model.ServiceBuildJob is { } running) Attach(running);
        else if (model.MarkUnfinishedBuilds() is > 0 and var stuck)
            Say(programmeLine, $"{stuck} row{(stuck == 1 ? "" : "s")} of an earlier build never got {(stuck == 1 ? "its video" : "their videos")} (the app was closed while they were being made). They now say “not made”; build that service again with Replace to make them.", "Warn");
        DrawAi();
    }

    private void Attach(ServiceBuildJob job)
    {
        if (built is not null) built.Changed -= JobChanged;
        built = job;
        job.Changed += JobChanged;
        design ??= job.Design;
        reviewTab.IsEnabled = true;
        cueTab.IsEnabled = true;
        DrawReview();
        DrawJob();
        DrawCueSheet();
    }

    private void JobChanged() => Dispatcher.BeginInvoke(new Action(DrawJob));

    /// <summary>Opens a built service's saved cue sheet in the browser (the SERVICE panel's ⋯ menu).</summary>
    public static void OpenCueSheetOf(Core.Model.Service? service)
    {
        if (service is null || MainViewModel.CueSheetFor(service) is not { } path) return;
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception e) { MessageBox.Show($"The cue sheet couldn't be opened: {e.Message}\n\nIt's at {path}.", "Service builder"); }
    }

    /// <summary>Opens the window (one at a time).</summary>
    public static ServiceBuilderWindow Open(Window owner, MainViewModel model)
    {
        if (open is null)
        {
            open = new ServiceBuilderWindow(owner, model);
            open.Show();
        }
        open.Activate();
        return open;
    }

    // For the self-test and the window's own steps.
    public TextBox ProgrammeBox => programmeBox;
    public TextBox NamesBox => namesBox;
    public TextBox NotesBox => notesBox;
    public TextBox AnnouncementsBox => announcementsBox;
    public TextBox LyricsBox => lyricsBox;
    public DatePicker DatePicker => datePicker;
    public ComboBox StyleBox => styleBox;
    public ServiceDesign? Design => design;
    public ServiceBuildJob? Built => built;
    public string Status => reviewLine.Text;

    public void ShowReview() => tabs.SelectedItem = reviewTab;
    public void ShowCueSheet() => tabs.SelectedItem = cueTab;

    // MARK: Shared pieces

    private static ScrollViewer Scroll(UIElement content) => new()
    {
        Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Padding = new Thickness(0, 10, 8, 0),
    };

    private static StackPanel Page(string title, string about)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(EditorKit.Muted(about, 12, 12));
        return panel;
    }

    private static TextBlock Line(double top = 8) => new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, top, 0, 0) };

    private static TextBox Paper(double height) => new()
    {
        AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = height,
        Padding = new Thickness(8), FontSize = 13, VerticalContentAlignment = VerticalAlignment.Top,
    };

    private static StackPanel Buttons(params UIElement[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        foreach (var button in buttons)
        {
            if (button is FrameworkElement element) element.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(button);
        }
        return row;
    }

    private void Say(TextBlock line, string text, string brush = "Text")
    {
        line.Foreground = EditorKit.Res<Brush>(brush);
        line.Text = text;
    }

    // MARK: 1. Programme

    private StackPanel ProgrammePage()
    {
        var page = Page("Order of programme", "Paste the programme as the church sends it (or open the Word, PDF, ODT or text file). One line a moment; times, names and Bible references are found by themselves, in English or Yoruba. Everything else on this page is optional.");
        programmeBox.Tag = "9:55 Countdown\n10:00 Welcome & Opening Prayer – Sis. Bola\nPraise & Worship\nHymn 245\nFirst reading: Isaiah 9:2-7 – Bro. Ade\nSermon: The Light Has Come – Pastor\nOffering\nAnnouncements\nBenediction";
        programmeBox.ToolTip = "For example:\n" + programmeBox.Tag;
        page.Children.Add(programmeBox);
        page.Children.Add(Buttons(
            EditorKit.Button("Open a file…", async () => await OpenProgramme(), "A .docx, .pdf, .rtf, .odt or text file"),
            EditorKit.Button("Design service", async () => await DesignNow(), "No AI: the builder's own rules choose everything, and you review it next", accent: true)));
        page.Children.Add(programmeLine);

        datePicker.SelectedDate = choices.Date.ToDateTime(TimeOnly.MinValue);
        startBox.Text = choices.Start.ToString("HH:mm", CultureInfo.InvariantCulture);
        doorsBox.Text = choices.DoorsOpenMinutes.ToString(CultureInfo.InvariantCulture);
        foreach (var style in Enum.GetValues<ServiceStyle>()) styleBox.Items.Add(style);
        styleBox.SelectedItem = choices.Style;
        page.Children.Add(EditorKit.Section("The day"));
        page.Children.Add(EditorKit.Row("Date", datePicker, 150));
        page.Children.Add(EditorKit.Row("Starts at", startBox, 150));
        page.Children.Add(EditorKit.Row("Doors open (min before)", doorsBox, 150));
        page.Children.Add(EditorKit.Row("Style", styleBox, 150));
        page.Children.Add(EditorKit.Muted(motionNote(), 11, 4));

        page.Children.Add(EditorKit.Section("People"));
        page.Children.Add(EditorKit.Muted("One a line, \"Role: Name\" (Reader: Bro. Ade). Names in the programme itself are found too. They go on name straps.", 11, 4));
        page.Children.Add(namesBox);
        page.Children.Add(EditorKit.Section("Preacher's notes"));
        page.Children.Add(EditorKit.Muted("Paste the notes (or open the file): they become the sermon's slides, Pick for me choosing the lines, with a title card in front.", 11, 4));
        page.Children.Add(notesBox);
        page.Children.Add(Buttons(EditorKit.Button("Open notes…", async () => await OpenInto(notesBox, notesLine), "A .docx, .pdf, .rtf, .odt or text file")));
        page.Children.Add(notesLine);
        page.Children.Add(EditorKit.Section("Announcements"));
        page.Children.Add(EditorKit.Muted("One a paragraph: the first line is the title, the rest the details. They become the announcement loop for the walk-in and after the benediction.", 11, 4));
        page.Children.Add(announcementsBox);
        page.Children.Add(Buttons(EditorKit.Button("Open announcements…", async () => await OpenInto(announcementsBox, announcementsLine), "A .docx, .pdf, .rtf, .odt or text file")));
        page.Children.Add(announcementsLine);
        page.Children.Add(EditorKit.Section("Lyrics for songs you don't have yet"));
        page.Children.Add(EditorKit.Muted("Paste the words (or open the Word file). Each song starts with its title on a line of its own; the builder matches the titles to the programme.", 11, 4));
        page.Children.Add(lyricsBox);
        page.Children.Add(Buttons(EditorKit.Button("Open lyrics…", async () => await OpenInto(lyricsBox, lyricsLine), "A .docx, .pdf, .rtf, .odt or text file")));
        page.Children.Add(lyricsLine);
        return page;

        string motionNote() => string.IsNullOrWhiteSpace(model.Settings.MotionLibraryFolder)
            ? "No motion library folder is set (Settings › Service builder): openers and backgrounds will be made here."
            : $"Motion library: {model.Settings.MotionLibraryFolder}";
    }

    private async Task OpenProgramme() => await OpenInto(programmeBox, programmeLine);

    // The file's words into the box; a file that can't be read is said beside its own button.
    private async Task OpenInto(TextBox box, TextBlock line)
    {
        var dialog = new OpenFileDialog { Filter = "Documents|*.docx;*.pdf;*.rtf;*.odt;*.txt;*.md|All files|*.*" };
        if (dialog.ShowDialog(this) != true) return;
        if (await MainViewModel.ReadPlanFileAsync(dialog.FileName) is { Length: > 0 } text)
        {
            box.Text = text;
            Say(line, "");
        }
        else Say(line, "That file couldn't be read as text.", "Warn");
    }

    /// <summary>"10:30", "10.30", "10.30am", "7:00 pm", "1030": the start time typed; null when it can't be read.</summary>
    public static TimeOnly? StartTimeOf(string text)
    {
        var match = System.Text.RegularExpressions.Regex.Match(text.Trim(), @"^(\d{1,2})(?:[:.]?(\d{2}))?\s*([ap])?\.?m?\.?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!match.Success) return null;
        var hour = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var minute = match.Groups[2].Success ? int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
        if (match.Groups[3].Success) hour = hour % 12 + (char.ToLowerInvariant(match.Groups[3].Value[0]) == 'p' ? 12 : 0);
        return hour is >= 0 and < 24 && minute < 60 ? new TimeOnly(hour, minute) : null;
    }

    // The choices as typed, read fresh each time; null (with the reason said beside the page's button) when one can't be read.
    private BuilderChoices? ReadChoices()
    {
        if (datePicker.SelectedDate is null) { Say(programmeLine, "Choose the service's date.", "Warn"); return null; }
        if (StartTimeOf(startBox.Text) is not { } start) { Say(programmeLine, "Type the start time like 10:30 (or 10.30am).", "Warn"); return null; }
        var doorsText = System.Text.RegularExpressions.Regex.Match(doorsBox.Text, @"\d+").Value;
        if (!int.TryParse(doorsText, out var minutes)) { Say(programmeLine, "Type how many minutes before the start the doors open, like 30.", "Warn"); return null; }
        var date = DateOnly.FromDateTime(datePicker.SelectedDate.Value);
        var doors = Math.Clamp(minutes, 0, 120);
        var style = styleBox.SelectedItem is ServiceStyle s ? s : ServiceStyle.Sunday;
        var announcements = Paragraphs(announcementsBox.Text).Select(p =>
        {
            var lines = p.Split('\n', 2);
            return new AnnouncementCard(lines[0].Trim(), lines.Length > 1 ? lines[1].Trim() : "");
        }).ToList();
        return choices with
        {
            Date = date, Start = start, DoorsOpenMinutes = doors, Style = style,
            SermonNotes = notesBox.Text.Trim() is { Length: > 0 } notes ? notes : null,
            Announcements = announcements,
            NoMotionFolder = motion.Files.Count == 0,
        };
    }

    private static IEnumerable<string> Paragraphs(string text) =>
        text.Replace("\r", "", StringComparison.Ordinal).Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// Reads the programme and designs the service with the rules; shows the Review step. Choices
    /// already made in the table (and lyrics added there) are kept for the rows that are still there.
    /// </summary>
    public async Task DesignNow()
    {
        if (programmeBox.Text.Trim().Length == 0)
        {
            Say(programmeLine, "Paste the order of programme first.", "Warn");
            return;
        }
        if (ReadChoices() is not { } read) return;
        Say(programmeLine, "Reading the motion library…", "MutedText");
        try { motion = await model.MotionLibraryAsync(cancel: closing.Token); }
        catch (OperationCanceledException) { return; }
        choices = read with { NoMotionFolder = motion.Files.Count == 0 };
        var programme = ProgrammeReader.Read(programmeBox.Text, []);
        if (lyricsBox.Text.Trim().Length > 0)
        {
            var titles = programme.Lines.Select(l => l.SongTitle).OfType<string>().ToList();
            var fromBox = LyricsSplitter.Split(lyricsBox.Text, titles);
            // Songs added with Add lyrics… stay; the box's songs come first.
            var added = choices.NewSongs.Where(a => !fromBox.Any(b => LyricsSplitter.Same(a.Title, b.Title) || a.Body == b.Body));
            choices = choices with { NewSongs = [.. fromBox, .. added] };
        }
        var kept = design;
        Redesign(kept);
        programmeDate = programme.Date is { } iso && DateOnly.TryParse(iso, CultureInfo.InvariantCulture, out var written) ? written : null;
        var note = model.MotionLibraryMissing ? "The motion library folder can't be found right now (is Google Drive running?): openers and backgrounds are made here instead. " : "";
        if (programmeDate is { } d && d != choices.Date)
        {
            note += $"The programme is dated {d:ddd d MMM yyyy}; the service date is {choices.Date:ddd d MMM yyyy}.";
            useDateButton.Visibility = Visibility.Visible;
        }
        else useDateButton.Visibility = Visibility.Collapsed;
        Say(programmeLine, "");
        Say(reviewLine, note, "Warn");
        reviewTab.IsEnabled = true;
        tabs.SelectedItem = reviewTab;
    }

    private void UseProgrammeDate()
    {
        if (programmeDate is not { } d) return;
        datePicker.SelectedDate = d.ToDateTime(TimeOnly.MinValue);
        _ = DesignNow();
    }

    // Designs again from the programme, keeping each row's choices the person already made where they still exist.
    private void Redesign(ServiceDesign? keep = null)
    {
        var (_, fresh) = model.DesignService(programmeBox.Text, namesBox.Text, choices, motion);
        if (keep is not null)
        {
            var rows = fresh.Rows.Select(row => keep.Rows.FirstOrDefault(r => r.Number == row.Number && r.Title == row.Title) is { } old
                ? ServiceDesigner.Described(row with
                {
                    Content = Kept(old.Content, row.Content, row.ContentChoices),
                    Background = Kept(old.Background, row.Background, row.BackgroundChoices),
                    Motion = Kept(old.Motion, row.Motion, row.MotionChoices),
                    Cue = old.Cue,
                    CueEdited = old.CueEdited,
                })
                : row).ToList();
            fresh = FourRules.Checked(fresh with { Rows = rows });
        }
        design = fresh;
        DrawReview();
    }

    private static Pick Kept(Pick old, Pick fresh, IReadOnlyList<Pick> choices) =>
        old.Key != fresh.Key && choices.Any(c => c.Key == old.Key) && old.Key != Pick.Missing.Key ? old : fresh;

    // MARK: 2. Review

    private DockPanel ReviewPage()
    {
        var page = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var top = new StackPanel();
        top.Children.Add(reviewHead);
        top.Children.Add(Buttons(aiButton, cancelAiButton, buildButton, stopButton, useDateButton, EditorKit.Button("Back to the programme", () => tabs.SelectedItem = programmeTab)));
        top.Children.Add(cost);
        top.Children.Add(reviewLine);
        DockPanel.SetDock(top, Dock.Top);
        page.Children.Add(top);
        page.Children.Add(Scroll(reviewRows));
        return page;
    }

    private static readonly double[] Widths = [46, 170, 200, 175, 175, 120, 0];

    private static Grid TableRow(bool head = false)
    {
        var grid = new Grid { Margin = new Thickness(0, head ? 8 : 0, 0, 0) };
        foreach (var w in Widths) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
        return grid;
    }

    private static void Put(Grid grid, int column, UIElement element)
    {
        if (element is FrameworkElement fe)
        {
            fe.Margin = new Thickness(0, 2, 8, 2);
            fe.VerticalAlignment = VerticalAlignment.Top;
        }
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }

    private static TextBlock Cell(string text, bool strong = false, string brush = "Text") => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, VerticalAlignment = VerticalAlignment.Top,
        FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, Foreground = EditorKit.Res<Brush>(brush),
    };

    private void DrawReview()
    {
        reviewRows.Children.Clear();
        if (design is null) return;
        var missing = design.Missing.Count();
        reviewHead.Inlines.Clear();
        reviewHead.Inlines.Add(new Run(design.ServiceName) { FontSize = 18, FontWeight = FontWeights.SemiBold });
        reviewHead.Inlines.Add(new Run($"    {design.Rows.Count} moments · {design.Warnings.Count} warning{(design.Warnings.Count == 1 ? "" : "s")}" + (missing > 0 ? $" · {missing} song{(missing == 1 ? "" : "s")} without lyrics" : "")) { Foreground = EditorKit.Res<Brush>("MutedText") });
        foreach (var note in design.Notes) reviewRows.Children.Add(Cell(note, brush: "MutedText"));
        foreach (var general in design.Warnings.Where(w => w.Row is null)) reviewRows.Children.Add(Cell($"⚠ {general.Rule}: {general.Text}", brush: "Warn"));

        var head = TableRow(head: true);
        string[] titles = ["Time", "Moment", "Content", "Background", "Motion / opener", "Name strap", "Cue note"];
        for (var i = 0; i < titles.Length; i++) Put(head, i, Cell(titles[i], strong: true, brush: "MutedText"));
        reviewRows.Children.Add(head);

        string? section = null;
        foreach (var row in design.Rows)
        {
            if (row.Section is { } s && s != section)
            {
                section = s;
                reviewRows.Children.Add(new TextBlock { Text = s.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = EditorKit.Res<Brush>("Accent"), Margin = new Thickness(0, 12, 0, 2) });
            }
            reviewRows.Children.Add(RowView(row));
        }
        cost.Text = model.AssistantUnavailable is null ? $"Design with AI sends the programme (without prayer requests) and these choices to Anthropic: {model.ServiceBuilderCostEstimate(programmeBox.Text, design)}." : "";
        DrawAi();
    }

    private FrameworkElement RowView(DesignRow row)
    {
        var grid = TableRow();
        Put(grid, 0, Cell(row.Clock, brush: "MutedText"));
        var moment = new StackPanel();
        moment.Children.Add(Cell(row.Title, strong: true));
        moment.Children.Add(Cell(Moments.Name(row.Moment), brush: "MutedText"));
        Put(grid, 1, moment);
        if (row.NeedsLyrics)
        {
            var fix = new StackPanel();
            fix.Children.Add(Cell("Needs lyrics", strong: true, brush: "Warn"));
            fix.Children.Add(Buttons(
                EditorKit.Button("Add lyrics…", () => AddLyrics(row), "Paste the words for this song, or open the file"),
                EditorKit.Button("Leave as a plain row", () => Change(row, row with { Content = Pick.Plain }), "A row that reminds you to link the song later")));
            // A near match in the library (or a plain row) is one pick away, as on every other row.
            fix.Children.Add(Choice(row.ContentChoices, row.Content, pick => Change(row, row with { Content = pick })));
            Put(grid, 2, fix);
        }
        else Put(grid, 2, Choice(row.ContentChoices, row.Content, pick => Change(row, row with { Content = pick })));
        Put(grid, 3, Choice(row.BackgroundChoices, row.Background, pick => Change(row, row with { Background = pick })));
        Put(grid, 4, row.MotionChoices.Count > 1
            ? Choice(row.MotionChoices, row.Motion, pick => Change(row, row with
            {
                Motion = pick,
                Opener = pick.Key == "opener" ? row.Opener ?? OpenerChoices.For(row.Moment, design!.Style, new OpenerAsk(row.Title)) : row.Opener,
            }))
            : Cell(row.Motion.Label, brush: "MutedText"));
        Put(grid, 5, Cell(row.Strap is { } strap ? $"{strap.Name}\n{strap.Role}" : "—", brush: row.Strap is null ? "MutedText" : "Text"));
        var cue = new TextBox { Text = row.Cue, TextWrapping = TextWrapping.Wrap, FontSize = 12, AcceptsReturn = false, ToolTip = $"You do: {row.YouDo}\nFiller: {row.Filler}" };
        cue.LostFocus += (_, _) =>
        {
            if (cue.Text != row.Cue && design is not null) Replace(row, row with { Cue = cue.Text.Trim(), CueEdited = true }, redescribe: false);
        };
        Put(grid, 6, cue);

        var panel = new StackPanel();
        panel.Children.Add(grid);
        foreach (var warning in design!.Warnings.Where(w => w.Row == row.Number))
            panel.Children.Add(new TextBlock { Text = $"⚠ {warning.Rule}: {warning.Text}", FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = EditorKit.Res<Brush>("Warn"), Margin = new Thickness(52, 0, 0, 2) });
        return new Border { Child = panel, BorderBrush = EditorKit.Res<Brush>("Border"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 4, 0, 4) };
    }

    private static ComboBox Choice(IReadOnlyList<Pick> choices, Pick current, Action<Pick> picked)
    {
        var list = choices.Any(c => c.Key == current.Key) ? choices : [current, .. choices];
        var box = EditorKit.Picker([.. list.Select(c => new EditorChoice(c.Key, c.Label))], current.Key, key =>
        {
            if (list.FirstOrDefault(c => c.Key == key) is { } pick) picked(pick);
        }, minWidth: 0);
        box.HorizontalAlignment = HorizontalAlignment.Stretch;
        box.FontSize = 12;
        return box;
    }

    private void Change(DesignRow old, DesignRow changed) => Replace(old, changed, redescribe: true);

    private void Replace(DesignRow old, DesignRow changed, bool redescribe)
    {
        if (design is null) return;
        if (aiJob is not null) return; // the table is read while the assistant looks at it
        var row = redescribe ? ServiceDesigner.Described(changed) : changed;
        design = FourRules.Checked(design with { Rows = [.. design.Rows.Select(r => r.Number == old.Number ? row : r)] });
        // A drop-down changes as it's used: draw again after it closes, not while it's being picked from.
        Dispatcher.BeginInvoke(new Action(DrawReview));
    }

    private void AddLyrics(DesignRow row)
    {
        var words = LyricsDialog.Ask(this, row.Title);
        if (string.IsNullOrWhiteSpace(words)) return;
        AddLyricsNow(row.Line?.SongTitle ?? row.Title, words);
    }

    /// <summary>Adds the words for a song the library doesn't have, and designs again (the other choices stay).</summary>
    public void AddLyricsNow(string title, string words)
    {
        choices = choices with { NewSongs = [.. choices.NewSongs, new LyricsSong(title, words.Trim())] };
        Redesign(design);
    }

    /// <summary>Changes one row's content, background or motion to the choice with this key (the self-test uses it).</summary>
    public bool PickNow(int row, string what, string key)
    {
        if (design?.Rows.FirstOrDefault(r => r.Number == row) is not { } old) return false;
        var choices = what switch { "content" => old.ContentChoices, "background" => old.BackgroundChoices, _ => old.MotionChoices };
        if (choices.FirstOrDefault(c => c.Key == key) is not { } pick) return false;
        Change(old, what switch
        {
            "content" => old with { Content = pick },
            "background" => old with { Background = pick },
            _ => old with { Motion = pick },
        });
        return true;
    }

    private void DrawAi()
    {
        var why = model.AssistantUnavailable;
        aiButton.IsEnabled = why is null && design is not null && aiJob is null && !model.Assistant.IsBusy;
        aiButton.ToolTip = why ?? "The assistant refines the choices below (it can only pick from them, and you still review it)";
        ToolTipService.SetShowOnDisabled(aiButton, true);
        cancelAiButton.Visibility = aiJob is null ? Visibility.Collapsed : Visibility.Visible;
        buildButton.IsEnabled = design is not null && aiJob is null;
        buildButton.ToolTip = model.ServiceBuildJob is not null
            ? "Builds again: the videos still being made for the last build stop first"
            : "Makes everything in the table and saves the service, in one step Ctrl+Z takes back";
        ToolTipService.SetShowOnDisabled(buildButton, true);
        stopButton.Visibility = model.ServiceBuildJob is null ? Visibility.Collapsed : Visibility.Visible;
        reviewRows.IsEnabled = aiJob is null;
        // Why Design with AI is grey, said where it's seen (a tooltip on a grey button is easy to miss).
        if (design is not null && aiJob is null && why is not null) cost.Text = $"Design with AI is off: {why}";
    }

    /// <summary>Design with AI: the rules' design is sent with its choices; only valid picks come back. Falls back to the rules' design.</summary>
    public async Task DesignWithAiNow()
    {
        if (design is null || model.AssistantUnavailable is { } why)
        {
            if (model.AssistantUnavailable is { } reason) Say(reviewLine, reason, "Warn");
            return;
        }
        aiJob = new CancellationTokenSource();
        var asked = design;
        DrawAi();
        Say(reviewLine, "The assistant is looking at the service…", "MutedText");
        try
        {
            var result = await model.DesignServiceWithAiAsync(programmeBox.Text, namesBox.Text, asked, aiJob.Token);
            // Designed again while it was away (a new programme): its answer is for a table that's gone.
            if (!ReferenceEquals(design, asked))
            {
                Say(reviewLine, "The table changed while the assistant was looking, so its suggestions weren't used.", "Warn");
                return;
            }
            design = result.Design;
            DrawReview();
            Say(reviewLine, $"The assistant changed {result.Changed} thing{(result.Changed == 1 ? "" : "s")}" +
                (result.Ignored > 0 ? $" ({result.Ignored} suggestion{(result.Ignored == 1 ? " wasn't" : "s weren't")} among the choices, so the rules' choice stayed)" : "") +
                $". {result.CostLine}" + (result.PrivacyWarning is { } p ? $" {p}" : ""));
        }
        catch (AssistantException e)
        {
            Say(reviewLine, $"{e.Message} The rules' design is unchanged.", "Warn");
        }
        catch (OperationCanceledException)
        {
            Say(reviewLine, "Cancelled. The table is as it was.", "MutedText");
        }
        finally
        {
            aiJob = null;
            DrawAi();
        }
    }

    /// <summary>
    /// Builds the service. When one was built for the same date already, asks Replace (the same
    /// service, made again) or Make a copy; <paramref name="replace"/> answers for the self-test.
    /// </summary>
    public async Task BuildNow(bool? replace = null, (int Width, int Height)? renderSize = null)
    {
        if (design is null) return;
        if (replace is null && model.BuiltServiceFor(design) is { } before)
        {
            var answer = MessageBox.Show(this,
                $"“{before.Name}” was built before.\n\nYes replaces it: the same service, made again from this table. Changes made to it by hand since (rows moved, added or retitled) are replaced too; a copy of it as it was goes to the library's Trash folder.\nNo makes a copy beside it.",
                "Service builder", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
            if (answer == MessageBoxResult.Cancel) return;
            replace = answer == MessageBoxResult.Yes;
        }
        buildButton.IsEnabled = false;
        if (model.ServiceBuildJob is { } running)
        {
            Say(reviewLine, "Stopping the last build's videos…", "MutedText");
            model.StopServiceBuildVideos();
            try { await running.Done; } catch (OperationCanceledException) { }
        }
        Say(reviewLine, "Building…", "MutedText");
        try
        {
            Attach(await model.BuildServiceAsync(design, choices, replace ?? false, renderSize));
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Say(reviewLine, $"The service couldn't be built: {e.Message}", "Warn");
        }
        finally
        {
            DrawAi();
        }
    }

    private void DrawJob()
    {
        if (built is null) return;
        var stopped = built.Finished && built.Making.Count > 0;
        Say(reviewLine, $"Built “{built.Service.Name}”: it's open in the SERVICE panel. {built.Status}", stopped ? "Warn" : "Good");
        cueLine.Text = built.Making.Count == 0 ? "Every video is made."
            : stopped ? $"Not made: {string.Join(", ", built.Making)}. Build again (Replace) to make them."
            : $"Still being made: {string.Join(", ", built.Making)}.";
        cuePath.Text = $"Saved as {built.CueSheet}";
        if (built.Finished) DrawCueSheet();
        DrawAi();
    }

    // MARK: 3. Cue sheet

    private StackPanel CuePage()
    {
        var page = Page("Cue sheet", "What the operator reads on the day: when, what the room sees, what you press, what fills a gap. It's saved beside this PC's library data; open it in a browser to print it, or print it from here.");
        page.Children.Add(Buttons(
            EditorKit.Button("Open cue sheet", OpenCueSheetNow, "Opens the printable page in your browser", accent: true),
            EditorKit.Button("Print…", PrintNow, "Prints the cue sheet"),
            EditorKit.Button("Open folder", OpenCueFolderNow, "Shows the folder every cue sheet is saved in (one per service, named by date)")));
        page.Children.Add(cueLine);
        page.Children.Add(cuePath);
        page.Children.Add(cueRows);
        return page;
    }

    // The cue sheet is of what was built (the table may have changed since; build again to see that).
    private ServiceDesign? Sheet => built?.Design ?? design;

    private void DrawCueSheet()
    {
        cueRows.Children.Clear();
        if (Sheet is not { } design) return;
        cueRows.Children.Add(new TextBlock { Text = design.ServiceName, FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) });
        var rules = new WrapPanel { Margin = new Thickness(0, 4, 0, 8) };
        foreach (var rule in FourRules.All)
            rules.Children.Add(new Border
            {
                Background = EditorKit.Res<Brush>("Raised"), CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 6, 6),
                Child = new TextBlock { Text = rule, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = EditorKit.Res<Brush>("Accent"), ToolTip = FourRules.Explain(rule) },
            });
        cueRows.Children.Add(rules);
        var head = CueRow();
        string[] titles = ["When", "What the room sees", "You do", "Filler", "Notes"];
        for (var i = 0; i < titles.Length; i++) Put(head, i, Cell(titles[i], strong: true, brush: "MutedText"));
        cueRows.Children.Add(head);
        string? section = null;
        foreach (var row in design.Rows)
        {
            if (row.Section is { } s && s != section)
            {
                section = s;
                cueRows.Children.Add(new TextBlock { Text = s.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = EditorKit.Res<Brush>("Accent"), Margin = new Thickness(0, 10, 0, 2) });
            }
            var grid = CueRow();
            Put(grid, 0, Cell(row.Clock, strong: true));
            Put(grid, 1, Cell($"{row.Title}\n{row.RoomSees}"));
            Put(grid, 2, Cell(row.YouDo));
            Put(grid, 3, Cell(row.Filler, brush: "MutedText"));
            Put(grid, 4, Cell(string.Join("\n", CueSheet.NotesOf(row)), brush: "MutedText"));
            cueRows.Children.Add(new Border { Child = grid, BorderBrush = EditorKit.Res<Brush>("Border"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 3, 0, 3) });
        }
        cueRows.Children.Add(EditorKit.Section("Rehearsal checklist"));
        foreach (var item in CueSheet.Checklist(design, built?.Making ?? [])) cueRows.Children.Add(Cell($"☐  {item}"));
    }

    private static Grid CueRow()
    {
        var grid = new Grid();
        foreach (var w in new[] { 60.0, 300, 260, 200, 0 }) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
        return grid;
    }

    /// <summary>Opens the saved cue sheet in the default browser.</summary>
    public void OpenCueFolderNow()
    {
        Directory.CreateDirectory(MainViewModel.CueSheetFolder);
        try { Process.Start(new ProcessStartInfo(MainViewModel.CueSheetFolder) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception e) { cueLine.Text = $"The folder couldn't be opened: {e.Message}. It's {MainViewModel.CueSheetFolder}."; }
    }

    public void OpenCueSheetNow()
    {
        if (built?.CueSheet is not { } path || !File.Exists(path)) return;
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception e) { cueLine.Text = $"The cue sheet couldn't be opened: {e.Message}. It's at {path}."; }
    }

    // Prints the cue sheet as a plain document (no browser needed).
    private void PrintNow()
    {
        if (Sheet is not { } design) return;
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true) return;
        dialog.PrintDocument(((IDocumentPaginatorSource)PrintedCueSheet(design, dialog.PrintableAreaWidth)).DocumentPaginator, design.ServiceName);
    }

    /// <summary>The printed cue sheet: the same sections and notes (cue notes, straps, stage messages) as on screen.</summary>
    public FlowDocument PrintedCueSheet(ServiceDesign design, double width)
    {
        var doc = new FlowDocument { PageWidth = width, ColumnWidth = width, PagePadding = new Thickness(40), FontFamily = new FontFamily("Segoe UI"), FontSize = 10 };
        doc.Blocks.Add(new Paragraph(new Run(design.ServiceName)) { FontSize = 18, FontWeight = FontWeights.SemiBold });
        doc.Blocks.Add(new Paragraph(new Run(string.Join("   ·   ", FourRules.All))) { FontWeight = FontWeights.SemiBold });
        var table = new Table { CellSpacing = 0 };
        foreach (var w in new[] { 50.0, 200, 170, 120, 160 }) table.Columns.Add(new TableColumn { Width = new GridLength(w) });
        var group = new TableRowGroup();
        table.RowGroups.Add(group);
        void Add(bool head, params string[] cells)
        {
            var tr = new TableRow();
            foreach (var c in cells)
                tr.Cells.Add(new TableCell(new Paragraph(new Run(c)) { Margin = new Thickness(2) }) { FontWeight = head ? FontWeights.Bold : FontWeights.Normal, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(0, 0, 0, 0.5) });
            group.Rows.Add(tr);
        }
        Add(true, "When", "What the room sees", "You do", "Filler", "Notes");
        string? section = null;
        foreach (var row in design.Rows)
        {
            if (row.Section is { } s && s != section)
            {
                section = s;
                var tr = new TableRow();
                tr.Cells.Add(new TableCell(new Paragraph(new Run(s.ToUpperInvariant())) { Margin = new Thickness(2, 8, 2, 2) }) { ColumnSpan = 5, FontWeight = FontWeights.Bold });
                group.Rows.Add(tr);
            }
            Add(false, row.Clock, $"{row.Title}: {row.RoomSees}", row.YouDo, row.Filler, string.Join("\n", CueSheet.NotesOf(row)));
        }
        doc.Blocks.Add(table);
        doc.Blocks.Add(new Paragraph(new Run("Rehearsal checklist")) { FontSize = 14, FontWeight = FontWeights.SemiBold, BreakPageBefore = true });
        foreach (var item in CueSheet.Checklist(design, built?.Making ?? [])) doc.Blocks.Add(new Paragraph(new Run($"☐  {item}")) { Margin = new Thickness(0, 2, 0, 2) });
        return doc;
    }

    // MARK: The three steps

    /// <summary>One step of the window: its button in the step bar and its page.</summary>
    private sealed class Step(string header)
    {
        public Button Button { get; } = new() { Content = header, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(14, 5, 14, 5) };
        public UIElement? Content { get; set; }
        public bool IsEnabled { get => Button.IsEnabled; set => Button.IsEnabled = value; }
    }

    /// <summary>The step bar and the page under it (the app's own buttons, so it's dark like the rest).</summary>
    private sealed class Steps : DockPanel
    {
        private readonly StackPanel bar = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        private readonly ContentControl host = new();
        private readonly List<Step> steps = [];
        private Step? selected;

        public Steps()
        {
            SetDock(bar, Dock.Top);
            Children.Add(bar);
            Children.Add(host);
        }

        public void Add(Step step)
        {
            steps.Add(step);
            step.Button.Click += (_, _) => SelectedItem = step;
            bar.Children.Add(step.Button);
        }

        public Step? SelectedItem
        {
            get => selected;
            set
            {
                selected = value;
                host.Content = value?.Content;
                foreach (var step in steps)
                    step.Button.Style = ReferenceEquals(step, value) ? EditorKit.Res<Style>("AccentButton") : (Style)Application.Current.FindResource(typeof(Button));
            }
        }
    }
}
