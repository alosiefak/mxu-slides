using System.IO;
using System.Text;
using System.Windows;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scripture;
using MxU.Slides.Windows.ViewModels;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows.Infrastructure;

/// <summary>
/// The Phase 17 checks: adding a Bible from a file. A tiny made-up Bible in Yoruba style (OpenLP's
/// CSV pair, Yoruba book names, verses that start with their own number) is written to a scratch
/// folder and added through the same window and calls the "Add a Bible…" button uses. Then: it's in
/// both pickers, kept only in this PC's data folder; "John 3:16" (English) finds its verse, shown
/// beside the KJV in the Covenant look and put on screen; then it's removed. Pictures 170–173.
/// No real translation is ever used (most are copyrighted).
/// </summary>
public sealed partial class SelfTest
{
    // Made-up words with Yoruba letters, tone marks and under-dots.
    private const string BiblesSixteen = "Ọ̀rọ̀ àdánwò kẹrìndínlógún: Ọlọ́run ṣe é, ẹ jẹ́ ká kọrin.";

    private async Task BiblesCheck()
    {
        var bible = model.Scripture;
        var source = Path.Combine(Path.GetTempPath(), "MxU self-test Bible " + Guid.NewGuid().ToString("N")[..6], "Yoruba");
        BibleWindow? panel = null;
        BibleTranslation? added = null;
        var themeBefore = bible.Theme?.Id;
        try
        {
            WriteMadeUpYorubaBible(source);
            panel = BibleWindow.Open(window, model);

            // Add it as the button does: the window reads the files (off the UI thread), suggests names, Add keeps it.
            var adding = AddBibleWindow.Start(panel, source);
            adding.Show();
            await adding.Reading;
            Check("Add a Bible reads OpenLP's CSV pair and suggests the short name “Yoruba”", adding.AbbreviationBox.Text == "Yoruba" && adding.NameBox.Text == "Yoruba Bible");
            await Delay(200);
            Save(adding, "170-bibles-add-a-bible");
            added = await adding.AddAsync();
            Check("Add keeps it and closes the window", added is { Added: true, Abbreviation: "Yoruba" } && !adding.IsVisible);
            if (added is null) return;
            var listed = await Until(() => panel.PickerIds(compare: false).Contains(added.Id) && panel.PickerIds(compare: true).Contains(added.Id), ok => ok, 5000);
            Check("it appears in both translation pickers straight away", listed);
            var folder = AppPaths.BiblesDirectory;
            Check("its text is kept only in this PC's data folder (the scratch one in a self-test)",
                folder.StartsWith(AppPaths.LocalRoot, StringComparison.OrdinalIgnoreCase)
                && File.Exists(Path.Combine(folder, added.File)) && File.Exists(Path.Combine(folder, "bibles.json"))
                && !Directory.EnumerateFiles(AppPaths.DataRoot, "*.tsv.gz", SearchOption.AllDirectories).Any());
            report.AppendLine($"      kept in {folder}");

            // The Covenant house look, the Yoruba Bible with the KJV beside it on the slides.
            var covenant = StarterPacks.All.Where(p => p.IsHouseLook() && p.Title() == "Covenant").Select(p => p.ThemeId()).FirstOrDefault();
            Check("the Covenant house look is in the library, for the Yoruba verse", covenant is not null && model.Library.Get<Theme>(covenant) is not null);
            if (covenant is not null && model.Library.Get<Theme>(covenant) is not null) bible.ChooseTheme(covenant);
            bible.Translation = added;
            bible.Compare = BibleCatalog.BuiltIn.Find("kjv");
            bible.BothOnSlides = true;
            bible.Layout = ScriptureLayout.FullScreen;
            panel.Activate();
            await Type(panel, "John 3:16");
            Check("an English reference (John 3:16) finds the verse in the Yoruba Bible, every mark intact",
                bible.Verses.Count == 1 && bible.Verses[0].Text == BiblesSixteen
                && bible.Verses[0].CompareText?.StartsWith("For God so loved the world", StringComparison.Ordinal) == true);
            var reference = bible.Preview?.Slides.FirstOrDefault()?.Objects.FirstOrDefault(o => o.Name == "Reference")?.Text;
            Check("the slide's reference line names the book as the Yoruba Bible does", reference == "Johanu 3:16 Yoruba · KJV");
            report.AppendLine($"      reference line: {reference}");
            await Delay(250);
            Save(panel, "171-bibles-yoruba-beside-kjv");
            await bible.GoLive();
            var shown = await OnScreen("kẹrìndínlógún");
            Check("it goes live beside the KJV, the Yoruba letters exactly as written",
                shown.Contains(BiblesSixteen, StringComparison.Ordinal) && shown.Contains("only begotten Son", StringComparison.Ordinal));
            await Delay(700);
            await Snapshot("172-bibles-yoruba-beside-kjv-live", model.Show.Scene());
            bible.BothOnSlides = false;
            await Type(panel, "Johanu 3:17");
            Check("its own book names work too, and Next goes on into the next chapter",
                bible.Passage?.Verses.Count == 1 && bible.Passage.Verses[0].Text.StartsWith("Ẹsẹ", StringComparison.Ordinal)
                && BibleCatalog.BuiltIn.Loaded(added.Id)?.After(bible.Passage.Verses[0].Ref) is { Chapter: 4, Verse: 1 });
            model.ClearAllCommand.Execute(null);

            var about = BibleAboutWindow.Make(panel);
            about.Show();
            await Delay(400);
            Save(about, "173-bibles-about-added");
            about.Close();

            // Remove: out of the pickers and the folder; the window falls back to the KJV.
            var removed = await MainViewModel.RemoveBibleAsync(added.Id);
            var gone = await Until(() => !panel.PickerIds(compare: false).Contains(added.Id) && bible.Translation.Id == "kjv", ok => ok, 5000);
            Check("Remove takes it out of the pickers and the PC's folder, and the KJV is chosen again",
                removed && gone && BibleCatalog.BuiltIn.Find(added.Id) is null && !File.Exists(Path.Combine(folder, added.File)));
            Check("built-in Bibles can't be removed", !await MainViewModel.RemoveBibleAsync("kjv") && BibleCatalog.BuiltIn.Find("kjv") is not null);
            added = null;
        }
        finally
        {
            panel?.Close();
            model.ClearAllCommand.Execute(null);
            if (added is not null) await MainViewModel.RemoveBibleAsync(added.Id);
            bible.Translation = BibleCatalog.BuiltIn.Find("kjv")!;
            bible.Compare = null;
            bible.BothOnSlides = false;
            if (themeBefore is not null) bible.ChooseTheme(themeBefore);
            try { Directory.Delete(Path.GetDirectoryName(source)!, recursive: true); } catch (IOException) { }
        }
    }

    // OpenLP's books.csv and verses.csv for a few books, Yoruba style. Made up; never a real translation.
    private static void WriteMadeUpYorubaBible(string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "books.csv"),
            "1,1,\"Genesisi\",\"Gen\"\n43,2,\"Johanu\",\"Joh\"\n44,2,\"Iṣe Awọn Aposteli\",\"Iṣe\"\n", new UTF8Encoding(true));
        File.WriteAllText(Path.Combine(folder, "verses.csv"),
            "\"Genesisi\",1,1,\" 1 Ìdánwò àkọ́kọ́.\"\n"
            + "\"Johanu\",3,15,\" 15 Ẹsẹ àdánwò karùndínlógún.\"\n"
            + $"\"Johanu\",3,16,\" 16 {BiblesSixteen}\"\n"
            + "\"Johanu\",3,17,\" 17 Ẹsẹ àdánwò kẹtàdínlógún.\"\n"
            + "\"Johanu\",4,1,\" 1 Orí kẹrin, ẹsẹ kìíní.\"\n"
            + "\"Iṣe Awọn Aposteli\",1,1,\" 1 Ìwé kejì.\"\n",
            new UTF8Encoding(false));
    }
}
