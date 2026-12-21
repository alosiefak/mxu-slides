using System.Globalization;
using System.Text.Json;
using MxU.Slides.Assistant;
using MxU.Slides.Assistant.Builder;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Lyrics;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Motion;
using MxU.Slides.Core.MotionTemplates;
using MxU.Slides.Core.Notes;
using MxU.Slides.Core.Openers;
using MxU.Slides.Core.Scene;
using MxU.Slides.Core.Scripture;
using MxU.Slides.Windows.Infrastructure;
using MxU.Slides.Windows.Rendering;

namespace MxU.Slides.Windows.ViewModels;

/// <summary>
/// A built service whose videos are still being made: what's left, and when it's all done. The
/// service is usable at once; each "making…" row turns into its video as the video is finished.
/// </summary>
public sealed class ServiceBuildJob
{
    private readonly CancellationTokenSource cancel = new();

    internal ServiceBuildJob(Service service, string cueSheet, ServiceDesign design)
    {
        Service = service;
        CueSheet = cueSheet;
        Design = design;
    }

    public Service Service { get; }

    /// <summary>The design that was built (what the cue sheet shows and Print prints).</summary>
    public ServiceDesign Design { get; }

    /// <summary>True once the videos are all made or the job stopped.</summary>
    public bool Finished { get; internal set; }

    /// <summary>The cue sheet's file (HTML), in this PC's local data.</summary>
    public string CueSheet { get; internal set; }

    /// <summary>The videos still to make, by name, in the order they'll be made.</summary>
    public List<string> Making { get; } = [];

    /// <summary>"Making 2 of 5: Countdown 5:00", or "Every video is made."</summary>
    public string Status { get; private set; } = "";

    /// <summary>Raised on the UI thread as each video is started or made.</summary>
    public event Action? Changed;

    /// <summary>Done when every video is made (or stopped). Never faults.</summary>
    public Task Done { get; internal set; } = Task.CompletedTask;

    internal CancellationToken Token => cancel.Token;

    public void Cancel() => cancel.Cancel();

    internal bool Cancelled => cancel.IsCancellationRequested;

    internal void Report(string status)
    {
        Status = status;
        Changed?.Invoke();
    }
}

/// <summary>
/// The Service builder (Views/ServiceBuilder/ServiceBuilderWindow.cs): reads an order of
/// programme, designs the service with the rules in MxU.Slides.Assistant/Builder (or asks the
/// assistant to refine it), and on <b>Build service</b> makes it: songs from given lyrics, scripture
/// slides, the sermon from the preacher's notes, title cards dressed with their background and name
/// strap, stage messages, and the service itself with a cue note on every row, in one undoable step.
/// Videos (the countdown, the opener, made backgrounds, the announcement loop) are made afterwards,
/// one after another on the makers' own threads, and each "making…" row becomes its video when it's
/// ready. A video already made from the same recipe, or a motion file already imported, is reused.
/// Nothing that reads a big file or makes a picture runs on the UI thread.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The media and presentation folder everything the builder makes is filed under.</summary>
    public const string BuilderFolder = "Service builder";

    private MotionIndex? motionIndex;
    private string? motionIndexFolder;
    private FileSystemWatcher? motionWatcher;

    /// <summary>Where the motion library's lengths are remembered between scans (this PC only).</summary>
    public static string MotionIndexCache => Path.Combine(AppPaths.LocalRoot, "Service builder", "motion-index.json");

    /// <summary>Where cue sheets are saved (this PC only, beside the library's local data).</summary>
    public static string CueSheetFolder => Path.Combine(AppPaths.LocalRoot, "Service builder", "Cue sheets");

    /// <summary>The builder job whose videos are still being made, if any.</summary>
    public ServiceBuildJob? ServiceBuildJob { get; private set; }

    // MARK: The motion library

    /// <summary>
    /// The motion library as last read, read again when the folder changed (a file added in the
    /// synced folder, say) or <paramref name="rescan"/> asks. Off the UI thread: only new or changed
    /// files are opened for their length.
    /// </summary>
    public async Task<MotionIndex> MotionLibraryAsync(bool rescan = false, CancellationToken cancel = default)
    {
        var folder = Settings.MotionLibraryFolder;
        if (string.IsNullOrWhiteSpace(folder)) return MotionIndex.Empty;
        // A folder that isn't there yet (Google Drive still starting) is looked for again next time.
        if (!Directory.Exists(folder))
        {
            motionIndex = null;
            return MotionIndex.Empty;
        }
        if (!rescan && motionIndex is not null && motionIndexFolder == folder) return motionIndex;
        // Only a countdown whose name gives no length is opened, with a light header-only read.
        var index = await Task.Run(() => MotionIndex.Scan(folder, MxU.Slides.Audio.Library.AudioImporter.DurationOf, MotionIndexCache, cancel), cancel);
        motionIndex = index;
        motionIndexFolder = folder;
        WatchMotionFolder(folder);
        return index;
    }

    /// <summary>True when a motion library folder is chosen but can't be found right now.</summary>
    public bool MotionLibraryMissing => !string.IsNullOrWhiteSpace(Settings.MotionLibraryFolder) && !Directory.Exists(Settings.MotionLibraryFolder);

    // Any change in the folder makes the next look read it again (only when asked next, never mid-design).
    private void WatchMotionFolder(string folder)
    {
        if (motionWatcher?.Path == folder) return;
        motionWatcher?.Dispose();
        motionWatcher = null;
        try
        {
            var watcher = new FileSystemWatcher(folder) { IncludeSubdirectories = true };
            watcher.Created += (_, _) => motionIndex = null;
            watcher.Deleted += (_, _) => motionIndex = null;
            watcher.Changed += (_, _) => motionIndex = null;
            watcher.Renamed += (_, _) => motionIndex = null;
            watcher.EnableRaisingEvents = true;
            motionWatcher = watcher;
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Can't watch the motion library folder: {e.Message}");
        }
    }

    /// <summary>Chooses the motion library folder (Settings › Service builder); null for none.</summary>
    public void SetMotionLibraryFolder(string? folder)
    {
        Settings.MotionLibraryFolder = string.IsNullOrWhiteSpace(folder) ? null : folder;
        Settings.Save();
        motionIndex = null;
    }

    // MARK: Designing

    /// <summary>The choices the window starts from: next Sunday (today, on a Sunday), this PC's start time and doors-open minutes, the translations.</summary>
    public BuilderChoices DefaultBuilderChoices()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var sunday = today.AddDays(((int)DayOfWeek.Sunday - (int)today.DayOfWeek + 7) % 7);
        var start = TimeOnly.TryParse(Settings.ServiceBuilderStart, CultureInfo.InvariantCulture, out var time) ? time : new TimeOnly(10, 0);
        var (first, second) = BuilderTranslations();
        return new BuilderChoices
        {
            Date = sunday, Start = start, DoorsOpenMinutes = Math.Clamp(Settings.ServiceBuilderDoorsOpen, 0, 120),
            FirstTranslation = first, SecondTranslation = second, NoMotionFolder = string.IsNullOrWhiteSpace(Settings.MotionLibraryFolder),
        };
    }

    /// <summary>The reading translations: the Bible window's own, and beside it the second chosen (or the first Bible added on this PC), when two are wanted.</summary>
    public (string First, string? Second) BuilderTranslations()
    {
        _ = AddedBibles; // makes sure the Bibles added on this PC are in the catalogue
        var catalog = BibleCatalog.BuiltIn;
        var first = catalog.Find(Settings.ScriptureTranslation)?.Id ?? catalog.Default.Id;
        if (!Settings.ServiceBuilderTwoTranslations) return (first, null);
        var second = catalog.Find(Settings.ServiceBuilderSecondTranslation)?.Id
            ?? catalog.Translations.FirstOrDefault(t => !catalog.IsBuiltIn(t.Id) && t.Id != first)?.Id;
        return (first, second == first ? null : second);
    }

    /// <summary>Reads the programme and designs the service with the rules (no AI). Quick: call it on the UI thread.</summary>
    public (Programme Programme, ServiceDesign Design) DesignService(string programme, string? names, BuilderChoices choices, MotionIndex motion)
    {
        var songs = Library.All<Presentation>();
        var read = ProgrammeReader.Read(programme, songs, names);
        var design = ServiceDesigner.Design(read, new LibrarySnapshot(songs), motion, choices);
        if (read.PrivacyWarning is { } privacy) design = design with { Notes = [.. design.Notes, privacy] };
        return (read, design);
    }

    public string ServiceBuilderCostEstimate(string programme, ServiceDesign design) =>
        AssistantCost.Words(AssistantCost.Estimate(Assistant.Model,
            programme.Length + 2200 + design.Rows.Sum(r => 200 + r.ContentChoices.Sum(c => c.Label.Length + 12) + r.BackgroundChoices.Sum(c => c.Label.Length + 12)),
            120 + design.Rows.Count * 70));

    public sealed record BuilderAiResult(ServiceDesign Design, string CostLine, string? PrivacyWarning, int Changed, int Ignored);

    /// <summary>Design with AI: the assistant refines the rules' design among the same choices. Nothing is saved.</summary>
    /// <exception cref="AssistantException">It couldn't (the message is for the operator).</exception>
    public async Task<BuilderAiResult> DesignServiceWithAiAsync(string programme, string? names, ServiceDesign design, CancellationToken cancel)
    {
        // The reader's own reading: what it kept private is exactly what isn't sent.
        var prepared = BuilderAi.Prepare(ProgrammeReader.Read(programme, Library.All<Presentation>(), names), design);
        var reply = await Assistant.Ask(prepared.Request, cancel);
        var applied = BuilderAi.Read(reply.Json, design);
        return new BuilderAiResult(applied.Design, reply.CostLine, prepared.PrivacyWarning, applied.Changed, applied.Ignored);
    }

    /// <summary>A service the builder made before for the same date and name, which a new build would replace.</summary>
    public Service? BuiltServiceFor(ServiceDesign design) =>
        Library.All<Service>().FirstOrDefault(s => s.Name == design.ServiceName && s.ServiceDate == design.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    // MARK: Building

    private sealed record Pending(string Key, string Name, Func<ServiceBuildJob, Task<MediaItem?>> Make);

    // The row's own video key (an opener made here), when the row has one.
    private static string? OpenerKeyOf(DesignRow row) =>
        row.Opener is { } recipe && (row.Motion.Key == "opener" || row.Content.Key == "announcements") ? OpenerKey(recipe) : null;

    // The countdown, the opener and the announcement loop are videos that are the moment itself.
    private static bool IsVideoMoment(DesignRow row) => row.Content.Key == "announcements" || row.Moment is Moment.Countdown or Moment.Opener;

    /// <summary>
    /// Builds the designed service. <paramref name="replace"/>: true writes over the service
    /// <see cref="BuiltServiceFor"/> found (same id, so anything pointing at it still does), false
    /// makes a copy beside it. <paramref name="renderSize"/> overrides the videos' size (the
    /// self-test makes small ones). Returns once the service is saved and open; the videos carry
    /// on in the returned job.
    /// </summary>
    public async Task<ServiceBuildJob> BuildServiceAsync(ServiceDesign design, BuilderChoices choices, bool replace, (int Width, int Height)? renderSize = null)
    {
        var motion = await MotionLibraryAsync();
        Notice = $"Building “{design.ServiceName}”…";

        // 1. Off the UI thread: the motion library's files this design uses come into the library
        // (copying a film takes a moment; the same file again is the same item).
        var files = design.Rows.SelectMany(r => new[] { r.Background, r.Motion, r.Overlay }).OfType<Pick>()
            .Where(p => p.Kind == "motion" && p.Value is not null).Select(p => p.Value!).Distinct().ToList();
        var imported = await OffUiThread(() => files.ToDictionary(f => f, f => motion.Find(f) is { } file ? ImportMotionFile(file)?.Id : null));
        var notBrought = imported.Where(p => p.Value is null).Select(p => Path.GetFileName(p.Key)).ToList();

        // 2. Videos made here: one made earlier from the same recipe is reused; the rest are made after the build.
        var made = new Dictionary<string, string?>();
        var pending = new List<Pending>();
        foreach (var key in design.Rows.Select(r => r.Background).Where(p => p.Kind == "made").Select(p => p.Key).Distinct())
        {
            if (!Enum.TryParse<Mood>(key["made:".Length..], out var mood)) continue;
            var recipe = MadeBackgrounds.For(mood, design.Style);
            var existing = Library.All<MediaItem>().FirstOrDefault(i => MotionRecipeOf(i) is { } r && SameRecipe(r, recipe) && Library.BlobPath(i) is not null);
            made[key] = existing?.Id;
            if (existing is null) pending.Add(new(key, recipe.Name ?? recipe.SuggestedName(), job => RunWhenFree(job, () => MakeMotionBackground(recipe, size: renderSize)?.Done)));
        }
        foreach (var row in design.Rows)
        {
            if (OpenerKeyOf(row) is not { } key || made.ContainsKey(key)) continue;
            var existing = Library.All<MediaItem>().FirstOrDefault(i => OpenerRecipeOf(i) is { } r && OpenerKey(r) == key && Library.BlobPath(i) is not null);
            made[key] = existing?.Id;
            if (existing is not null) continue;
            var named = row.Opener! with { Name = row.Opener!.Name ?? $"{row.Opener.SuggestedName()} · {design.DateText}" };
            pending.Add(new(key, named.Name!, job => RunWhenFree(job, () => MakeOpener(named, size: renderSize)?.Done)));
        }

        // 3. Name straps, from the Name Strap motion template (one per person and role, reused after).
        var straps = new Dictionary<NameStrap, string>();
        var template = MotionStore.Get(StarterMotionTemplates.All[0].Id);
        foreach (var strap in design.Rows.Select(r => r.Strap).OfType<NameStrap>().Distinct())
        {
            var strapName = $"{strap.Name} · {strap.Role}";
            var known = Library.All<Overlay>().FirstOrDefault(o => o.Name == strapName && MotionUseOf(o) is not null);
            if (known is null && template is not null)
                known = await AddMotionOverlayAsync(template, new Dictionary<string, string> { ["text:L0"] = strap.Name, ["text:L1"] = strap.Role.ToUpperInvariant() },
                    MotionPlayback.Once, strapName);
            if (known is not null) straps[strap] = known.Id;
        }
        var bibles = await LoadBuilderBibles(choices);

        // 4. Everything else on the UI thread, as one step Ctrl+Z takes back.
        string? Media(Pick? pick) => pick?.Kind switch
        {
            "motion" => imported.GetValueOrDefault(pick.Value!),
            "made" => made.GetValueOrDefault(pick.Key),
            _ => null,
        };
        string? PendingName(string? key) => key is null ? null : pending.FirstOrDefault(p => p.Key == key)?.Name;
        var decks = new Dictionary<int, Presentation>();
        var builtBefore = BuiltServiceFor(design);
        var earlier = EarlierBuilds(design);
        ServiceBuild.Built built;
        using (UndoScope.BeginGroup("Build service"))
        {
            var newSongs = new Dictionary<int, string>();
            var notesBody = choices.SermonNotes is { Length: > 0 } text ? NoteFileReader.Body(text) : null;
            foreach (var row in design.Rows)
            {
                var before = row.Content.Kind is "new" or "reading" or "notes" or "card" && !newSongs.ContainsKey(NewSongIndex(row)) ? Reused(row, earlier, decks.Values) : null;
                Presentation? deck = row.Content.Kind switch
                {
                    "new" when int.TryParse(row.Content.Value, out var n) && n < choices.NewSongs.Count => Library.Get<Presentation>(newSongs.TryGetValue(n, out var id) ? id : newSongs[n] = NewSong(row, choices.NewSongs[n]).Id),
                    "reading" => ReadingDeck(row, bibles),
                    "notes" when notesBody is not null => SermonDeck(row, notesBody, choices.SermonNotes!),
                    "card" or "notes" => CardDeck(row),
                    _ => null,
                };
                // Built before: the fresh deck takes the old one's place (same id), so nothing is left behind or doubled.
                if (deck is not null && before is not null && before.Id != deck.Id)
                {
                    deck = InPlaceOf(before, deck);
                    if (row.Content.Kind == "new") newSongs[NewSongIndex(row)] = deck.Id;
                }
                if (deck is not null)
                {
                    decks[row.Number] = deck;
                    var video = row.Motion.Kind == "motion" ? Media(row.Motion) : !IsVideoMoment(row) && OpenerKeyOf(row) is { } key ? made.GetValueOrDefault(key) : null;
                    Dress(deck, row, Media(row.Background), video, Media(row.Overlay), row.Strap is { } s ? straps.GetValueOrDefault(s) : null);
                }
                if (row.StageMessage is { } message) StageAlert(message);
            }

            built = ServiceBuild.Build(design, row =>
            {
                var background = Media(row.Background);
                var video = IsVideoMoment(row) ? row.Motion.Kind == "motion" ? Media(row.Motion) : OpenerKeyOf(row) is { } key ? made.GetValueOrDefault(key) : null : null;
                var deck = decks.TryGetValue(row.Number, out var own) ? own.Id : row.Content.Kind == "song" ? row.Content.Value : null;
                var making = IsVideoMoment(row) && video is null ? PendingName(OpenerKeyOf(row))
                    : row.Moment == Moment.WalkIn && background is null ? PendingName(row.Background.Key)
                    : null;
                var backgroundMaking = row.Content.Kind == "song" && background is null ? PendingName(row.Background.Key) : null;
                return new RowParts(deck, video, background, making, backgroundMaking);
            }, replace ? builtBefore?.Id : null);
            if (!replace && builtBefore is not null) built.Service.Name = $"{design.ServiceName} (copy)";
            // A motion file that couldn't be brought in: its row says so, never silently does nothing.
            foreach (var row in design.Rows.Where(r => IsVideoMoment(r) && r.Motion.Kind == "motion" && Media(r.Motion) is null))
                if (built.ItemOf.GetValueOrDefault(row.Number) is { } id && built.Service.Items.FirstOrDefault(i => i.Id == id) is { } item)
                    item.Name = $"{row.Title} (couldn't bring in {Path.GetFileName(row.Motion.Value)})";
            if (replace && builtBefore is not null) KeepReplacedCopy(builtBefore);
            Library.Save(built.Service);
        }
        RefreshLibrary();
        RefreshServices();
        SelectedService = Services.FirstOrDefault(s => s.Id == built.Service.Id);

        var job = new ServiceBuildJob(built.Service, SafeCueSheet(design, [.. pending.Select(p => p.Name)], built.Service), design);
        job.Making.AddRange(pending.Select(p => p.Name));
        var problems = notBrought.Count > 0 ? $" Couldn't bring in {string.Join(", ", notBrought)} from the motion library (offline or unreadable): those rows say so." : "";
        Notice = $"Built “{built.Service.Name}”" + (pending.Count > 0
            ? $": {pending.Count} video{(pending.Count == 1 ? " is" : "s are")} being made now, and their rows say “making…” until they're ready."
            : ".") + problems;
        if (pending.Count == 0)
        {
            job.Finished = true;
            job.Report((notBrought.Count == 0 ? "Everything is ready." : "Built.") + problems);
            return job;
        }
        ServiceBuildJob = job;
        job.Done = MakeVideos(job, design, built, pending, decks);
        return job;
    }

    // One video after another; as each is ready, the rows and the decks waiting for it get it.
    private async Task MakeVideos(ServiceBuildJob job, ServiceDesign design, ServiceBuild.Built built, List<Pending> pending, Dictionary<int, Presentation> decks)
    {
        var number = 0;
        try
        {
            foreach (var next in pending)
            {
                if (job.Token.IsCancellationRequested) break;
                number++;
                job.Report($"Making {number} of {pending.Count}: {next.Name}");
                MediaItem? item;
                try { item = await next.Make(job); }
                catch (OperationCanceledException)
                {
                    // Stopped by hand (Stop making videos, or Cancel in the Opener or Motion window): the queue stops too.
                    job.Cancel();
                    break;
                }
                catch (Exception e) when (e is IOException or InvalidOperationException)
                {
                    Log.Warn($"The builder couldn't make “{next.Name}”: {e.Message}");
                    item = null;
                }
                if (item is null) continue; // that one failed (the log says why); the next is tried
                job.Making.Remove(next.Name);
                try { Finish(design, built, decks, next.Key, item); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Log.Warn($"The builder couldn't put “{next.Name}” in the service: {e.Message}");
                }
            }
        }
        finally
        {
            ServiceBuildJob = null;
            job.Finished = true;
            MarkNotMade(built.Service.Id, job.Making);
            job.CueSheet = SafeCueSheet(design, job.Making, Library.Get<Service>(built.Service.Id) ?? built.Service);
            job.Report(job.Making.Count == 0 ? "Every video is made." : $"Stopped. Not made: {string.Join(", ", job.Making)}. Build again (Replace) to make them.");
        }
    }

    private void Finish(ServiceDesign design, ServiceBuild.Built built, Dictionary<int, Presentation> decks, string key, MediaItem item)
    {
        if (item.Folder is null)
        {
            item.Folder = BuilderFolder;
            Library.Save(item);
        }
        if (Library.Get<Service>(built.Service.Id) is not { } service) return;
        var changed = false;
        foreach (var row in design.Rows)
        {
            var video = OpenerKeyOf(row) == key;
            var background = row.Background.Key == key;
            if (!video && !background) continue;
            if (built.ItemOf.GetValueOrDefault(row.Number) is { } itemId && ((video && IsVideoMoment(row)) || (background && row.Moment == Moment.WalkIn && row.Content.Key != "announcements")))
                changed |= ServiceBuild.Finish(service, itemId, item.Id, row.Title);
            if (background && built.BackgroundOf.GetValueOrDefault(row.Number) is { } backgroundItem)
                changed |= ServiceBuild.Finish(service, backgroundItem, item.Id, $"Background · {row.Background.Label}");
            if (decks.TryGetValue(row.Number, out var deck) && Library.Get<Presentation>(deck.Id) is { } current && (background || !IsVideoMoment(row)))
                FirstSlideAction(current, item.Id, first: background);
        }
        if (!changed) return;
        Library.Save(service);
        if (SelectedService?.Id == service.Id) RefreshServices(keepSelection: true);
    }

    /// <summary>Stops the builder's videos: the one being made and the rest of the queue. The service stays as it is.</summary>
    public void StopServiceBuildVideos()
    {
        if (ServiceBuildJob is not { } job) return;
        job.Cancel();
        OpenerJob?.Cancel();
        MotionJob?.Cancel();
    }

    // Rows still "making …" when the job ends say plainly that the video wasn't made.
    private void MarkNotMade(string serviceId, IReadOnlyList<string> names)
    {
        if (names.Count == 0 || Library.Get<Service>(serviceId) is not { } service) return;
        var changed = false;
        foreach (var item in service.Items)
            foreach (var name in names)
                if (item.Name.Contains($"(making {name}…)", StringComparison.Ordinal))
                {
                    item.Name = item.Name.Replace($"(making {name}…)", $"(not made: {name}; build again to make it)", StringComparison.Ordinal);
                    changed = true;
                }
        if (!changed) return;
        try { Library.Save(service); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn($"Couldn't mark the videos not made: {e.Message}"); }
        if (SelectedService?.Id == service.Id) RefreshServices(keepSelection: true);
    }

    /// <summary>
    /// Services with rows still "making …" from a build whose videos stopped (the app closed while
    /// they were being made): their rows are renamed to say the video wasn't made. Returns how many rows.
    /// </summary>
    public int MarkUnfinishedBuilds()
    {
        if (ServiceBuildJob is not null) return 0;
        var count = 0;
        foreach (var service in Library.All<Service>())
        {
            var names = service.Items.Select(i => MakingName().Match(i.Name)).Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct().ToList();
            if (names.Count == 0) continue;
            count += service.Items.Count(i => MakingName().IsMatch(i.Name));
            MarkNotMade(service.Id, names);
        }
        return count;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\(making (.+?)…\)")]
    private static partial System.Text.RegularExpressions.Regex MakingName();

    // A maker runs one job at a time (and a person may have started one by hand): wait until neither
    // maker is busy, and while the show is live, so a render never competes with the service.
    private async Task<MediaItem?> RunWhenFree(ServiceBuildJob job, Func<Task<MediaItem?>?> start)
    {
        while (!job.Token.IsCancellationRequested)
        {
            if (OpenerJob is null && MotionJob is null && !ShowIsLive && start() is { } running)
            {
                var (opener, motion) = (OpenerJob, MotionJob);
                var made = await running;
                // Null with no failure is a cancel, by the builder or by hand.
                if (made is null && (opener?.Failure ?? motion?.Failure) is null) throw new OperationCanceledException();
                return made;
            }
            if (ShowIsLive) job.Report("Waiting: the show is live. The next video starts when the screens are clear.");
            try { await Task.Delay(1000, job.Token); }
            catch (OperationCanceledException) { return null; }
        }
        return null;
    }

    private static string OpenerKey(OpenerRecipe recipe) => JsonSerializer.Serialize(recipe.Normalized() with { Name = null });

    private static bool SameRecipe(MotionRecipe a, MotionRecipe b) =>
        JsonSerializer.Serialize(a.Normalized() with { Name = null }) == JsonSerializer.Serialize(b.Normalized() with { Name = null });

    // A motion library file, imported once (the same file again is the same item), filed under "Service builder".
    private MediaItem? ImportMotionFile(MotionFile file)
    {
        try
        {
            MediaClassification? classification = file.Kind switch
            {
                MotionKind.Background or MotionKind.Still or MotionKind.Title => MediaClassification.Background,
                MotionKind.Overlay => null, // sorted on import: light on black loops in front, with Screen (section 73)
                _ => MediaClassification.Foreground,
            };
            if (Library.ImportMedia(file.Path, classification) is not { } item) return null;
            if (item.Folder is null)
            {
                item.Folder = BuilderFolder;
                Library.Save(item);
            }
            return item;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"The builder couldn't bring in “{file.Relative}”: {e.Message}");
            return null;
        }
    }

    // MARK: The decks the builder makes

    /// <summary>The house look for a moment: Covenant for hymns, scripture and the quiet moments; Anthem for the rest (section 65).</summary>
    private Theme LookFor(Moment moment)
    {
        var pack = moment is Moment.Hymn or Moment.Reading or Moment.Prayer or Moment.OpeningPrayer or Moment.Communion or Moment.Closing or Moment.Worship
            ? StarterPack.Covenant : StarterPack.Anthem;
        return Library.Get<Theme>(pack.ThemeId()) ?? Library.Get<Theme>(Settings.DefaultThemeId ?? "") ?? Library.All<Theme>().First();
    }

    /// <summary>A song made from lyrics given to the builder, with Reflow (the words as typed), in the moment's house look.</summary>
    private Presentation NewSong(DesignRow row, LyricsSong song)
    {
        var presentation = LyricTextImporter.MakePresentation(song.Body, song.Title.Length > 0 ? song.Title : row.Title,
            id: LibraryStore.NewId(), folder: BuilderFolder, themeId: LookFor(row.Moment).Id, linesPerSlide: Settings.LinesPerSlide);
        presentation.PresentationKind = PresentationKind.Song;
        Library.Save(presentation);
        return presentation;
    }

    /// <summary>A title card: one slide on the look's title design, with the moment's title and a line above it.</summary>
    private Presentation CardDeck(DesignRow row)
    {
        var theme = LookFor(row.Moment);
        var (title, kicker) = CardWords(row);
        var deck = new Presentation
        {
            Id = LibraryStore.NewId(), Name = $"{row.Title} · card", PresentationKind = PresentationKind.Deck, ThemeId = theme.Id, Folder = BuilderFolder,
            Slides = [CardSlide(theme, title, kicker)],
            Origin = new PresentationOrigin { Source = PresentationOriginSource.MadeHere, Detail = BuilderFolder, CreatedAt = Now() },
        };
        Library.Save(deck);
        return deck;
    }

    private static Slide CardSlide(Theme theme, string title, string kicker)
    {
        var designName = NoteSlideBuilder.DesignName(SlideKind.Title, theme);
        var design = theme.Slides?.FirstOrDefault(s => s.Name == designName);
        var boxes = design?.Objects.Where(o => o.ObjectKind == SlideObjectKind.Text).ToList() ?? [];
        var titleBox = boxes.FirstOrDefault(o => o.Name.Contains("title", StringComparison.OrdinalIgnoreCase)) ?? boxes.FirstOrDefault();
        var kickerBox = boxes.FirstOrDefault(o => o != titleBox);
        var objects = new List<SlideObject>
        {
            new() { Id = LibraryStore.NewId(), ObjectKind = SlideObjectKind.Text, Name = titleBox?.Name ?? "Title", Text = title },
        };
        if (kickerBox is not null && kicker.Length > 0)
            objects.Add(new SlideObject { Id = LibraryStore.NewId(), ObjectKind = SlideObjectKind.Text, Name = kickerBox.Name, Text = kicker });
        var slide = new Slide { Id = LibraryStore.NewId(), Name = "", ThemeSlideName = designName, Objects = objects };
        FitCard(slide, theme);
        return slide;
    }

    /// <summary>
    /// A title or small line that doesn't fit its box (two lines in a design made for one, which
    /// would run over the small line and the rule) is made smaller, step by step, until nothing is clipped.
    /// </summary>
    internal static void FitCard(Slide slide, Theme theme)
    {
        for (var step = 0; step < 12; step++)
        {
            var scene = SlideSceneBuilder.Scene(slide, theme);
            var clipped = SlideSceneBuilder.ClippedTextObjectIds(slide, scene, TextLayout.OverflowsFrame);
            if (clipped.Count == 0) return;
            foreach (var box in slide.Objects.Where(o => clipped.Contains(o.Id)))
            {
                var size = box.TextStyle?.FontSize ?? scene.AllItems.Where(i => i.Id.StartsWith(box.Id, StringComparison.Ordinal))
                    .Select(i => i.Content).OfType<ItemContent.Text>().Select(t => t.Styled.FontSize).DefaultIfEmpty(96).Max();
                if (size <= 18) return;
                box.TextStyle = new TextStyle { FontSize = Math.Round(size * 0.85) };
            }
        }
    }

    private static (string Title, string Kicker) CardWords(DesignRow row) => row.Moment switch
    {
        Moment.Welcome => ("Welcome", row.Strap?.Name ?? ""),
        Moment.OpeningPrayer => ("Let us pray", row.Strap?.Name ?? "Opening prayer"),
        Moment.Prayer => (row.Title.Length <= 30 ? row.Title : "Prayer", row.Strap?.Name ?? "Let us pray"),
        Moment.Offering => (row.Title.Length <= 30 ? row.Title : "Offering", "Thank you for giving"),
        Moment.Sermon => (ServiceDesigner.SermonTitle(row.Line, null) ?? "The Word", row.Strap?.Name ?? "Sermon"),
        Moment.Communion => ("Holy Communion", "Do this in remembrance of me"),
        Moment.Closing => ("Go in peace", "Benediction"),
        _ => (row.Title, row.Strap?.Name ?? Moments.Name(row.Moment)),
    };

    private static async Task<(Bible? First, Bible? Second)> LoadBuilderBibles(BuilderChoices choices)
    {
        var catalog = BibleCatalog.BuiltIn;
        try
        {
            var first = await catalog.LoadAsync(catalog.Find(choices.FirstTranslation)?.Id ?? catalog.Default.Id);
            var second = choices.SecondTranslation is { } id && catalog.Find(id) is { } t ? await catalog.LoadAsync(t.Id) : null;
            return (first, second);
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            Log.Warn($"The builder couldn't open a Bible: {e.Message}");
            return (null, null);
        }
    }

    /// <summary>A reading: the passage from the app's own Bible, two translations side by side when chosen, in the Covenant look.</summary>
    private Presentation? ReadingDeck(DesignRow row, (Bible? First, Bible? Second) bibles)
    {
        if (bibles.First is not { } bible || row.Line?.Reference is not { } reference) return null;
        var passage = bible.Read(reference);
        if (passage.IsEmpty) return null;
        var beside = bibles.Second?.Read(reference) is { IsEmpty: false } other ? other : null;
        var theme = LookFor(Moment.Reading);
        var options = new ScriptureSlideOptions { Layout = ScriptureLayout.FullScreen };
        var pages = ScriptureSlides.Pages(passage, theme, options, TextLayout.OverflowsFrame, beside);
        var deck = ScriptureSlides.Build(passage, theme, options, pages, beside);
        deck.Folder = BuilderFolder;
        Library.Save(deck);
        return deck;
    }

    /// <summary>The sermon: a note from the preacher's words, Make Slides with Pick for me (section 54), and a title card in front.</summary>
    private Presentation? SermonDeck(DesignRow row, NoteBody body, string text)
    {
        var note = LocalNotes.Note(ServiceDesigner.SermonTitle(row.Line, text) ?? "Sermon notes", body);
        SaveNote(note);
        var theme = LookFor(Moment.Sermon);
        var marked = NoteSlideMarks.Suggesting(body, NoteSlideMarks.SuggestMode.PickForMe);
        var deck = MakeSlides(new MakeSlidesRequest(note, marked, theme.Id, new Dictionary<string, SlideRowOverride>(),
            new Dictionary<string, NoteSlideBuilder.SwitchOverride>(), null, NoteSlideMarks.AutoMark.PickForMe));
        if (Library.Get<Presentation>(deck.Id) is not { } saved) return null;
        var (title, kicker) = CardWords(row);
        saved.Slides.Insert(0, CardSlide(theme, title, kicker));
        saved.Folder = BuilderFolder;
        Library.Save(saved);
        return saved;
    }

    /// <summary>
    /// Puts the moment's background, its light overlay or opener, and the name strap on the first
    /// slide of a deck the builder made, as ordinary slide actions (a Mac runs them too), with its
    /// transition: so one press starts the whole moment.
    /// </summary>
    private void Dress(Presentation deck, DesignRow row, string? background, string? video, string? overlay, string? strap)
    {
        if (deck.Slides.Count == 0) return;
        var first = deck.Slides[0];
        // Building again dresses the same deck afresh: the builder's own media and strap actions are replaced, not added twice.
        var actions = (first.Actions ?? []).Where(a => a.Kind is not (SlideActionKind.FireMedia or SlideActionKind.FireOverlay)).ToList();
        foreach (var media in new[] { background, overlay, video }.OfType<string>())
            actions.Add(new SlideAction { Id = LibraryStore.NewId(), Kind = SlideActionKind.FireMedia, MediaId = media });
        if (strap is not null) actions.Add(new SlideAction { Id = LibraryStore.NewId(), Kind = SlideActionKind.FireOverlay, OverlayId = strap });
        first.Actions = actions.Count > 0 ? actions : null;
        first.Transition = row.Transition.StartsWith("Blur", StringComparison.Ordinal)
            ? new Transition { TransitionKind = TransitionKind.BlurDissolve, DurationSeconds = 1.5 }
            : new Transition { TransitionKind = TransitionKind.Dissolve, DurationSeconds = 1 };
        Library.Save(deck);
    }

    // A video made after the build joins its deck's first slide: a background first, so what follows plays over it.
    private void FirstSlideAction(Presentation deck, string mediaId, bool first)
    {
        if (deck.Slides.Count == 0) return;
        var slide = deck.Slides[0];
        slide.Actions ??= [];
        if (slide.Actions.Any(a => a.Kind == SlideActionKind.FireMedia && a.MediaId == mediaId)) return;
        var action = new SlideAction { Id = LibraryStore.NewId(), Kind = SlideActionKind.FireMedia, MediaId = mediaId };
        if (first) slide.Actions.Insert(0, action);
        else slide.Actions.Add(action);
        Library.Save(deck);
    }

    /// <summary>A stage message ready in the Alerts bin (for the stage screens only); the same words are made once.</summary>
    private void StageAlert(string message)
    {
        if (Library.All<AlertPreset>().Any(a => a.Message == message)) return;
        Library.Save(new AlertPreset
        {
            Id = LibraryStore.NewId(), Name = $"Stage · {message}", Message = message, Behavior = AlertBehavior.Persist, Target = AlertTarget.Confidence,
        });
    }

    /// <summary>The cue sheet file for a built service: named after its date and its own name, so a copy has its own.</summary>
    public static string CueSheetPath(Service service)
    {
        var safe = string.Concat(service.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));
        return Path.Combine(CueSheetFolder, $"{service.ServiceDate} {safe}.html");
    }

    /// <summary>The saved cue sheet of a service the builder made, or null when it has none on this PC.</summary>
    public static string? CueSheetFor(Service service) => File.Exists(CueSheetPath(service)) ? CueSheetPath(service) : null;

    /// <summary>Writes the cue sheet (HTML) for the design, beside the service it belongs to; returns its path.</summary>
    public string WriteCueSheet(ServiceDesign design, IReadOnlyList<string> making, Service service)
    {
        Directory.CreateDirectory(CueSheetFolder);
        var path = CueSheetPath(service);
        File.WriteAllText(path, CueSheet.Html(design, making));
        return path;
    }

    // The cue sheet can't stop a build: a locked or full disk is said, and the service stands.
    private string SafeCueSheet(ServiceDesign design, IReadOnlyList<string> making, Service service)
    {
        try { return WriteCueSheet(design, making, service); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couldn't write the cue sheet: {e.Message}");
            Notice = $"The cue sheet couldn't be saved ({e.Message}); the service is built.";
            return CueSheetPath(service);
        }
    }

    // MARK: Building again

    // The services built before for this date and name (the one Replace writes over, and its copies).
    private List<Service> EarlierBuilds(ServiceDesign design) =>
        [.. Library.All<Service>().Where(s => s.ServiceDate == design.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            && s.Name.StartsWith(design.ServiceName, StringComparison.Ordinal))];

    /// <summary>
    /// The deck an earlier build made for this row (same title, still in the "Service builder"
    /// folder): building again uses it rather than making a twin. For a new song, a song of the
    /// same name in that folder is used too. Nothing an earlier build made is ever deleted.
    /// </summary>
    private Presentation? Reused(DesignRow row, List<Service> earlier, IEnumerable<Presentation> taken)
    {
        var used = taken.Select(d => d.Id).ToHashSet();
        foreach (var service in earlier)
            foreach (var item in service.Items.Where(i => i.ItemKind == ServiceItemKind.Presentation && i.Name == row.Title))
                if (Library.Get<Presentation>(item.RefId) is { Folder: BuilderFolder } deck && !used.Contains(deck.Id))
                    return deck;
        if (row.Content.Kind == "new")
            return Library.All<Presentation>().FirstOrDefault(p => p.Folder == BuilderFolder && p.PresentationKind == PresentationKind.Song
                && !used.Contains(p.Id) && LyricsSplitter.Same(p.Name, row.Line?.SongTitle ?? row.Title));
        return null;
    }

    private static int NewSongIndex(DesignRow row) => row.Content.Kind == "new" && int.TryParse(row.Content.Value, out var n) ? n : -1;

    // The fresh deck saved under the old deck's id (and its own new file put in the Trash).
    private Presentation InPlaceOf(Presentation old, Presentation fresh)
    {
        Library.Delete<Presentation>(fresh.Id);
        fresh.Id = old.Id;
        fresh.Name = old.Name == fresh.Name || fresh.PresentationKind == PresentationKind.Song ? fresh.Name : old.Name;
        Library.Save(fresh);
        return fresh;
    }

    // Replace writes over a service: a copy of what it was goes to the library's Trash first.
    private void KeepReplacedCopy(Service before)
    {
        try
        {
            var path = Library.DocumentPath(typeof(Service), before.Id);
            if (!File.Exists(path)) return;
            var trash = Path.Combine(Library.TrashDirectory, Path.GetFileName(Path.GetDirectoryName(path)!));
            Directory.CreateDirectory(trash);
            File.Copy(path, Path.Combine(trash, $"{before.Id} (replaced {DateTime.Now:yyyy-MM-dd HHmmss}).json"), overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couldn't keep a copy of the replaced service: {e.Message}");
        }
    }
}
