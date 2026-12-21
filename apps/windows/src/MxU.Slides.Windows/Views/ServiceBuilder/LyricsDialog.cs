using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Views.ServiceBuilder;

/// <summary>
/// Add lyrics: a big box for a whole song (Enter makes a new line, a blank line starts a verse),
/// or the words from a Word, PDF or text file.
/// </summary>
public static class LyricsDialog
{
    public static string? Ask(Window owner, string title)
    {
        var box = new TextBox
        {
            AcceptsReturn = true, AcceptsTab = false, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Width = 520, Height = 360, Margin = new Thickness(0, 6, 0, 8),
            FontSize = 13,
        };
        var line = EditorKit.Muted("", 11, 4);
        var window = new Window();
        EditorKit.Dress(window, owner, "Add lyrics", 580, 560);
        var ok = EditorKit.Button("Add", () => window.DialogResult = true, "Adds the song and designs the table again", accent: true);
        var cancel = EditorKit.Button("Cancel", () => window.DialogResult = false);
        cancel.IsCancel = true;
        var open = EditorKit.Button("Open a file…", async () =>
        {
            var dialog = new OpenFileDialog { Filter = "Documents|*.docx;*.pdf;*.rtf;*.odt;*.txt;*.md|All files|*.*" };
            if (dialog.ShowDialog(window) != true) return;
            if (await MainViewModel.ReadPlanFileAsync(dialog.FileName) is { Length: > 0 } text) { box.Text = text; line.Text = ""; }
            else line.Text = "That file couldn't be read as text.";
        }, "A .docx, .pdf, .rtf, .odt or text file");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var b in new[] { open, cancel, ok })
        {
            b.Margin = new Thickness(0, 0, 8, 0);
            buttons.Children.Add(b);
        }
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = $"The words for “{title}”. Enter starts a new line; a blank line starts the next verse or chorus.", TextWrapping = TextWrapping.Wrap, Foreground = EditorKit.Res<System.Windows.Media.Brush>("Text") });
        panel.Children.Add(box);
        panel.Children.Add(buttons);
        panel.Children.Add(line);
        window.Content = panel;
        window.Loaded += (_, _) => box.Focus();
        return window.ShowDialog() == true ? box.Text : null;
    }
}
