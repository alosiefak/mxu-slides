using System.Windows;

namespace MxU.Slides.Windows.Views;

/// <summary>
/// "Import from OpenLP…" (Phase 15): the one way in to <see cref="OpenLpImportWindow"/>, used by
/// Screens &amp; Settings, the welcome guide, and a .sqlite, .zip or OpenLyrics .xml picked in Import or dropped on the library.
/// </summary>
public partial class MainWindow
{
    /// <summary>OpenLP's data as it reaches us: a .sqlite database, a zip of its data folder, or OpenLyrics song files (.xml, its export format).</summary>
    internal static bool IsOpenLpFile(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".sqlite" or ".zip" or ".xml";

    /// <summary>
    /// Opens the OpenLP import window over <paramref name="owner"/> (this window when null).
    /// With <paramref name="paths"/> it starts importing from them straight away (all in one import);
    /// without, it asks where OpenLP's data is.
    /// </summary>
    internal void ImportFromOpenLp(Window? owner = null, IReadOnlyList<string>? paths = null)
    {
        if (model.IsImporting) return;
        var window = new OpenLpImportWindow(owner ?? this, model);
        if (paths is { Count: > 0 }) window.Loaded += (_, _) => _ = window.RunAsync(paths);
        window.ShowDialog();
    }
}
