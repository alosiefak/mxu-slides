namespace MxU.Slides.Core.Updates;

/// <summary>
/// When the app may update itself. The rule that matters most: never in the middle of a service.
/// Updating closes the app, so it is refused while anything shows on an output or a recording or
/// stream runs; on a Sunday morning it asks first; and the automatic check only ever shows the bar
/// (it never updates by itself, and never pops up over the show).
/// </summary>
public static class UpdateRules
{
    /// <summary>The hours of a Sunday when the church is likely mid-service: 06:00 to 14:00, this PC's time.</summary>
    public static bool IsSundayMorning(DateTime local) => local.DayOfWeek == DayOfWeek.Sunday && local.Hour is >= 6 and < 14;

    public const string SundayQuestion = "It's Sunday morning. Update anyway?\n\nMxU Slides will close for a minute or two while the new version goes in.";

    /// <summary>Why "Update now" can't go ahead now, in words for the operator; null when it can.</summary>
    public static string? WhyNotNow(bool somethingLive, bool recordingOrStreaming, bool busy = false)
    {
        if (busy) return "An update is already under way.";
        if (recordingOrStreaming) return "A recording or stream is running. Stop it first: updating closes MxU Slides for a minute or two.";
        if (somethingLive) return "Something is showing on the screens. Clear them first (F1): updating closes MxU Slides for a minute or two.";
        return null;
    }

    /// <summary>
    /// True when the app is running from its installed folder (install.ps1's
    /// %LOCALAPPDATA%\Programs\MxU Slides). Only that copy updates itself: a copy run from a
    /// build folder or an unzipped folder on the Desktop is left as it is.
    /// </summary>
    public static bool IsInstalledCopy(string appFolder, string installFolder) =>
        string.Equals(Normal(appFolder), Normal(installFolder), StringComparison.OrdinalIgnoreCase);

    public const string NotInstalled = "Install this app with install.ps1 to update from inside it. This copy isn't running from its installed folder, so it won't replace itself.";

    /// <summary>Why this Windows is too old for the update (its update.json's minWindows), or null.</summary>
    public static string? WindowsTooOld(string? minWindows, Version thisWindows) =>
        Version.TryParse(minWindows, out var needed) && thisWindows < needed
            ? $"This update needs Windows {needed} or later; this PC has {thisWindows}."
            : null;

    /// <summary>
    /// Whether the bar shows the offer: there is one, and "Later" wasn't pressed for this very
    /// version (it comes back for a newer one, and at the next start, as "Later" isn't saved).
    /// </summary>
    public static bool ShowsBar(AppVersion? offered, AppVersion? hiddenUntilNewerThan) =>
        offered is not null && (hiddenUntilNewerThan is null || offered > hiddenUntilNewerThan);

    private static string Normal(string path) => Path.GetFullPath(path).TrimEnd('\\', '/');
}
