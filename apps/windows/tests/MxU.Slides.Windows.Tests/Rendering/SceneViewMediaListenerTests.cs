using System.Runtime.CompilerServices;
using MxU.Slides.Windows.Rendering;

namespace MxU.Slides.Windows.Tests.Rendering;

// Fix of 2026-12-21: the media hub lives as long as the app, and every SceneView given it (each
// thumbnail the Bible window drew for every passage the scripture spotter offered) stayed in
// memory for ever, because the hub's MediaReady held it. It now holds the view weakly.
public class SceneViewMediaListenerTests
{
    private static void OnWpfThread(Action work)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { work(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromMinutes(2)), "the check didn't finish in two minutes");
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    // Made in a method of its own, so nothing on this stack frame still points at the views.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference> ThumbnailsGivenTheHub(MediaHub hub, int count)
    {
        var made = new List<WeakReference>();
        for (var i = 0; i < count; i++) made.Add(new WeakReference(new SceneView { PlaysVideo = false, Width = 128, Height = 72, Media = hub }));
        return made;
    }

    [Fact]
    public void AThumbnailNoLongerUsedIsFreedEvenThoughTheHubLivesOn()
    {
        OnWpfThread(() =>
        {
            var hub = new MediaHub(_ => null);
            var views = ThumbnailsGivenTheHub(hub, 50);
            for (var i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            Assert.All(views, view => Assert.False(view.IsAlive));
            GC.KeepAlive(hub);
        });
    }

    [Fact]
    public void AViewGivenAnotherHubStopsListeningToTheFirst()
    {
        OnWpfThread(() =>
        {
            var (first, second) = (new MediaHub(_ => null), new MediaHub(_ => null));
            var view = new SceneView { Media = first };
            view.Media = second;
            Assert.Null(Listeners(first));
            Assert.Single(Listeners(second)!);
            view.Media = null;
            Assert.Null(Listeners(second));
        });
    }

    private static Delegate[]? Listeners(MediaHub hub) =>
        (typeof(MediaHub).GetField(nameof(MediaHub.MediaReady), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(hub) as Delegate)?.GetInvocationList();
}
