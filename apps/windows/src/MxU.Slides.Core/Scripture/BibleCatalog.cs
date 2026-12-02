using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using MxU.Slides.Core.Threading;

namespace MxU.Slides.Core.Scripture;

/// <summary>
/// The translations the app carries (KJV, WEB, ASV), and loading them. The texts are built into
/// MxU.Slides.Core.dll as embedded resources (see the .csproj), so they travel with the app and
/// its tests with nothing to install.
/// <para>
/// <b>Bibles added on this PC.</b> <see cref="Add"/> and <see cref="Remove"/> put a translation the
/// church has a file for (the Yoruba Bible, the NIV) beside the built-in ones, after them in the list;
/// <see cref="AddedBibles"/> does this from the PC's own data folder. An added one is read the
/// same way and behaves the same everywhere. <see cref="Changed"/> says the list changed.
/// </para>
/// <para>
/// <b>Bibles added on this PC.</b> <see cref="Add"/> and <see cref="Remove"/> put a translation the
/// church has a file for (the Yoruba Bible, the NIV) beside the built-in ones, after them in the list;
/// <see cref="AddedBibles"/> does this from the PC's own data folder. An added one is read the
/// same way and behaves the same everywhere. <see cref="Changed"/> says the list changed.
/// </para>
/// <para>
/// <b>Lazily, and off the UI thread.</b> Nothing is read until a translation is first asked for.
/// <see cref="LoadAsync"/> and <see cref="SearchAsync"/> do the work on the catalog's own thread
/// (a <see cref="WorkQueue"/> called "Bible"), never the UI thread and never .NET's shared thread
/// pool, so a search can't hold up the show. It runs at normal priority: the show's own threads run
/// above normal and come first, while the operator waiting for a verse doesn't queue behind every
/// other busy thread on the PC. Their tasks finish on that
/// thread and an <c>await</c> on the UI thread carries on there. Each translation is read once:
/// about a tenth of a second and ~10 MB; its search index, built on the first search, about as much again.
/// </para>
/// Windows only.
/// </summary>
public sealed class BibleCatalog
{
    private static readonly Lazy<BibleCatalog> builtIn = new(() => FromAssembly(typeof(BibleCatalog).Assembly));

    /// <summary>The app's catalog: the translations built into the app, plus any added on this PC.</summary>
    public static BibleCatalog BuiltIn => builtIn.Value;

    private readonly Func<BibleTranslation, Stream> open;
    private readonly Lock gate = new();
    private readonly int builtInCount;
    private readonly Dictionary<string, Func<Stream>> addedFiles = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<BibleTranslation> translations;
    private readonly Dictionary<string, Lazy<Bible>> bibles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Lazy<BibleSearch>> indexes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lazy<WorkQueue> worker = new(() => new WorkQueue("Bible", ThreadPriority.Normal));

    /// <param name="open">Opens a translation's data file (gzip'd).</param>
    public BibleCatalog(IReadOnlyList<BibleTranslation> translations, Func<BibleTranslation, Stream> open)
    {
        this.translations = [.. translations];
        builtInCount = translations.Count;
        this.open = open;
    }

    /// <summary>Every translation: the built-in ones, then those added on this PC. A fresh list after each change.</summary>
    public IReadOnlyList<BibleTranslation> Translations
    {
        get { lock (gate) return translations; }
    }

    /// <summary>Raised (on whichever thread made the change) when a translation is added or removed.</summary>
    public event Action? Changed;

    /// <summary>True for the translations built into the app (they can't be removed).</summary>
    public bool IsBuiltIn(string id)
    {
        lock (gate) return translations.Take(builtInCount).Any(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Adds a translation (or replaces an added one with the same id). <paramref name="openFile"/>
    /// opens its data file, gzip'd like the built-in ones.
    /// </summary>
    public void Add(BibleTranslation translation, Func<Stream> openFile)
    {
        lock (gate)
        {
            if (translations.Take(builtInCount).Any(t => string.Equals(t.Id, translation.Id, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException($"“{translation.Id}” is built in.", nameof(translation));
            Forget(translation.Id);
            addedFiles[translation.Id] = openFile;
            translations = [.. translations.Where(t => !string.Equals(t.Id, translation.Id, StringComparison.OrdinalIgnoreCase)), translation];
        }
        Changed?.Invoke();
    }

    /// <summary>Takes an added translation out of the list and out of memory. False for a built-in one or one not there.</summary>
    public bool Remove(string id)
    {
        lock (gate)
        {
            if (!addedFiles.Remove(id)) return false;
            Forget(id);
            translations = [.. translations.Where(t => !string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase))];
        }
        Changed?.Invoke();
        return true;
    }

    // Drops a translation's text and search index from memory (called holding the gate).
    private void Forget(string id)
    {
        bibles.Remove(id);
        indexes.Remove(id);
    }

    /// <summary>The first listed (the KJV).</summary>
    public BibleTranslation Default => Translations[0];

    /// <summary>A translation by its id ("kjv") or abbreviation ("KJV"), or null.</summary>
    public BibleTranslation? Find(string? idOrAbbreviation) =>
        idOrAbbreviation is null ? null
            : Translations.FirstOrDefault(t => string.Equals(t.Id, idOrAbbreviation, StringComparison.OrdinalIgnoreCase)
                || string.Equals(t.Abbreviation, idOrAbbreviation, StringComparison.OrdinalIgnoreCase));

    /// <summary>The translation if it's already in memory, else null (never loads).</summary>
    public Bible? Loaded(string id)
    {
        lock (gate) return bibles.TryGetValue(id, out var lazy) && lazy.IsValueCreated ? lazy.Value : null;
    }

    /// <summary>Every translation already in memory.</summary>
    public IReadOnlyList<Bible> AllLoaded() => [.. Translations.Select(t => Loaded(t.Id)).OfType<Bible>()];

    /// <summary>
    /// Reads a translation now, on the calling thread (once; later calls return the same one).
    /// The app calls <see cref="LoadAsync"/>; tests and the Bible thread call this.
    /// </summary>
    public Bible Load(string id) => Entry(bibles, id, t => () =>
    {
        using var stream = Open(t);
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        return Bible.Read(t, reader);
    }).Value;

    /// <summary>The translation's search index, built the first time (on the calling thread).</summary>
    public BibleSearch Index(string id) => Entry(indexes, id, t => () => BibleSearch.Build(Load(t.Id))).Value;

    /// <summary>Reads a translation on the Bible thread.</summary>
    public Task<Bible> LoadAsync(string id) => Loaded(id) is { } ready ? Task.FromResult(ready) : OnWorker(() => Load(id));

    /// <summary>Searches a translation on the Bible thread (loading it, and building its index, the first time).</summary>
    public Task<IReadOnlyList<SearchHit>> SearchAsync(string id, string query, int limit = 50, CancellationToken cancel = default) =>
        OnWorker(() =>
        {
            cancel.ThrowIfCancellationRequested();
            return Index(id).Search(query, limit, cancel);
        }, cancel);

    /// <summary>Loads a translation and builds its index in the background, so the first search is instant.</summary>
    public void Warm(string id) => worker.Value.Async(() => Index(id));

    private Task<T> OnWorker<T>(Func<T> work, CancellationToken cancel = default)
    {
        // Continuations run asynchronously: an awaiting UI method resumes on the UI thread, not on this one.
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        worker.Value.Async(() =>
        {
            if (cancel.IsCancellationRequested)
            {
                done.TrySetCanceled(cancel);
                return;
            }
            try { done.TrySetResult(work()); }
            catch (OperationCanceledException) { done.TrySetCanceled(cancel); }
            catch (Exception error) { done.TrySetException(error); }
        });
        return done.Task;
    }

    private Stream Open(BibleTranslation translation)
    {
        Func<Stream>? added;
        lock (gate) added = addedFiles.GetValueOrDefault(translation.Id);
        return added is not null ? added() : open(translation);
    }

    // One Lazy per translation, so two threads asking at once read it once.
    private Lazy<T> Entry<T>(Dictionary<string, Lazy<T>> table, string id, Func<BibleTranslation, Func<T>> make)
    {
        var translation = Find(id) ?? throw new ArgumentException($"No translation “{id}”.", nameof(id));
        lock (gate)
        {
            if (!table.TryGetValue(translation.Id, out var entry))
                table[translation.Id] = entry = new Lazy<T>(make(translation), LazyThreadSafetyMode.ExecutionAndPublication);
            return entry;
        }
    }

    // MARK: Built in

    private const string ResourcePrefix = "Bibles/";

    /// <summary>The catalog built into an assembly: <c>Bibles/bibles.json</c> and one <c>Bibles/&lt;id&gt;.tsv.gz</c> each.</summary>
    public static BibleCatalog FromAssembly(Assembly assembly)
    {
        using var manifest = assembly.GetManifestResourceStream(ResourcePrefix + "bibles.json")
            ?? throw new InvalidOperationException("The Bible manifest isn't built into the app.");
        var translations = JsonSerializer.Deserialize<List<BibleTranslation>>(manifest) ?? [];
        return new BibleCatalog(translations, t => assembly.GetManifestResourceStream(ResourcePrefix + t.File)
            ?? throw new FileNotFoundException($"The {t.Abbreviation} text isn't built into the app.", t.File));
    }
}
