using System.Diagnostics;
using System.Windows;
using MxU.Slides.Core.Updates;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows.Infrastructure;

/// <summary>
/// Phase 21's pieces that belong to Windows rather than to Core: where the installed app and its
/// downloads live, this copy's version, and the applier, the job a copy of the app does when it's
/// started with <c>--apply-update</c> (no library, no main window, just a small "Updating MxU
/// Slides…" window while Core/Updates/UpdateRun.cs swaps the folders).
/// </summary>
internal static class AppUpdates
{
    /// <summary>This copy's version (publish.ps1 -Version stamps it; a build that wasn't stamped is 0.1.0).</summary>
    public static AppVersion ThisVersion { get; } = AppVersion.OfAssembly(typeof(AppUpdates).Assembly);

    /// <summary>
    /// Where install.ps1 puts the app: %LOCALAPPDATA%\Programs\MxU Slides. (MXU_SLIDES_INSTALL_DIR
    /// points it somewhere else, to try a real update on a scratch install without the church's copy.)
    /// </summary>
    public static string InstallFolder { get; } = Environment.GetEnvironmentVariable("MXU_SLIDES_INSTALL_DIR")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppPaths.AppFolderName);

    /// <summary>Downloads, the applier's copy of the app, and the "started OK" marker: %LOCALAPPDATA%\MxU Slides\Updates.</summary>
    public static string UpdatesFolder => Path.Combine(AppPaths.LocalRoot, "Updates");

    /// <summary>True when this copy is the installed one (only that copy replaces itself).</summary>
    public static bool IsInstalledCopy => UpdateRules.IsInstalledCopy(AppContext.BaseDirectory, InstallFolder);

    /// <summary>The version in "MxU Slides.previous" beside the install, or null when there isn't one.</summary>
    public static AppVersion? PreviousVersion()
    {
        var exe = Path.Combine(UpdateApplier.PreviousFor(InstallFolder), UpdateApplier.ExeName);
        if (!File.Exists(exe)) return null;
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exe);
            return AppVersion.Parse(info.ProductVersion) ?? AppVersion.Parse(info.FileVersion) ?? AppVersion.Parse("0.0.0");
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Copies this app to Updates\applier and starts it there with the request (the installed
    /// folder is about to be renamed, so the applier can't run from inside it).
    /// </summary>
    public static void StartApplier(ApplyRequest request)
    {
        var folder = Path.Combine(UpdatesFolder, "applier");
        Directory.CreateDirectory(folder);
        var copy = Path.Combine(folder, UpdateApplier.ExeName);
        File.Copy(Environment.ProcessPath!, copy, overwrite: true);
        var start = new ProcessStartInfo(copy) { UseShellExecute = false, WorkingDirectory = folder };
        foreach (var arg in request.Arguments()) start.ArgumentList.Add(arg);
        Process.Start(start);
        Log.Info($"Started the updater for {request.FromVersion} -> {request.ToVersion}");
    }

    /// <summary>
    /// Run as the applier when started with --apply-update: shows the small window, does the job
    /// on a thread of its own, then quits. True when it was asked (the rest of start-up is skipped).
    /// </summary>
    public static bool RunApplierIfAsked(Application app, string[] args)
    {
        if (ApplyRequest.Parse(args) is not { } request) return false;
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var window = new UpdatingWindow(request.GoBack ? $"Going back to MxU Slides {request.ToVersion}…" : $"Updating MxU Slides to {request.ToVersion}…");
        window.Show();
        var host = new ProcessHost(window);
        var worker = new Thread(() =>
        {
            ApplyOutcome outcome;
            try
            {
                outcome = UpdateRun.Run(request, host);
            }
            catch (Exception ex)
            {
                Log.Error("The updater failed", ex);
                outcome = ApplyOutcome.GaveUp;
            }
            Log.Info($"Updater finished: {outcome}");
            Log.Flush();
            app.Dispatcher.BeginInvoke(() => app.Shutdown(outcome == ApplyOutcome.Updated ? 0 : 1));
        }) { IsBackground = false, Name = "Updater" };
        worker.Start();
        return true;
    }

    /// <summary>The new version calls this once its window is up: the applier is waiting for it.</summary>
    public static void SayStartedOk()
    {
        try
        {
            Directory.CreateDirectory(UpdatesFolder);
            File.WriteAllText(Path.Combine(UpdatesFolder, UpdateApplier.StartedMarker), ThisVersion.ToString());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Couldn't write the started-OK marker", ex);
        }
    }

    /// <summary>
    /// Tidies Updates: the applier's copy (nearly half a gigabyte) and the downloads of this
    /// version and older ones. Anything still in use is left for next time.
    /// </summary>
    public static void TidyUp()
    {
        if (!Directory.Exists(UpdatesFolder)) return;
        foreach (var dir in Directory.EnumerateDirectories(UpdatesFolder))
        {
            var name = Path.GetFileName(dir);
            var keep = name != "applier" && (AppVersion.Parse(name) is not { } v || v > ThisVersion);
            if (keep) continue;
            try { Directory.Delete(dir, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>The applier's real processes, and its window's line.</summary>
    private sealed class ProcessHost(UpdatingWindow window) : IUpdateHost
    {
        public bool WaitForExit(int pid, TimeSpan limit)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                return process.WaitForExit(limit);
            }
            catch (ArgumentException)
            {
                return true; // already gone
            }
        }

        public IStartedApp? Launch(string exe, IReadOnlyList<string> args)
        {
            try
            {
                var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
                foreach (var arg in args) start.ArgumentList.Add(arg);
                return Process.Start(start) is { } process ? new Started(process) : null;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Log.Error($"Couldn't start {exe}", ex);
                return null;
            }
        }

        public void Say(string text)
        {
            Log.Info($"Updater: {text}");
            window.Dispatcher.BeginInvoke(() => window.Say(text));
        }
    }

    private sealed class Started(Process process) : IStartedApp
    {
        public bool HasExited => process.HasExited;

        public void Stop()
        {
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                process.WaitForExit(10_000);
            }
            catch (InvalidOperationException) { }
        }
    }
}
