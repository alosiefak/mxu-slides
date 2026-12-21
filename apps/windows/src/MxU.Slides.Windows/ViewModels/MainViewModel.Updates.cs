using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Threading;
using MxU.Slides.Core.Updates;
using MxU.Slides.Windows.Infrastructure;

namespace MxU.Slides.Windows.ViewModels;

/// <summary>Where an update has got to, for the bar at the top of the main window.</summary>
public enum UpdateStage
{
    /// <summary>Nothing to say (up to date, not checked yet, or "Later").</summary>
    None,

    /// <summary>A newer version is there: "Update available: … · What's new · Update now · Later".</summary>
    Available,

    BackingUp,
    Downloading,
    Installing,
}

// Phase 21: updates from inside the app. The rules (never mid-service, Sunday mornings, only the
// installed copy) and the work (checking, the verified download, the folder swap and its rollback)
// are Core's (Core/Updates); this partial runs them for the window, and keeps the bar's state.
// Nothing here ever updates by itself: the automatic check only shows the bar, and a person
// presses "Update now".
public sealed partial class MainViewModel
{
    private DispatcherTimer? updateTimer;
    private CancellationTokenSource? updateCancel;
    private AppVersion? updateHiddenFor;

    /// <summary>Raised when anything the update bar shows changes.</summary>
    public event Action? UpdatesChanged;

    /// <summary>The newer version found by the last check, or null.</summary>
    public UpdateOffer? AvailableUpdate { get; private set; }

    public UpdateStage UpdateStage { get; private set; }

    /// <summary>A line under the bar's title: progress, or why Update now didn't go ahead.</summary>
    public string? UpdateStatus { get; private set; }

    /// <summary>0 to 1 while downloading.</summary>
    public double UpdateProgress { get; private set; }

    public bool UpdateBusy => UpdateStage is UpdateStage.BackingUp or UpdateStage.Downloading or UpdateStage.Installing;

    /// <summary>This copy's version, as the bar, Help and About show it.</summary>
    public static string VersionText => AppUpdates.ThisVersion.ToString();

    /// <summary>Closes the app normally (set by AppStartup: the window's own Close, which saves everything).</summary>
    public Action? CloseForUpdate { get; set; }

    /// <summary>The automatic check: 30 seconds after the window opens, then every 6 hours. It only ever shows the bar.</summary>
    public void StartUpdateChecks()
    {
        if (updateTimer is not null) return;
        updateTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) };
        updateTimer.Tick += async (_, _) =>
        {
            updateTimer.Interval = TimeSpan.FromHours(6);
            if (!Settings.UpdateCheckAutomatically || UpdateBusy) return;
            await CheckForUpdatesAsync(byHand: false);
        };
        updateTimer.Start();
    }

    /// <summary>
    /// Asks the release feed whether there's a newer version. At start-up and every few hours it
    /// is silent about being offline or any trouble (logged only); asked by hand (Help › Check
    /// for Updates…) it returns a sentence to show: up to date, or why it couldn't check.
    /// </summary>
    public async Task<string?> CheckForUpdatesAsync(bool byHand)
    {
        if (UpdateBusy) return "An update is already under way.";
        _ = OffUiThread(() =>
        {
            AppUpdates.TidyUp();
            return 0;
        });
        try
        {
            using var client = new UpdateClient(UpdateSource.From(Settings.UpdateFeed, Environment.GetEnvironmentVariable(UpdateSource.FeedVariable)));
            var offer = await client.CheckAsync(AppUpdates.ThisVersion, CancellationToken.None);
            AvailableUpdate = offer;
            if (offer is null)
            {
                SetUpdate(UpdateStage.None, null);
                return $"MxU Slides {VersionText} is the newest version.";
            }
            Log.Info($"Update available: {offer.Version} (this is {VersionText})");
            // "Later" pressed for this version: the bar stays hidden until a newer one (or the next start).
            if (byHand) updateHiddenFor = null;
            SetUpdate(UpdateRules.ShowsBar(offer.Version, updateHiddenFor) ? UpdateStage.Available : UpdateStage.None, null);
            return null; // the bar says it
        }
        catch (Exception ex) when (ex is UpdateException or HttpRequestException or TaskCanceledException or IOException or JsonException)
        {
            Log.Warn($"Checking for updates: {ex.Message}");
            return $"Couldn't check for updates: {(ex is UpdateException ? ex.Message : "this PC couldn't reach GitHub (is it online?)")}";
        }
    }

    /// <summary>"Later": hides the bar until a newer version comes, or the next start.</summary>
    public void HideUpdateUntilNext()
    {
        updateHiddenFor = AvailableUpdate?.Version;
        SetUpdate(UpdateStage.None, null);
    }

    /// <summary>Why "Update now" can't go ahead (a show on, a recording, this copy not the installed one), or null.</summary>
    public string? UpdateBlocked()
    {
        if (UpdateRules.WhyNotNow(!Show.IsEmpty, IsBroadcasting, UpdateBusy) is { } reason) return reason;
        if (!AppUpdates.IsInstalledCopy) return UpdateRules.NotInstalled;
        return AvailableUpdate is { } offer ? UpdateRules.WindowsTooOld(offer.Manifest.MinWindows, Environment.OSVersion.Version) : "There's no update to install.";
    }

    /// <summary>
    /// "Update now": a library backup first, then the download (with progress and Cancel), then
    /// the new version unpacked beside the install; then the updater is started and this app
    /// closes normally. Returns why it stopped, or null once the app is closing (or the operator
    /// said no on a Sunday morning). Every refusal is also on the bar.
    /// </summary>
    public async Task<string?> UpdateNowAsync()
    {
        if (UpdateBlocked() is { } blocked) return Refuse(blocked);
        var offer = AvailableUpdate!;
        if (UpdateRules.IsSundayMorning(DateTime.Now) && AskYesNo?.Invoke(UpdateRules.SundayQuestion) != true) return null;

        updateCancel = new CancellationTokenSource();
        var cancel = updateCancel.Token;
        try
        {
            // 1. A backup of the library, with the app's own backup (MainViewModel.Backup.cs).
            SetUpdate(UpdateStage.BackingUp, "Backing up the library first…");
            var backup = Path.Combine(Library.BackupDirectory, $"Before update to {offer.Version} {DateTime.Now:yyyy-MM-dd HHmm}.{Core.Library.LibraryBackup.FileExtension}");
            string? backupProblem = null;
            if (await BackUpNowAsync(backup, includeMedia: false, problem: p => backupProblem = p) is null)
                return Refuse($"The library backup didn't work ({backupProblem}), so nothing was updated.");
            Notice = $"Before updating, the library was backed up to {backup}";

            // 2. The download, checked.
            var folder = Path.Combine(AppUpdates.UpdatesFolder, offer.Version.ToString());
            SetUpdate(UpdateStage.Downloading, "Downloading…");
            var progress = new Progress<DownloadProgress>(p =>
            {
                UpdateProgress = p.Fraction;
                UpdateStatus = FormattableString.CurrentCulture($"Downloading… {p.Done / 1048576.0:0} of {p.Total / 1048576.0:0} MB");
                UpdatesChanged?.Invoke();
            });
            string zip;
            using (var client = new UpdateClient(UpdateSource.From(Settings.UpdateFeed, Environment.GetEnvironmentVariable(UpdateSource.FeedVariable))))
                zip = await client.DownloadAsync(offer, folder, progress, cancel);
            // The notes, for the new version to show once it's up.
            await File.WriteAllTextAsync(Path.Combine(folder, ReleaseFeed.ManifestAsset), JsonSerializer.Serialize(new { version = offer.Version.ToString(), notes = offer.Manifest.Notes }), CancellationToken.None);

            // 3. Unpacked beside the install.
            SetUpdate(UpdateStage.Installing, "Unpacking the new version…");
            var install = AppUpdates.InstallFolder;
            var staging = await OffUiThread(() => UpdateApplier.Stage(zip, install));
            cancel.ThrowIfCancellationRequested();
            // Someone may have put a slide up during the download: then it waits (the download is kept).
            if (UpdateRules.WhyNotNow(!Show.IsEmpty, IsBroadcasting) is { } now) return Refuse(now + " The download is kept: press Update now again when you're ready.");

            // 4. The updater takes over; this app closes the normal way, saving everything.
            SetUpdate(UpdateStage.Installing, "Closing MxU Slides to put the new version in…");
            await OffUiThread(() =>
            {
                AppUpdates.StartApplier(new ApplyRequest(staging, install, Environment.ProcessId, true, AppUpdates.UpdatesFolder, VersionText, offer.Version.ToString()));
                return 0;
            });
            CloseForUpdate?.Invoke();
            return null;
        }
        catch (OperationCanceledException)
        {
            return Refuse("Update cancelled. What was downloaded is kept, so next time carries on from there.");
        }
        catch (Exception ex) when (ex is UpdateException or HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException or System.ComponentModel.Win32Exception)
        {
            Log.Error("Update failed", ex);
            return Refuse(ex is UpdateException ? ex.Message : $"The update didn't work: {ex.Message}. Nothing was changed.");
        }
        finally
        {
            updateCancel?.Dispose();
            updateCancel = null;
        }
    }

    /// <summary>Cancel on the bar while downloading.</summary>
    public void CancelUpdate() => updateCancel?.Cancel();

    /// <summary>The version "Go back" would put back, or null when there's none.</summary>
    public static AppVersion? PreviousVersion() => AppUpdates.IsInstalledCopy ? AppUpdates.PreviousVersion() : null;

    /// <summary>Help › "Go back to the previous version": the same updater, the other way round.</summary>
    public async Task<string?> GoBackAsync()
    {
        if (UpdateRules.WhyNotNow(!Show.IsEmpty, IsBroadcasting, UpdateBusy) is { } reason) return reason;
        if (!AppUpdates.IsInstalledCopy) return UpdateRules.NotInstalled;
        if (PreviousVersion() is not { } previous) return "There's no previous version to go back to.";
        if (UpdateRules.IsSundayMorning(DateTime.Now) && AskYesNo?.Invoke(UpdateRules.SundayQuestion) != true) return null;
        try
        {
            SetUpdate(UpdateStage.Installing, $"Going back to {previous}…");
            var install = AppUpdates.InstallFolder;
            await OffUiThread(() =>
            {
                AppUpdates.StartApplier(new ApplyRequest(UpdateApplier.StagingFor(install), install, Environment.ProcessId, true, AppUpdates.UpdatesFolder, VersionText, previous.ToString(), GoBack: true));
                return 0;
            });
            CloseForUpdate?.Invoke();
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Log.Error("Going back failed", ex);
            return Refuse($"Couldn't go back: {ex.Message}");
        }
    }

    /// <summary>
    /// After the updater started this copy: tell it all is well (it is waiting), and say once what
    /// happened: "Updated to X" with the notes, "Back on X", or that an update didn't start.
    /// </summary>
    public void AfterUpdateStart(IReadOnlyList<string> args)
    {
        string? After(string flag) => args.ToList().IndexOf(flag) is >= 0 and var i && i + 1 < args.Count ? args[i + 1] : null;
        if (After("--updated-from") is { } from)
        {
            AppUpdates.SayStartedOk();
            var older = AppVersion.Parse(from) is { } f && f > AppUpdates.ThisVersion;
            if (older)
            {
                Notice = $"You're back on MxU Slides {VersionText} (from {from}). Help › Check for Updates… offers the newer one again.";
                return;
            }
            var notes = "";
            try
            {
                var file = Path.Combine(AppUpdates.UpdatesFolder, VersionText, ReleaseFeed.ManifestAsset);
                if (File.Exists(file))
                {
                    using var saved = JsonDocument.Parse(File.ReadAllText(file));
                    if (saved.RootElement.TryGetProperty("notes", out var n)) notes = n.GetString() ?? "";
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException) { }
            Notice = $"Updated to MxU Slides {VersionText}." + (notes.Length > 0 ? $" What's new: {notes}" : "");
            Log.Info($"Updated from {from} to {VersionText}");
        }
        else if (After("--update-failed") is { } tried)
        {
            Problem = $"The update to {tried} didn't start, so you're back on {VersionText}. Your library wasn't touched.";
            Log.Warn($"The update to {tried} didn't start; back on {VersionText}");
        }
    }

    /// <summary>Opens the releases page in the browser (for a copy that isn't the installed one).</summary>
    public void OpenReleasePage()
    {
        var page = AvailableUpdate?.Release.Page?.ToString() ?? UpdateSource.ReleasesPage;
        try { Process.Start(new ProcessStartInfo(page) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception ex) { Log.Error("Couldn't open the release page", ex); }
    }

    private string Refuse(string why)
    {
        SetUpdate(AvailableUpdate is null ? UpdateStage.None : UpdateStage.Available, why);
        return why;
    }

    private void SetUpdate(UpdateStage stage, string? status)
    {
        UpdateStage = stage;
        UpdateStatus = status;
        if (stage != UpdateStage.Downloading) UpdateProgress = 0;
        UpdatesChanged?.Invoke();
    }
}
