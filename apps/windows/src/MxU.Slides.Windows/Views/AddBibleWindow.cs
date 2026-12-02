using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using MxU.Slides.Core.Scripture;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views;

/// <summary>
/// "Add a Bible…" (Phase 17): pick a Bible file the church has, and it becomes a translation in
/// both of the Bible window's pickers, kept only on this PC. Built in code, like the other tool windows.
/// <list type="number">
/// <item>Pick the file: an OpenSong or Zefania XML file, or either of OpenLP's books.csv and
/// verses.csv (the other must be beside it).</item>
/// <item>It's read off the UI thread, with a progress bar; then it says what it found and suggests
/// a name and a short name ("Yoruba", "NIV"), which can be changed.</item>
/// <item>Add converts it once into the PC's own data folder (<see cref="AddedBibles"/>).</item>
/// </list>
/// </summary>
public sealed class AddBibleWindow : Window
{
    private readonly TextBlock heading = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock detail = new() { FontSize = 12, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar progress = new() { Height = 6, Minimum = 0, Maximum = 1, Margin = new Thickness(0, 0, 0, 12) };
    private readonly StackPanel fields = new() { Visibility = Visibility.Collapsed };
    private readonly TextBox name = new() { Margin = new Thickness(0, 2, 0, 8), Padding = new Thickness(6, 4, 6, 4) };
    private readonly TextBox abbreviation = new() { Margin = new Thickness(0, 2, 0, 4), Padding = new Thickness(6, 4, 6, 4), Width = 160, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock problem = new() { FontSize = 11, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
    private readonly Button add;
    private ImportedBible? bible;

    private AddBibleWindow(Window owner, string path)
    {
        EditorKit.Dress(this, owner, "Add a Bible", 520, 360);
        SizeToContent = SizeToContent.WidthAndHeight; // the stack below sets the width, so nothing is cut off
        ResizeMode = ResizeMode.NoResize;
        add = EditorKit.Button("Add", () => _ = AddAsync(), "Keep this translation on this PC", accent: true);
        add.IsDefault = true;
        add.IsEnabled = false;
        var cancel = EditorKit.Button("Cancel", Close);
        cancel.IsCancel = true;

        detail.Foreground = EditorKit.Res<Brush>("MutedText");
        problem.Foreground = EditorKit.Res<Brush>("Warn");
        fields.Children.Add(EditorKit.Muted("Name", 12, 0));
        fields.Children.Add(name);
        fields.Children.Add(EditorKit.Muted("Short name (shown on the slides, and typed after a reference: John 3:16 NIV)", 12, 0));
        fields.Children.Add(abbreviation);
        fields.Children.Add(problem);
        fields.Children.Add(EditorKit.Muted("Kept only on this PC: never in the library, a backup or an export. Most translations are copyrighted; add only ones the church may use.", 11, 0));
        abbreviation.TextChanged += (_, _) => Check();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(add);
        var stack = new StackPanel { Width = 460 };
        stack.Children.Add(heading);
        stack.Children.Add(detail);
        stack.Children.Add(progress);
        stack.Children.Add(fields);
        stack.Children.Add(buttons);
        Content = new Border { Padding = new Thickness(18, 14, 18, 14), Child = stack };

        heading.Text = $"Reading {System.IO.Path.GetFileName(path)}…";
        detail.Text = "This takes a few seconds for a whole Bible.";
        Reading = Read(path);
    }

    /// <summary>Picks a Bible file and opens the window for it (the Bible window's "Add a Bible…").</summary>
    public static void Run(Window owner)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose a Bible file (OpenSong, Zefania, or OpenLP's books.csv or verses.csv)",
            Filter = "Bible files|*.xml;*.xmm;*.csv;*.zefania;*.opensong|All files|*.*",
        };
        if (dialog.ShowDialog(owner) != true) return;
        Start(owner, dialog.FileName).Show();
    }

    /// <summary>The window for a file or a folder, already reading it (the self-test starts here too).</summary>
    public static AddBibleWindow Start(Window owner, string path) => new(owner, path);

    /// <summary>Finishes when the file has been read (or couldn't be).</summary>
    public Task Reading { get; }

    /// <summary>The name and short name boxes (the self-test reads the suggestions).</summary>
    public TextBox NameBox => name;

    public TextBox AbbreviationBox => abbreviation;

    private async Task Read(string path)
    {
        try
        {
            bible = await MainViewModel.ReadBibleAsync(path, new Progress<double>(p => progress.Value = p));
        }
        catch (Exception error)
        {
            heading.Text = "That file couldn't be added";
            detail.Text = error is InvalidDataException or System.Xml.XmlException or IOException or UnauthorizedAccessException
                ? error.Message : $"Something went wrong reading it: {error.Message}";
            progress.Visibility = Visibility.Collapsed;
            return;
        }
        var books = bible.Verses.Select(v => v.Book).Distinct().Count();
        heading.Text = $"Found {bible.Verses.Count:N0} verses in {books} book{(books == 1 ? "" : "s")}";
        detail.Text = $"{bible.Source} · {Describe(bible.Format)}"
            + (bible.SkippedBooks.Count > 0 ? $"\nLeft out (not among the 66 books): {string.Join(", ", bible.SkippedBooks.Take(8))}{(bible.SkippedBooks.Count > 8 ? "…" : "")}" : "");
        progress.Visibility = Visibility.Collapsed;
        name.Text = bible.SuggestedName;
        abbreviation.Text = bible.SuggestedAbbreviation;
        fields.Visibility = Visibility.Visible;
        Check();
        abbreviation.Focus();
        abbreviation.SelectAll();
    }

    // The short name must be free and plain letters; Add waits until it is.
    private void Check()
    {
        var why = bible is null ? null : MainViewModel.AddedBibles.Problem(abbreviation.Text);
        problem.Text = why ?? "";
        problem.Visibility = why is null ? Visibility.Collapsed : Visibility.Visible;
        add.IsEnabled = bible is not null && why is null;
    }

    /// <summary>What Add does: keeps the Bible, then closes. Returns it, or null when it couldn't.</summary>
    public async Task<BibleTranslation?> AddAsync()
    {
        if (bible is null || !add.IsEnabled) return null;
        add.IsEnabled = false;
        heading.Text = $"Adding the {abbreviation.Text.Trim()}…";
        try
        {
            var added = await MainViewModel.SaveBibleAsync(bible, name.Text, abbreviation.Text);
            Close();
            return added;
        }
        catch (Exception error)
        {
            heading.Text = "That Bible couldn't be added";
            detail.Text = error.Message;
            add.IsEnabled = true;
            return null;
        }
    }

    private static string Describe(BibleFileFormat format) => format switch
    {
        BibleFileFormat.OpenSong => "an OpenSong Bible",
        BibleFileFormat.Zefania => "a Zefania XML Bible",
        _ => "an OpenLP CSV Bible",
    };
}
