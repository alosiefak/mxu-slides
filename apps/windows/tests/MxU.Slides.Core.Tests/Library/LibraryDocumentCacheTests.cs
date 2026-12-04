using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;

namespace MxU.Slides.Core.Tests.Library;

/// <summary>
/// The document cache (Phase 18): one file on this PC holding a copy of every document file, so a
/// library of thousands of songs opens by reading one file. The rule these tests hold it to: the
/// library that opens is always what the document files say, whatever the cache holds.
/// </summary>
public sealed class LibraryDocumentCacheTests : ScratchFolderTest
{
    private string CacheFile => PathFor(Path.Combine("local", "library-documents.cache"));

    private static Presentation Song(string id, string name) => new() { Id = id, Name = name, PresentationKind = PresentationKind.Song, ThemeId = "" };

    /// <summary>A library with three songs, written a minute ago (a file only seconds old isn't cached yet).</summary>
    private string ThreeSongs()
    {
        var library = NewLibrary();
        library.Save(Song("a", "Alpha"));
        library.Save(Song("b", "Bravo"));
        library.Save(Song("c", "Charlie"));
        foreach (var id in new[] { "a", "b", "c" }) Age(library.DocumentPath(typeof(Presentation), id), minutes: 1);
        return library.Root;
    }

    private static void Age(string file, double minutes) => File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-minutes));

    private LibraryStore Open(string root, bool saveCache = true)
    {
        var library = new LibraryStore(root) { DocumentCacheFile = CacheFile };
        library.Load();
        if (saveCache) library.SaveDocumentCache();
        return library;
    }

    private static string[] Names(LibraryStore library) => [.. library.All<Presentation>().Select(p => p.Name)];

    [Fact]
    public void TheSecondOpeningComesFromTheCache()
    {
        var root = ThreeSongs();
        var first = new LibraryStore(root) { DocumentCacheFile = CacheFile };
        first.Load();
        Assert.Equal(0, first.LastLoad!.FromCache);
        Assert.Equal(3, first.LastLoad.Documents);
        Assert.True(first.SaveDocumentCache());
        Assert.False(first.SaveDocumentCache(), "written once");

        var second = new LibraryStore(root) { DocumentCacheFile = CacheFile };
        second.Load();
        Assert.Equal(3, second.LastLoad!.FromCache);
        Assert.Equal(["Alpha", "Bravo", "Charlie"], Names(second));
        Assert.False(second.SaveDocumentCache(), "nothing changed, so the cache is left alone");
    }

    [Fact]
    public void TheCacheIsReallyUsed()
    {
        // Proof that the bytes come from the cache: a cache written with other words in it, for
        // files of the same size and time, is believed. (Nothing but this test makes such a cache.)
        var root = ThreeSongs();
        Open(root);
        var file = new FileInfo(Path.Combine(root, "Presentations", "a.json"));
        var other = MxU.Slides.Core.Json.MxuJson.SerializeToUtf8(Song("a", "From the cache"));
        LibraryDocumentCache.Write(CacheFile, root, [new("Presentations", "a.json", file.Length, file.LastWriteTimeUtc.Ticks, other)]);
        Assert.Contains("From the cache", Names(Open(root, saveCache: false)));
    }

    [Fact]
    public void AChangedFileIsReadFromTheDisk()
    {
        var root = ThreeSongs();
        Open(root);
        // Changed by something other than this app (library sync, a restore, a copy from another PC).
        var path = Path.Combine(root, "Presentations", "b.json");
        File.WriteAllBytes(path, MxU.Slides.Core.Json.MxuJson.SerializeToUtf8(Song("b", "Bravo, changed")));
        Age(path, minutes: 0.5);

        var library = new LibraryStore(root) { DocumentCacheFile = CacheFile };
        library.Load();
        Assert.Equal(["Alpha", "Bravo, changed", "Charlie"], Names(library));
        Assert.Equal(2, library.LastLoad!.FromCache);
        Assert.True(library.SaveDocumentCache(), "the cache is brought up to date");
        Assert.Equal(3, Open(root).LastLoad!.FromCache);
    }

    [Fact]
    public void AFileOfTheSameSizeWithANewTimeIsReadFromTheDisk()
    {
        var root = ThreeSongs();
        Open(root);
        var path = Path.Combine(root, "Presentations", "a.json");
        File.WriteAllBytes(path, MxU.Slides.Core.Json.MxuJson.SerializeToUtf8(Song("a", "Omega")));
        Age(path, minutes: 0.5);
        Assert.Equal(["Bravo", "Charlie", "Omega"], Names(Open(root)));
    }

    [Fact]
    public void AFileOfADifferentSizeWithTheSameTimeIsReadFromTheDisk()
    {
        var root = ThreeSongs();
        Open(root);
        var path = Path.Combine(root, "Presentations", "a.json");
        var time = File.GetLastWriteTimeUtc(path);
        File.WriteAllBytes(path, MxU.Slides.Core.Json.MxuJson.SerializeToUtf8(Song("a", "A much longer name")));
        File.SetLastWriteTimeUtc(path, time);
        Assert.Contains("A much longer name", Names(Open(root)));
    }

    [Fact]
    public void AnAddedFileIsNoticed()
    {
        var root = ThreeSongs();
        var library = Open(root);
        library.Save(Song("d", "Delta"));
        Age(library.DocumentPath(typeof(Presentation), "d"), minutes: 1);

        var again = new LibraryStore(root) { DocumentCacheFile = CacheFile };
        again.Load();
        Assert.Equal(["Alpha", "Bravo", "Charlie", "Delta"], Names(again));
        Assert.Equal(3, again.LastLoad!.FromCache);
        Assert.True(again.SaveDocumentCache());
        Assert.Equal(4, Open(root).LastLoad!.FromCache);
    }

    [Fact]
    public void ADeletedFileIsGoneEvenThoughTheCacheHasIt()
    {
        var root = ThreeSongs();
        var library = Open(root);
        library.Delete<Presentation>("b");

        var again = new LibraryStore(root) { DocumentCacheFile = CacheFile };
        again.Load();
        Assert.Equal(["Alpha", "Charlie"], Names(again));
        Assert.True(again.SaveDocumentCache(), "the cache drops the deleted file");
        Assert.Equal(2, LibraryDocumentCache.Read(CacheFile, root)!.Count);
    }

    [Fact]
    public void AFileOnlySecondsOldIsNotCachedYet()
    {
        var root = ThreeSongs();
        var library = Open(root);
        library.Save(Song("d", "Delta")); // just now
        Open(root);
        var again = Open(root);
        Assert.Equal(3, again.LastLoad!.FromCache);
        Assert.Equal(4, again.LastLoad.Documents);
        Assert.False(LibraryDocumentCache.Read(CacheFile, root)!.Has("Presentations", "d.json"));
    }

    [Theory]
    [InlineData("flip")]
    [InlineData("cut")]
    [InlineData("empty")]
    [InlineData("rubbish")]
    public void ADamagedCacheIsIgnored(string damage)
    {
        var root = ThreeSongs();
        Open(root);
        var bytes = File.ReadAllBytes(CacheFile);
        switch (damage)
        {
            case "flip": bytes[bytes.Length / 2] ^= 0x20; break;
            case "cut": bytes = bytes[..(bytes.Length / 2)]; break;
            case "empty": bytes = []; break;
            default: bytes = "not a cache at all, but long enough to hold a checksum"u8.ToArray(); break;
        }
        File.WriteAllBytes(CacheFile, bytes);
        Assert.Null(LibraryDocumentCache.Read(CacheFile, root));

        var library = new LibraryStore(root) { DocumentCacheFile = CacheFile };
        library.Load();
        Assert.Equal(["Alpha", "Bravo", "Charlie"], Names(library));
        Assert.Equal(0, library.LastLoad!.FromCache);
        Assert.True(library.SaveDocumentCache(), "and a good one is written in its place");
        Assert.Equal(3, Open(root).LastLoad!.FromCache);
    }

    [Fact]
    public void ACacheMadeForAnotherLibraryIsIgnored()
    {
        var root = ThreeSongs();
        Open(root);
        var copy = PathFor("moved library");
        Directory.CreateDirectory(copy);
        Assert.Null(LibraryDocumentCache.Read(CacheFile, copy));
        Assert.NotNull(LibraryDocumentCache.Read(CacheFile, root + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void ADamagedDocumentStillFallsBackToItsPreviousVersion()
    {
        var root = ThreeSongs();
        var library = Open(root);
        library.Save(Song("a", "Alpha, second version")); // keeps the first as a.json.bak
        var path = library.DocumentPath(typeof(Presentation), "a");
        Age(path, minutes: 1);
        Open(root);
        File.WriteAllText(path, "{ this is not a document");
        Age(path, minutes: 0.5);

        var again = Open(root);
        Assert.Equal(["Alpha", "Bravo", "Charlie"], Names(again));
        Assert.Single(again.LoadProblems);
    }

    [Fact]
    public void WithoutACacheFileNothingIsWritten()
    {
        var root = ThreeSongs();
        var library = new LibraryStore(root);
        library.Load();
        Assert.False(library.SaveDocumentCache());
        Assert.Equal(["Alpha", "Bravo", "Charlie"], Names(library));
    }

    [Fact]
    public void ProgressCountsEveryFile()
    {
        var root = ThreeSongs();
        var seen = new System.Collections.Concurrent.ConcurrentBag<(int Done, int Total)>();
        var library = new LibraryStore(root);
        library.Load((done, total) => seen.Add((done, total)));
        var total = seen.First().Total;
        Assert.True(total >= 3);
        Assert.All(seen, s => Assert.Equal(total, s.Total));
        Assert.Equal(Enumerable.Range(1, total), seen.Select(s => s.Done).Order());
    }

    [Fact]
    public void ManyDocumentsOpenTheSameWithAndWithoutTheCache()
    {
        var library = NewLibrary();
        LibrarySeeder.Seed(library, new DateOnly(2026, 12, 6));
        for (var i = 0; i < 300; i++) library.Save(Song($"song-{i:000}", $"Song {i:000}"));
        foreach (var file in Directory.EnumerateFiles(library.Root, "*.json", SearchOption.AllDirectories)) Age(file, minutes: 1);

        var plain = new LibraryStore(library.Root);
        plain.Load();
        Open(library.Root);
        var cached = Open(library.Root);
        Assert.Equal(cached.LastLoad!.Documents, cached.LastLoad.FromCache);
        Assert.Equal(Json<Presentation>(plain), Json<Presentation>(cached));
        Assert.Equal(Json<Theme>(plain), Json<Theme>(cached));
        Assert.Equal(Json<Overlay>(plain), Json<Overlay>(cached));
        Assert.Equal(Json<Service>(plain), Json<Service>(cached));
        Assert.Equal(Json<ConfidenceLayout>(plain), Json<ConfidenceLayout>(cached));
        Assert.True(Json<Presentation>(cached).Length >= 300 && Json<Theme>(cached).Length > 0);

        static string[] Json<T>(LibraryStore store) where T : class, ILibraryDocument =>
            [.. store.All<T>().OrderBy(d => d.Id, StringComparer.Ordinal).Select(d => System.Text.Encoding.UTF8.GetString(MxU.Slides.Core.Json.MxuJson.SerializeToUtf8(d)))];
    }
}
