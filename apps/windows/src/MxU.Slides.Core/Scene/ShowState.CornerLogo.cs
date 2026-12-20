using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Model;

namespace MxU.Slides.Core.Scene;

// The corner logo (Windows only; the Mac has no twin): a small logo that sits in a corner of the
// screen on the Overlays layer. It is not one of the live overlays on purpose: clearing the
// overlays (F4) or clearing everything (F1) leaves it alone, because it has its own on/off switch.
// Branding/CornerLogo.cs builds what is shown; this file only holds it and puts it in the scene.
public sealed partial class ShowState
{
    /// <summary>One logo on the screen: how to build it for a canvas, and when it went up and was told to go.</summary>
    private sealed class LogoShowing(Func<SceneSize, Overlay> build, double firedAt)
    {
        private readonly Dictionary<SceneSize, Overlay> built = [];

        public double FiredAt { get; } = firedAt;
        public double? DismissAt { get; set; }

        /// <summary>The logo laid out for a canvas (a 4:3 presentation has a narrower one), built once each.</summary>
        public Overlay For(SceneSize canvas) => built.TryGetValue(canvas, out var overlay) ? overlay : built[canvas] = build(canvas);

        public double ExitDuration
        {
            get
            {
                var overlay = For(SceneSize.Hd);
                return AnimationSequence.ExitDuration(overlay.Objects, overlay.AnimationOrder);
            }
        }
    }

    private readonly List<LogoShowing> cornerLogos = [];

    /// <summary>True while a corner logo is up (or still leaving).</summary>
    public bool HasCornerLogo => cornerLogos.Count > 0;

    /// <summary>True while a corner logo plays its way off.</summary>
    public bool CornerLogoIsLeaving => cornerLogos.Any(logo => logo.DismissAt is not null);

    /// <summary>
    /// Puts a logo in the corner. One already there leaves first, and the new one arrives as soon
    /// as it has gone, so two logos are never on top of each other. Returns the time it arrives.
    /// </summary>
    public double ShowCornerLogo(Func<SceneSize, Overlay> build, double? atHostTime = null)
    {
        var now = atHostTime ?? HostClock();
        var arrives = now;
        foreach (var logo in cornerLogos)
        {
            logo.DismissAt ??= now;
            arrives = Math.Max(arrives, logo.DismissAt.Value + logo.ExitDuration);
        }
        cornerLogos.Add(new LogoShowing(build, arrives));
        Changed?.Invoke();
        return arrives;
    }

    /// <summary>Takes the corner logo off: with a time it plays its way off first, without one it is cut.</summary>
    public void HideCornerLogo(double? atHostTime = null)
    {
        if (cornerLogos.Count == 0) return;
        if (atHostTime is { } at)
        {
            // One that was still waiting for the last to leave never arrives.
            cornerLogos.RemoveAll(logo => logo.DismissAt is null && logo.FiredAt > at);
            foreach (var logo in cornerLogos) logo.DismissAt ??= at;
        }
        else cornerLogos.Clear();
        Changed?.Invoke();
    }

    /// <summary>
    /// Drops the logos that have finished leaving; true when one went. Call on a timer while
    /// <see cref="CornerLogoIsLeaving"/>. This is kept apart from <see cref="SweepFinishedExits"/> on
    /// purpose: a logo going is not a cue ending, so it must not look like one to the rest of the app.
    /// </summary>
    public bool SweepCornerLogos(double? now = null)
    {
        var t = now ?? HostClock();
        if (cornerLogos.RemoveAll(logo => logo.DismissAt is { } at && t >= at + logo.ExitDuration) == 0) return false;
        Changed?.Invoke();
        return true;
    }

    private void AddCornerLogos(AnimatedScene scene, SceneSize canvas)
    {
        foreach (var logo in cornerLogos)
            AddOverlay(scene, logo.For(canvas), canvas, logo.FiredAt, logo.DismissAt, null);
    }
}
