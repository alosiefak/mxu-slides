namespace MxU.Slides.Windows.Infrastructure;

// The Service builder's choices on this PC (Settings › Service builder). Never shared: the motion
// library is a folder on this PC (a synced Google Drive folder, say), and the start time is this
// church's habit, not the library's.
public sealed partial class AppSettings
{
    /// <summary>The folder holding the church's motion subscription (countdowns, mini-movies, backgrounds); null for none.</summary>
    public string? MotionLibraryFolder { get; set; }

    /// <summary>When services usually start, "10:00".</summary>
    public string ServiceBuilderStart { get; set; } = "10:00";

    /// <summary>Minutes before the start that the doors open and the walk-in loop goes up.</summary>
    public int ServiceBuilderDoorsOpen { get; set; } = 30;

    /// <summary>True to show readings in two translations side by side when a second one is installed.</summary>
    public bool ServiceBuilderTwoTranslations { get; set; } = true;

    /// <summary>The second translation's id; null picks the first Bible added on this PC (the church's Yoruba Bible, say).</summary>
    public string? ServiceBuilderSecondTranslation { get; set; }
}
