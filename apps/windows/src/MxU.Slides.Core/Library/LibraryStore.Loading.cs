using System.Diagnostics;
using MxU.Slides.Core.Json;
using MxU.Slides.Core.Model;

namespace MxU.Slides.Core.Library;

// Opening the library: every document read into memory. With a few dozen songs anything works.
// With thousands, two things matter (HOW-IT-WORKS section 69):
//   1. opening thousands of small files is slow on a PC that has just been switched on, so the
//      files' bytes come from one cache file when they haven't changed (LibraryDocumentCache.cs);
//   2. turning JSON into documents is work for the processor, so every core does a share of it.
public sealed partial class LibraryStore
{
    /// <summary>How the last <see cref="Load"/> went, for the log: how many documents, how many came from the cache, how long.</summary>
    public sealed record LoadSummary(int Documents, int FromCache, TimeSpan Took);

    /// <summary>
    /// Where this PC keeps its copy of the document files (set by the app, to a file in its local
    /// data folder; null in tests and tools that don't want one). Never inside the library.
    /// </summary>
    public string? DocumentCacheFile { get; set; }

    public LoadSummary? LastLoad { get; private set; }

    // What the cache should hold after the last Load, when that differs from what it holds now.
    private List<LibraryDocumentCache.Entry>? cacheToSave;

    /// <summary>
    /// A file written in the last few seconds isn't cached yet. Some disks (a USB stick formatted
    /// FAT or exFAT) only note the time to the nearest two seconds, so a file saved twice in one
    /// moment could keep its size and time and still be different. A file this new is read from
    /// the disk this time, and cached at a later start.
    /// </summary>
    internal static readonly TimeSpan TooNewToCache = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Reads every document. <paramref name="progress"/> is told (done, total) as it goes, from
    /// whichever thread finished a file: the app's opening window shows it.
    /// </summary>
    public void Load(Action<int, int>? progress = null)
    {
        var watch = Stopwatch.StartNew();
        Directory.CreateDirectory(Root);
        var manifest = Path.Combine(Root, ManifestFileName);
        IsNew = !File.Exists(manifest);
        if (IsNew)
            AtomicWrite(manifest, MxuJson.SerializeToUtf8(new LibraryManifest
            {
                LibraryId = NewId(),
                CreatedAt = DateTimeOffset.Now,
                SchemaVersion = SchemaInfo.SchemaVersion,
            }));

        lock (gate)
        {
            loadProblems.Clear();
            cacheToSave = null;

            // 1. List the folders. A listing gives each file's size and time without opening it.
            var files = new List<(Type Type, string Folder, FileInfo File)>();
            foreach (var (type, folder) in Folders)
            {
                var directory = Path.Combine(Root, folder);
                Directory.CreateDirectory(directory);
                documents[type].Clear();
                foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*.json")) files.Add((type, folder, file));
            }

            // 2. Get each file's bytes (from the cache when the file is as it was, else from the
            //    disk) and make its document, on every core at once.
            var cache = DocumentCacheFile is { } cacheFile ? LibraryDocumentCache.Read(cacheFile, Root) : null;
            var read = new (ILibraryDocument? Document, ReadOnlyMemory<byte> Bytes, bool Cached)[files.Count];
            var done = 0;
            Parallel.For(0, files.Count, i =>
            {
                var (type, folder, file) = files[i];
                try
                {
                    var bytes = default(ReadOnlyMemory<byte>);
                    var cached = cache is not null && cache.TryGet(folder, file.Name, file.Length, file.LastWriteTimeUtc.Ticks, out bytes);
                    if (!cached) bytes = File.ReadAllBytes(file.FullName);
                    read[i] = (Parse(type, bytes.Span), bytes, cached);
                }
                catch (Exception)
                {
                    // Left empty: step 3 tries this file again on its own, with the .bak and quarantine.
                }
                progress?.Invoke(Interlocked.Increment(ref done), files.Count);
            });

            // 3. Put them in, in the order the folders listed them. A file that couldn't be read
            //    goes the careful way (TryRead), from the disk, one at a time.
            var toCache = new List<LibraryDocumentCache.Entry>(files.Count);
            var fromCache = 0;
            var newest = DateTime.UtcNow - TooNewToCache;
            for (var i = 0; i < files.Count; i++)
            {
                var (type, folder, file) = files[i];
                var document = read[i].Document ?? TryRead(type, file.FullName);
                if (document is null) continue;
                documents[type][document.Id] = document;
                if (read[i].Document is null) continue;
                if (read[i].Cached) fromCache++;
                if (file.LastWriteTimeUtc < newest)
                    toCache.Add(new LibraryDocumentCache.Entry(folder, file.Name, file.Length, file.LastWriteTimeUtc.Ticks, read[i].Bytes));
            }

            // The cache needs writing again when a file was read from the disk, or it holds a file that's gone.
            var stale = cache is null || cache.Count != toCache.Count || fromCache != toCache.Count;
            if (DocumentCacheFile is not null && stale) cacheToSave = toCache;
            LastLoad = new LoadSummary(documents.Values.Sum(bucket => bucket.Count), fromCache, watch.Elapsed);
        }
        Directory.CreateDirectory(BlobDirectory);
    }

    /// <summary>
    /// Writes the document cache when the last <see cref="Load"/> found it out of date (the app
    /// calls this once the window is up, on a background thread). True when a cache was written.
    /// A cache that can't be written is no loss: the next start reads the files again.
    /// </summary>
    public bool SaveDocumentCache()
    {
        List<LibraryDocumentCache.Entry>? entries;
        lock (gate)
        {
            entries = cacheToSave;
            cacheToSave = null;
        }
        if (entries is null || DocumentCacheFile is not { } file) return false;
        try
        {
            LibraryDocumentCache.Write(file, Root, entries);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
