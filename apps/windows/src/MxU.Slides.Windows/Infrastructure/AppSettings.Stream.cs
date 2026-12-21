using MxU.Slides.Core.Outputs;

namespace MxU.Slides.Windows.Infrastructure;

// Phase 23: the stream output's setup on this PC (Core/Outputs/StreamOutput.cs). Per PC, because it
// names this laptop's screens and its ATEM; never in a shared library document.
public sealed partial class AppSettings
{
    /// <summary>The stream output, once Set up the stream… has run; null before (every screen as before Phase 23).</summary>
    public StreamSetup? Stream { get; set; }
}
