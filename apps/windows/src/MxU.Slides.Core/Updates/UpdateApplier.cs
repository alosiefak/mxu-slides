using System.IO.Compression;

namespace MxU.Slides.Core.Updates;

/// <summary>
/// Putting a new version in place of the installed one, and back again if it doesn't start.
/// The install folder is never edited in place. The new version is unpacked beside it
/// ("MxU Slides.new"); then, once the old app has closed, the install is renamed to
/// "MxU Slides.previous" and the new folder renamed into its place: two renames, each all or
/// nothing. Files the old install had that the new one doesn't (Whisper's Models folder, which
/// isn't in the zip, and anything the church added) are moved across. If the new version doesn't
/// say "started OK" in time, the same steps run backwards.
/// </summary>
public static class UpdateApplier
{
    public const string ExeName = "MxUSlides.exe";

    /// <summary>The marker the new version writes once its window is up (in the Updates folder).</summary>
    public const string StartedMarker = "started-ok.txt";

    public static string StagingFor(string install) => Trim(install) + ".new";

    public static string PreviousFor(string install) => Trim(install) + ".previous";

    /// <summary>
    /// Unpacks a downloaded zip into the staging folder beside the install (any old staging
    /// folder is cleared first) and checks the app is in it. Returns the staging folder.
    /// </summary>
    public static string Stage(string zip, string install)
    {
        var staging = StagingFor(install);
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        Directory.CreateDirectory(staging);
        try
        {
            // ExtractToDirectory refuses entries that would land outside the folder ("..\..\x").
            ZipFile.ExtractToDirectory(zip, staging);
            if (!File.Exists(Path.Combine(staging, ExeName)))
                throw new UpdateException($"The download has no {ExeName} in it, so it wasn't installed.");
            return staging;
        }
        catch
        {
            TryDelete(staging);
            throw;
        }
    }

    /// <summary>
    /// The paths (relative to the install) to carry over from the old install into the new one:
    /// every file or folder the old one has and the new one doesn't. Inside a folder both have,
    /// it looks deeper, so a font added to Fonts\ comes across too. Names compare as Windows does,
    /// ignoring case.
    /// </summary>
    public static IReadOnlyList<string> CarryOver(string oldRoot, string newRoot)
    {
        var found = new List<string>();
        Walk("");
        return found;

        void Walk(string relative)
        {
            var oldDir = Path.Combine(oldRoot, relative);
            var newDir = Path.Combine(newRoot, relative);
            foreach (var entry in new DirectoryInfo(oldDir).EnumerateFileSystemInfos())
            {
                var path = Path.Combine(relative, entry.Name);
                var there = Path.Combine(newDir, entry.Name);
                var isFolder = entry is DirectoryInfo;
                if (isFolder ? Directory.Exists(there) : File.Exists(there))
                {
                    if (isFolder) Walk(path);
                }
                else if (!(isFolder ? File.Exists(there) : Directory.Exists(there)))
                {
                    found.Add(path);
                }
            }
        }
    }

    /// <summary>
    /// Swaps the staged version in: install → .previous (an older .previous goes first), staging →
    /// install, then carries the extra files over. If any step fails, what was done is undone
    /// before the error goes on, so the install is the old version again. Returns what was carried.
    /// </summary>
    public static IReadOnlyList<string> Swap(string staging, string install, Action<string>? say = null)
    {
        install = Trim(install);
        var previous = PreviousFor(install);
        if (!File.Exists(Path.Combine(staging, ExeName))) throw new UpdateException($"The new version has no {ExeName}.");
        if (Directory.Exists(previous))
        {
            say?.Invoke("Clearing out the version before last…");
            Retry(() => Directory.Delete(previous, recursive: true));
        }
        say?.Invoke("Putting the new version in place…");
        Retry(() => Directory.Move(install, previous));
        var carried = new List<string>();
        try
        {
            Retry(() => Directory.Move(staging, install));
            foreach (var path in CarryOver(previous, install))
            {
                var from = Path.Combine(previous, path);
                var to = Path.Combine(install, path);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                // A move, not a copy: Whisper's model alone is nearly half a gigabyte, and a move on one drive is instant.
                if (Directory.Exists(from)) Directory.Move(from, to);
                else File.Move(from, to);
                carried.Add(path);
            }
            return carried;
        }
        catch
        {
            say?.Invoke("That didn't work: putting the old version back…");
            Restore(install, carried);
            throw;
        }
    }

    /// <summary>
    /// Undoes <see cref="Swap"/>: carried files go back into .previous, the new version is removed
    /// and .previous becomes the install again.
    /// </summary>
    public static void Restore(string install, IReadOnlyList<string> carried)
    {
        install = Trim(install);
        var previous = PreviousFor(install);
        if (!Directory.Exists(previous)) throw new UpdateException("The previous version is gone, so it can't be put back.");
        if (Directory.Exists(install))
        {
            foreach (var path in carried)
            {
                var from = Path.Combine(install, path);
                var to = Path.Combine(previous, path);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                if (Directory.Exists(from)) Directory.Move(from, to);
                else if (File.Exists(from)) File.Move(from, to);
            }
            Retry(() => Directory.Delete(install, recursive: true));
        }
        Retry(() => Directory.Move(previous, install));
    }

    /// <summary>
    /// "Go back to the previous version": .previous is renamed to be the staging folder, then the
    /// same <see cref="Swap"/> runs, so today's version becomes .previous (you can go forward again).
    /// </summary>
    public static string StageThePrevious(string install)
    {
        var previous = PreviousFor(install);
        var staging = StagingFor(install);
        if (!File.Exists(Path.Combine(previous, ExeName))) throw new UpdateException("There's no previous version to go back to.");
        if (Directory.Exists(staging)) Retry(() => Directory.Delete(staging, recursive: true));
        Retry(() => Directory.Move(previous, staging));
        return staging;
    }

    /// <summary>What the applier does next while it waits for the new version to say it started.</summary>
    public enum Waiting
    {
        KeepWaiting,
        StartedOk,
        RollBack,
    }

    /// <summary>
    /// The rollback rule: the marker means it started; a new version that quit without it, or
    /// still hasn't written it when the time's up, is taken out again.
    /// </summary>
    public static Waiting Decide(bool markerSeen, bool exited, TimeSpan waited, TimeSpan limit) =>
        markerSeen ? Waiting.StartedOk
        : exited || waited >= limit ? Waiting.RollBack
        : Waiting.KeepWaiting;

    /// <summary>
    /// A rename or delete right after an app closes can fail for a moment (Windows, or a virus
    /// scanner, still holds a file): try again for a few seconds before giving up.
    /// </summary>
    private static void Retry(Action step)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                step();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 20)
            {
                Thread.Sleep(500);
            }
        }
    }

    private static void TryDelete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static string Trim(string path) => Path.GetFullPath(path).TrimEnd('\\', '/');
}
