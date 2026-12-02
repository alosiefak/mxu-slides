using MxU.Slides.Core.Scripture;
using MxU.Slides.Core.Threading;
using MxU.Slides.Windows.Infrastructure;

namespace MxU.Slides.Windows.ViewModels;

// Adding Bibles from files (Phase 17): the Bible window's "Add a Bible…" and its About window's
// Remove call these, and so does the self-test, so it checks exactly what the buttons do.
public sealed partial class MainViewModel
{
    // The added Bibles' folder, read the first time the Bible tool is used (a few hundred bytes of JSON).
    private static readonly Lazy<AddedBibles> addedBibles = new(() =>
    {
        var store = new AddedBibles(AppPaths.BiblesDirectory, BibleCatalog.BuiltIn);
        store.Load();
        return store;
    });

    /// <summary>The Bibles added on this PC (they're in <see cref="BibleCatalog.BuiltIn"/> once this has been asked for).</summary>
    public static AddedBibles AddedBibles => addedBibles.Value;

    // Converting a Bible takes a second or two, so it has a thread of its own: below normal
    // priority, so a service running at the same time never feels it, and never the Bible thread,
    // so a search isn't held up behind it.
    private static readonly Lazy<WorkQueue> BibleImportThread = new(() => new WorkQueue("Bible import", ThreadPriority.BelowNormal));

    /// <summary>
    /// Reads a Bible file (or OpenLP's folder of two CSV files) off the UI thread. <paramref name="progress"/>
    /// hears how far it has got (0 to 1) on the UI thread. Throws with words for the operator when it can't.
    /// </summary>
    public static Task<ImportedBible> ReadBibleAsync(string path, IProgress<double>? progress = null, CancellationToken cancel = default) =>
        OnImportThread(() => BibleImport.Read(path, progress is null ? null : progress.Report, cancel));

    /// <summary>Keeps a Bible read by <see cref="ReadBibleAsync"/>; it's in both translation pickers when this finishes.</summary>
    public static Task<BibleTranslation> SaveBibleAsync(ImportedBible bible, string name, string abbreviation) =>
        OnImportThread(() => AddedBibles.Save(bible, name, abbreviation));

    /// <summary>Removes a Bible added on this PC (built-in ones can't be).</summary>
    public static Task<bool> RemoveBibleAsync(string id) => OnImportThread(() => AddedBibles.Remove(id));

    private static Task<T> OnImportThread<T>(Func<T> work)
    {
        _ = AddedBibles; // read the folder first (on the caller's thread, so the catalog is ready when the work starts)
        // Continuations run asynchronously: an awaiting UI method resumes on the UI thread.
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        BibleImportThread.Value.Async(() =>
        {
            try { done.SetResult(work()); }
            catch (OperationCanceledException) { done.SetCanceled(); }
            catch (Exception error) { done.SetException(error); }
        });
        return done.Task;
    }
}
