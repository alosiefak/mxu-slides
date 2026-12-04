using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using MxU.Slides.Core.Json;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Lyrics;
using MxU.Slides.Core.Model;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows.Infrastructure;

/// <summary>
/// Opening quickly with thousands of songs (Phase 18, HOW-IT-WORKS section 69). The church's
/// library grew to 4,356 songs and the app took 36 seconds to show anything at all.
/// <para>
/// This section makes a library of 3,000 made-up songs in a throwaway folder and starts a second
/// copy of the app on it, twice: once with no cache, once with the cache the first start wrote.
/// It times how soon the small opening window appears and how soon the main window is ready.
/// Then it puts 2,500 made-up songs into this copy's own library and times the two things an
/// operator does with a big library: showing every song in one list, and typing in the search box.
/// </para>
/// The words are nonsense made from a short list ("river lantern gentle…"): no real song is used.
/// </summary>
public sealed partial class SelfTest
{
    private const int BigLibrarySongs = 3000;
    private const int BigListSongs = 2500;

    private async Task BigLibraryCheck()
    {
        // The opening window itself, as it looks part way through.
        var opening = new OpeningWindow();
        opening.Show();
        opening.Report(2300, 4356);
        await Delay(400);
        Save(opening, "biglibrary-opening-window");
        Check($"the opening window counts the songs as they're read (\"{opening.StatusText}\")", opening.StatusText.Contains("2,300 of 4,356") || opening.StatusText.Contains("2300"));
        Check("a small library just says it's opening", OpeningWindow.Line(12, 40) == "Opening your library…");
        opening.Close();

        await BigLibraryStartCheck();
        await BigLibraryListCheck();
    }

    // MARK: Starting on a big library

    private async Task BigLibraryStartCheck()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), "MxU Slides self-test big library " + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var made = Stopwatch.StartNew();
            await Task.Run(() => MadeUpSongs.WriteLibrary(Path.Combine(sandbox, "data", "Library"), BigLibrarySongs));
            // The second copy keeps its screens to itself.
            await File.WriteAllTextAsync(Path.Combine(sandbox, "data", "settings.json"), "{ \"OutputsOnAtLaunch\": false }");
            report.AppendLine($"NOTE  made a library of {BigLibrarySongs:N0} made-up songs in {made.Elapsed.TotalSeconds:0.0} s");

            var first = await StartOnBigLibrary(sandbox, waitForCache: true);
            if (first is null) return;
            report.AppendLine($"NOTE  first start, no cache: opening window after {first.Window:0.0} s, main window ready after {first.Ready:0.0} s. {first.OpenedLine}");
            Check("the first start read every song from its file", first.FromCache == 0 && first.Documents >= BigLibrarySongs);
            Check("the first start wrote the library cache", first.CacheWritten && File.Exists(Path.Combine(sandbox, "local", "Cache", "library-documents.cache")));

            var second = await StartOnBigLibrary(sandbox, waitForCache: false);
            if (second is null) return;
            report.AppendLine($"NOTE  second start, with the cache: opening window after {second.Window:0.0} s, main window ready after {second.Ready:0.0} s. {second.OpenedLine}");
            Check($"the second start took every document from the cache ({second.FromCache:N0} of {second.Documents:N0})",
                second.Documents >= BigLibrarySongs && second.FromCache == second.Documents);
            // Generous limits: GitHub's test machine draws in software and is several times slower than a laptop.
            foreach (var (name, run) in new[] { ("first", first), ("second", second) })
            {
                Check($"the {name} start shows its opening window within 8 s ({run.Window:0.0} s)", run.Window < 8);
                Check($"the {name} start reads {BigLibrarySongs:N0} songs within 10 s ({run.ReadSeconds:0.0} s)", run.ReadSeconds < 10);
                Check($"the {name} start has its main window ready within 45 s ({run.Ready:0.0} s)", run.Ready < 45);
                Check($"the {name} start's opening window is up before the library is read", run.Window < run.Ready);
            }
        }
        finally
        {
            try { Directory.Delete(sandbox, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private sealed record BigStart(double Window, double Ready, double ReadSeconds, int Documents, int FromCache, bool CacheWritten, string OpenedLine);

    /// <summary>
    /// Starts a second copy of the app on the big library (its own data folders, so its own
    /// single-copy lock and log), reads how it went from its log, and closes it.
    /// </summary>
    private async Task<BigStart?> StartOnBigLibrary(string sandbox, bool waitForCache)
    {
        var local = Path.Combine(sandbox, "local");
        var logs = Path.Combine(local, "Logs");
        if (Directory.Exists(logs)) Directory.Delete(logs, recursive: true);
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        start.Environment["MXU_SLIDES_DATA"] = Path.Combine(sandbox, "data");
        start.Environment["MXU_SLIDES_LOCAL"] = local;
        var clock = Stopwatch.StartNew();
        using var copy = Process.Start(start);
        if (copy is null)
        {
            Check("a second copy of the app starts on the big library", false);
            return null;
        }
        try
        {
            double? windowAt = null, readyAt = null;
            var log = "";
            while (clock.Elapsed < TimeSpan.FromSeconds(120) && !copy.HasExited)
            {
                await Task.Delay(50);
                copy.Refresh();
                if (windowAt is null && copy.MainWindowHandle != IntPtr.Zero) windowAt = clock.Elapsed.TotalSeconds;
                log = ReadLog(logs);
                if (readyAt is null && log.Contains("Start-up took")) readyAt = clock.Elapsed.TotalSeconds;
                if (readyAt is not null && (!waitForCache || log.Contains("Library cache written") || clock.Elapsed.TotalSeconds > readyAt + 30)) break;
            }
            var opened = log.Split('\n').FirstOrDefault(l => l.Contains("Library opened:"))?.Trim() ?? "";
            Check($"the second copy of the app got its main window up{(readyAt is null ? ": " + Tail(log) : "")}", readyAt is not null && windowAt is not null);
            if (readyAt is null || windowAt is null || opened.Length == 0) return null;
            // "Library opened: 3,123 documents in 0.8 s (3,123 from this PC's cache); ready…"
            var words = opened[(opened.IndexOf("opened:", StringComparison.Ordinal) + 7)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int Whole(string text) => int.TryParse(new string(text.Where(char.IsAsciiDigit).ToArray()), out var n) ? n : -1;
            var seconds = double.TryParse(words.ElementAtOrDefault(3)?.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : 999;
            return new BigStart(windowAt.Value, readyAt.Value, seconds, Whole(words.ElementAtOrDefault(0) ?? ""), Whole(words.ElementAtOrDefault(5) ?? ""),
                log.Contains("Library cache written"), opened[opened.IndexOf("Library opened", StringComparison.Ordinal)..]);
        }
        finally
        {
            if (!copy.HasExited)
            {
                copy.CloseMainWindow();
                var closing = Stopwatch.StartNew();
                while (!copy.HasExited && closing.Elapsed < TimeSpan.FromSeconds(8)) await Task.Delay(100);
                if (!copy.HasExited) copy.Kill();
            }
        }

        static string Tail(string log) => log.Length > 400 ? log[^400..] : log;
    }

    /// <summary>The copy's log so far (it's still writing it).</summary>
    private static string ReadLog(string folder)
    {
        try
        {
            if (!Directory.Exists(folder) || Directory.EnumerateFiles(folder, "*.log").FirstOrDefault() is not { } file) return "";
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (IOException)
        {
            return "";
        }
    }

    // MARK: The list and the search box with thousands of songs

    private async Task BigLibraryListCheck()
    {
        var songs = MadeUpSongs.Make(BigListSongs, "selftest-big-").ToList();
        var saving = Stopwatch.StartNew();
        using (model.BatchOfChanges())
            await Task.Run(() => { foreach (var song in songs) model.Library.Save(song); });
        await Delay(800);
        // The app works these out in the background when it starts; these songs arrived afterwards.
        await Task.Run(model.Catalog.WarmSearch);
        report.AppendLine($"NOTE  saved {BigListSongs:N0} made-up songs into this library in {saving.Elapsed.TotalSeconds:0.0} s");
        try
        {
            using var watcher = new FreezeWatcher(window.Dispatcher, label: "the big library");
            async Task<double> Timed(Action action)
            {
                var asked = Stopwatch.GetTimestamp();
                action();
                // Until the list has been laid out and drawn, and a key pressed meanwhile would have been handled.
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                return Stopwatch.GetElapsedTime(asked).TotalMilliseconds;
            }

            var all = await Timed(() => model.LibraryShowsAll = true);
            Save(window, "biglibrary-all-songs");
            Check($"\"All songs\" lists every one of them ({model.LibraryItems.Count:N0})", model.LibraryItems.Count >= BigListSongs);
            Check($"\"All songs\" with {BigListSongs:N0} songs is on screen within a second ({all:0} ms)", all < 1000);

            var keys = new List<double>();
            const string typed = "gentle harbour";
            for (var length = 1; length <= typed.Length; length++)
            {
                var text = typed[..length];
                keys.Add(await Timed(() => model.LibrarySearch = text));
                await Task.Delay(40);
            }
            Save(window, "biglibrary-search");
            keys.Sort();
            Check($"searching {BigListSongs:N0} songs finds the made-up words ({model.LibraryStatus})", model.LibraryItems.Count > 0);
            Check($"each key typed into the search box is answered quickly (typical {keys[keys.Count / 2]:0} ms, slowest {keys[^1]:0} ms)",
                keys[keys.Count / 2] < 200 && keys[^1] < 500);
            var cleared = await Timed(() => model.LibrarySearch = "");
            Check($"clearing the search brings the list back within a second ({cleared:0} ms)", cleared < 1000);
            report.AppendLine($"NOTE  {watcher.Summary}");
            if (watcher.Stacks.Length > 0) await File.WriteAllTextAsync(Path.Combine(folder, "biglibrary-freezes.txt"), watcher.Stacks);
            Check($"the screen never freezes for half a second with {BigListSongs:N0} songs (longest {watcher.Longest:0} ms)", watcher.Longest < 500);
        }
        finally
        {
            model.LibrarySearch = "";
            model.LibraryShowsAll = false;
            using (model.BatchOfChanges())
                await Task.Run(() => { foreach (var song in songs) model.Library.Delete<Presentation>(song.Id); });
            await Delay(500);
        }
    }

    /// <summary>Songs with nonsense words, for a big library nobody minds losing.</summary>
    private static class MadeUpSongs
    {
        private static readonly string[] Words =
        [
            "river", "morning", "lantern", "harbour", "meadow", "candle", "anchor", "window", "garden", "thunder", "silver", "gentle",
            "bright", "quiet", "steady", "open", "rising", "wander", "gather", "carry", "above", "beside", "within", "forever",
            "again", "today", "the", "a", "my", "our", "and", "in",
        ];

        /// <summary>The same songs every time (the random numbers start from a fixed seed).</summary>
        public static IEnumerable<Presentation> Make(int count, string idPrefix)
        {
            var random = new Random(18);
            string Line() => string.Join(' ', Enumerable.Range(0, random.Next(4, 9)).Select(_ => Words[random.Next(Words.Length)]));
            for (var i = 0; i < count; i++)
            {
                var text = new StringBuilder();
                var verses = random.Next(3, 6);
                for (var verse = 1; verse <= verses; verse++)
                {
                    text.Append($"Verse {verse}\n{Line()}\n{Line()}\n{Line()}\n{Line()}\n\nChorus\n{Line()}\n{Line()}\n{Line()}\n{Line()}\n\n");
                }
                var name = $"Made-up song {i + 1:0000} {Words[random.Next(Words.Length)]}";
                var song = LyricTextImporter.MakePresentation(text.ToString(), name, id: $"{idPrefix}{i + 1:0000}", folder: i % 3 == 0 ? "Made-up hymns" : "Made-up songs");
                song.Name = name;
                song.PresentationKind = PresentationKind.Song;
                song.Ccli = new CCLIInfo { SongTitle = name, Author = "Nobody Real", Copyright = "Made up for a test" };
                yield return song;
            }
        }

        /// <summary>
        /// A whole library on disk: the starter content, then the songs written straight into its
        /// folder (the app's own save waits for the disk each time, which would take a minute here),
        /// dated a minute ago as files in a real library are (a file only seconds old isn't cached yet).
        /// </summary>
        public static void WriteLibrary(string root, int count)
        {
            var library = new LibraryStore(root);
            library.Load();
            LibrarySeeder.Seed(library);
            var old = DateTime.UtcNow.AddMinutes(-1);
            foreach (var song in Make(count, "big-"))
            {
                var path = library.DocumentPath(typeof(Presentation), song.Id);
                File.WriteAllBytes(path, MxuJson.SerializeToUtf8(song));
                File.SetLastWriteTimeUtc(path, old);
            }
            foreach (var file in Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories)) File.SetLastWriteTimeUtc(file, old);
        }
    }
}
