using System.Diagnostics;
using System.Globalization;

namespace MxU.Slides.Core.Updates;

/// <summary>
/// What the applier was asked to do: the command line the app starts it with,
/// <c>MxUSlides.exe --apply-update --staging &lt;dir&gt; --target &lt;install&gt; --wait-pid &lt;pid&gt; --relaunch --from &lt;old&gt; --to &lt;new&gt;</c>.
/// With <c>--go-back</c> it puts the previous version back instead: the staging folder is then made
/// from "MxU Slides.previous" once the app has closed (so nothing moves while it's still running).
/// </summary>
public sealed record ApplyRequest(string Staging, string Install, int WaitPid, bool Relaunch, string UpdatesFolder, string FromVersion, string ToVersion, bool GoBack = false)
{
    public const string Flag = "--apply-update";

    /// <summary>The arguments that start the applier for this request.</summary>
    public IReadOnlyList<string> Arguments() =>
    [
        Flag, "--staging", Staging, "--target", Install, "--wait-pid", WaitPid.ToString(CultureInfo.InvariantCulture),
        "--updates", UpdatesFolder, "--from", FromVersion, "--to", ToVersion, .. Relaunch ? new[] { "--relaunch" } : [], .. GoBack ? new[] { "--go-back" } : [],
    ];

    /// <summary>The request in a command line, or null when it isn't the applier's (or is missing a part).</summary>
    public static ApplyRequest? Parse(IReadOnlyList<string> args)
    {
        if (!args.Contains(Flag)) return null;
        string? Value(string name)
        {
            var i = args.ToList().IndexOf(name);
            return i >= 0 && i + 1 < args.Count ? args[i + 1] : null;
        }
        if (Value("--staging") is not { } staging || Value("--target") is not { } target || Value("--updates") is not { } updates
            || !int.TryParse(Value("--wait-pid"), NumberStyles.None, CultureInfo.InvariantCulture, out var pid)) return null;
        return new ApplyRequest(staging, target, pid, args.Contains("--relaunch"), updates, Value("--from") ?? "?", Value("--to") ?? "?", args.Contains("--go-back"));
    }
}

/// <summary>What happened.</summary>
public enum ApplyOutcome
{
    /// <summary>The new version is in place and said it started.</summary>
    Updated,

    /// <summary>The new version didn't start (or the swap failed part way): the old one is back.</summary>
    RolledBack,

    /// <summary>The old app never closed, so nothing was touched.</summary>
    GaveUp,
}

/// <summary>The bits of the applier that touch processes, so a test can stand in for them.</summary>
public interface IUpdateHost
{
    /// <summary>Waits for the app being replaced to close. False if it's still running after <paramref name="limit"/>.</summary>
    bool WaitForExit(int pid, TimeSpan limit);

    /// <summary>Starts an app; null when it couldn't be started at all.</summary>
    IStartedApp? Launch(string exe, IReadOnlyList<string> args);

    /// <summary>Shows a line in the small "Updating MxU Slides…" window (and the log).</summary>
    void Say(string text);
}

/// <summary>An app the applier started.</summary>
public interface IStartedApp
{
    bool HasExited { get; }

    /// <summary>Stops it (it didn't start properly), waiting a little for it to go.</summary>
    void Stop();
}

/// <summary>
/// The applier's whole job, step by step (docs/phase21/updates.md has the picture): wait for the
/// app to close, swap the folders, start the new version and wait for its "started OK"; if it
/// doesn't come, stop it, put the old version back and start that, which then says why.
/// </summary>
public static class UpdateRun
{
    public static readonly TimeSpan CloseLimit = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(90);

    public static ApplyOutcome Run(ApplyRequest request, IUpdateHost host, TimeSpan? startLimit = null, TimeSpan? closeLimit = null)
    {
        var marker = Path.Combine(request.UpdatesFolder, UpdateApplier.StartedMarker);
        var exe = Path.Combine(request.Install, UpdateApplier.ExeName);
        host.Say("Waiting for MxU Slides to close…");
        if (!host.WaitForExit(request.WaitPid, closeLimit ?? CloseLimit))
        {
            host.Say("MxU Slides didn't close, so nothing was changed.");
            Record(request, ApplyOutcome.GaveUp, "the app didn't close within a minute");
            return ApplyOutcome.GaveUp;
        }

        IReadOnlyList<string> carried;
        try
        {
            var staging = request.GoBack ? UpdateApplier.StageThePrevious(request.Install) : request.Staging;
            carried = UpdateApplier.Swap(staging, request.Install, host.Say);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdateException)
        {
            // Swap has already put the old version back.
            host.Say($"The new version couldn't be put in place ({ex.Message}). Starting the old one again…");
            Record(request, ApplyOutcome.RolledBack, ex.Message);
            if (request.Relaunch) host.Launch(exe, ["--update-failed", request.ToVersion]);
            return ApplyOutcome.RolledBack;
        }
        if (!request.Relaunch)
        {
            Record(request, ApplyOutcome.Updated, "not started (no --relaunch)");
            return ApplyOutcome.Updated;
        }

        try { File.Delete(marker); }
        catch (IOException) { }
        host.Say($"Starting MxU Slides {request.ToVersion}…");
        var started = host.Launch(exe, ["--updated-from", request.FromVersion]);
        var clock = Stopwatch.StartNew();
        var limit = startLimit ?? StartLimit;
        while (true)
        {
            switch (UpdateApplier.Decide(File.Exists(marker), started?.HasExited ?? true, clock.Elapsed, limit))
            {
                case UpdateApplier.Waiting.StartedOk:
                    Record(request, ApplyOutcome.Updated, $"started OK after {clock.Elapsed.TotalSeconds:0} s");
                    return ApplyOutcome.Updated;
                case UpdateApplier.Waiting.RollBack:
                    host.Say($"MxU Slides {request.ToVersion} didn't start. Going back to {request.FromVersion}…");
                    started?.Stop();
                    try
                    {
                        UpdateApplier.Restore(request.Install, carried);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdateException)
                    {
                        // Very unlikely (the new version would have to be holding its own folder open after being stopped).
                        Record(request, ApplyOutcome.RolledBack, $"the old version couldn't be put back: {ex.Message}");
                        host.Say($"The old version couldn't be put back: {ex.Message}. It is in {UpdateApplier.PreviousFor(request.Install)}.");
                        return ApplyOutcome.RolledBack;
                    }
                    Record(request, ApplyOutcome.RolledBack, "no started-OK marker");
                    host.Launch(exe, ["--update-failed", request.ToVersion]);
                    return ApplyOutcome.RolledBack;
                default:
                    Thread.Sleep(250);
                    break;
            }
        }
    }

    /// <summary>A line in Updates\update-history.txt, for anyone looking into what happened later.</summary>
    private static void Record(ApplyRequest request, ApplyOutcome outcome, string detail)
    {
        try
        {
            Directory.CreateDirectory(request.UpdatesFolder);
            File.AppendAllText(Path.Combine(request.UpdatesFolder, "update-history.txt"),
                FormattableString.Invariant($"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}  {request.FromVersion} -> {request.ToVersion}  {outcome}: {detail}{Environment.NewLine}"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
