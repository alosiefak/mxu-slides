using MxU.Slides.Core.Countdown;

namespace MxU.Slides.Windows.Infrastructure;

// Phase 28: the countdown film that reaches zero at an exact time (Core/Countdown/CountdownPlan.cs).
// Per PC: the laptop that runs the show is the one that starts it. Never in a shared document.
public sealed partial class AppSettings
{
    /// <summary>The film, when it lands, and whether it is waiting to go; null until first set.</summary>
    public CountdownPlan? Countdown { get; set; }
}
