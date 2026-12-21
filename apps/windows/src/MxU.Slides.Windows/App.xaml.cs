using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using MxU.Slides.Core.Library;
using MxU.Slides.Windows.Infrastructure;
using MxU.Slides.Windows.ViewModels;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows;

public partial class App : Application
{
    private Mutex? singleInstance;

    /// <summary>True when the previous run ended without a clean shutdown (crash, power cut, killed).</summary>
    public static bool RecoveredFromCrash { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Started as the scripture spotter's speech recognizer (no window, no library): do that and go.
        if (MxU.Slides.Assistant.Spotting.SpeechWorker.RunIfAsked(e.Args)) Environment.Exit(0);
        // Started as the updater (--apply-update): only its small window, no library (Infrastructure/AppUpdates.cs).
        if (AppUpdates.RunApplierIfAsked(this, e.Args)) return;
        // A self-test runs only on a throwaway library (Infrastructure/AppStartup.cs).
        if (AppStartup.RefusesUnsafeSelfTest(e.Args))
        {
            Shutdown(3);
            return;
        }

        // One copy per data folder: two copies writing one library would fight, but a self-test
        // (on its own throwaway folders) can run beside the real app, and the other way round.
        singleInstance = new Mutex(true, InstanceName(), out var isFirst);
        if (!isFirst)
        {
            // A second copy (a .mxuslides double-clicked in Explorer) hands its files to the running one and goes.
            // A self-test never waits on a dialog nobody will answer.
            if (SelfTest.FolderFromArgs(e.Args) is null && !AppStartup.HandedToRunningCopy(InstanceName(), e.Args))
                MessageBox.Show("MxU Slides is already running.", "MxU Slides", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(2);
            return;
        }

        DispatcherUnhandledException += OnUiException;
        DarkTitleBars.Install(); // Every window's title bar dark, like the rest of the app (Views/DarkTitleBars.cs).
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Log.Error("Fatal error", args.ExceptionObject as Exception);
            Log.Flush();
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Background task failed", args.Exception);
            args.SetObserved();
        };

        Directory.CreateDirectory(AppPaths.LocalRoot);
        RecoveredFromCrash = File.Exists(AppPaths.RunningMarker);
        File.WriteAllText(AppPaths.RunningMarker, DateTime.Now.ToString("O"));
        Log.Info($"MxU Slides {AppUpdates.ThisVersion} starting{(RecoveredFromCrash ? " after an unexpected exit" : "")}");

        // The small "Opening your library…" window goes up now, before the library is read:
        // a start-up must never be a silent wait (Views/OpeningWindow.cs).
        var opening = new OpeningWindow();
        opening.Show();
        _ = OpenAsync(e, opening, Stopwatch.StartNew());
    }

    /// <summary>
    /// The rest of starting up. The library is read on another thread (thousands of songs take a
    /// while on a PC that has just been switched on) while the opening window shows how far it has
    /// got; then the main window is built on this, the UI thread, and takes over.
    /// </summary>
    private async Task OpenAsync(StartupEventArgs e, OpeningWindow opening, Stopwatch clock)
    {
        try
        {
            var settings = AppSettings.Load();
            LibraryStore library;
            try
            {
                library = await Task.Run(() => ReadLibrary(settings, opening.Report));
            }
            catch (Exception ex)
            {
                Log.Error("Could not open the library", ex);
                MessageBox.Show($"MxU Slides could not open its library at\n{settings.LibraryPath}\n\n{ex.Message}",
                    "MxU Slides", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
                return;
            }
            if (Dispatcher.HasShutdownStarted) return; // the opening window was closed (Alt+F4) while the library was read

            var read = library.LastLoad!;
            // (Invariant: the self-test's BigLibrary section reads these numbers back from the log.)
            Log.Info(FormattableString.Invariant($"Library opened: {read.Documents:N0} documents in {read.Took.TotalSeconds:0.0} s ({read.FromCache:N0} from this PC's cache); ready to build the window {clock.Elapsed.TotalSeconds:0.0} s after starting"));
            opening.Say("Getting the screens ready…");
            // Let that line be drawn before the UI thread gets busy building the main window.
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);

            FinishLibrary(library);
            var model = new MainViewModel(library, settings, AppSession.Load());
            var window = new MainWindow(model);
            MainWindow = window; // before the opening window closes: the app ends when its main window does
            if (SelfTest.FolderFromArgs(e.Args) is { } testFolder)
            {
                // Hooked before Show: a window raises Loaded during Show itself.
                // Once only: WPF raises ContentRendered again whenever the window's Content is replaced
                // (Volunteer mode swaps it), which used to start a second self-test on top of the first.
                var started = false;
                window.ContentRendered += async (_, _) =>
                {
                    if (started) return;
                    started = true;
                    await new SelfTest(window, model, testFolder).RunAsync();
                    window.ForceClose();
                };
            }
            window.Show();
            opening.Close();
            Log.Info(FormattableString.Invariant($"Start-up took {clock.Elapsed.TotalSeconds:0.0} s"));
            // The hang watch, files from Explorer, automatic backups and the welcome guide (Infrastructure/AppStartup.cs).
            AppStartup.AfterWindow(window, model, e.Args, InstanceName());
            // Now that nothing is waiting on it: bring this PC's copy of the document files up to date.
            LibraryChores.Queue.Async(() =>
            {
                if (library.SaveDocumentCache()) Log.Info("Library cache written for the next start");
            });
        }
        catch (Exception ex)
        {
            // Without a main window the app would linger invisibly; say what happened and quit.
            Log.Error("Could not open the main window", ex);
            Log.Flush();
            MessageBox.Show($"MxU Slides couldn't start: {ex.Message}\n\nDetails are in the log:\n{Log.CurrentFile}",
                "MxU Slides", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    /// <summary>The single-copy lock's name, from this copy's data folder (its settings and logs).</summary>
    private static string InstanceName()
    {
        var folder = Path.GetFullPath(AppPaths.LocalRoot).TrimEnd('\\').ToUpperInvariant();
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(folder)))[..16];
        return $@"Local\MxU.Slides.Windows.SingleInstance.{hash}";
    }

    /// <summary>This PC's copy of the library's document files (Core/Library/LibraryDocumentCache.cs). Safe to delete.</summary>
    public static string DocumentCacheFile => Path.Combine(AppPaths.LocalRoot, "Cache", "library-documents.cache");

    /// <summary>Reads the library and tops up its starter content. Runs off the UI thread: nothing here touches a window.</summary>
    private static LibraryStore ReadLibrary(AppSettings settings, Action<int, int> progress)
    {
        var library = new LibraryStore(settings.LibraryPath)
        {
            Prober = new Broadcast.Media.MediaImportProbe(),
            DocumentCacheFile = DocumentCacheFile,
        };
        library.Load(progress);
        if (library.IsNew || library.Count<Core.Model.Theme>() == 0) LibrarySeeder.Seed(library);
        else LibrarySeeder.RefreshStarterPacks(library);
        return library;
    }

    /// <summary>What a freshly read library still needs from the UI thread: pictures drawn with WPF, and fonts.</summary>
    private static void FinishLibrary(LibraryStore library)
    {
        if (library.IsNew) StarterBackgrounds.AddTo(library);
        // The library's own fonts (decks' embedded fonts, and the ones the app ships), loaded for drawing as the Mac does at launch.
        BundledFonts.AddTo(library.Root, BundledFonts.ShippedFolder);
        Rendering.FontMap.ActivateStored(library.Root);
        // Kinetic builds on theme lyrics (lines rising in turn) are Windows extras beside the themes.
        Core.Animation.KineticText.BuildFor = new KineticExtras(library.Extras).For;
        foreach (var problem in library.LoadProblems) Log.Warn($"Library: {problem}");
        // Backups are made once the window is up, off the UI thread (MainViewModel.Backup.cs).
    }

    private void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Keep the show running: log it, tell the operator, carry on.
        Log.Error("Unhandled UI error", e.Exception);
        e.Handled = true;
        (MainWindow as MainWindow)?.ShowProblem($"Something went wrong: {e.Exception.Message}. The show is still running; details are in the log.");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Info("MxU Slides exiting cleanly");
        try
        {
            File.Delete(AppPaths.RunningMarker);
        }
        catch
        {
        }
        Log.Flush();
        singleInstance?.Dispose();
        base.OnExit(e);
    }
}
