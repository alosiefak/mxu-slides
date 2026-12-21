namespace MxU.Slides.Windows.Infrastructure;

/// <summary>
/// A label for the piece of work the UI thread is doing right now ("Bible window: drawing the
/// passage"), so that when the hang watch (HangWatch.cs) logs "UI thread blocked 600 ms" it can
/// add what was running. Only the busy, known places set one; it costs a field write.
/// <code>using (UiWork.Doing("Bible window: drawing")) { … }</code>
/// The label is read from the watcher's own thread while the UI thread is stuck, so it's volatile;
/// labels nest (the inner one is shown, then the outer comes back).
/// </summary>
internal static class UiWork
{
    private static volatile string? current;

    /// <summary>What the UI thread is busy with, or null when nothing labelled is running.</summary>
    public static string? Current => current;

    public static Scope Doing(string what)
    {
        var before = current;
        current = what;
        return new Scope(before);
    }

    public readonly struct Scope(string? before) : IDisposable
    {
        public void Dispose() => current = before;
    }
}
