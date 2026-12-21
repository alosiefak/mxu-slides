using MxU.Slides.Audio;

namespace MxU.Slides.Windows.ViewModels;

/// <summary>
/// The scripture spotter's "which input" choice. A USB sound card with several inputs can carry the
/// pulpit microphone on any one of them (say the desk's aux on input 3), so the spotter can hear
/// inputs 1–2 together (the default, right for a stereo card or a laptop microphone) or one input alone.
/// </summary>
public static class SpotterChannels
{
    /// <summary>The choices for a card with <paramref name="channelCount"/> inputs: (setting, label). Null is "Inputs 1–2".</summary>
    public static IReadOnlyList<(int? Channel, string Label)> Choices(int channelCount)
    {
        var list = new List<(int?, string)> { (null, channelCount <= 1 ? "Input 1" : "Inputs 1–2") };
        if (channelCount > 1)
            for (var i = 0; i < channelCount; i++) list.Add((i, $"Input {i + 1} only"));
        return list;
    }

    /// <summary>What to open: the chosen input alone, or inputs 1–2 when none is chosen or the card no longer has that input.</summary>
    public static InputChannelSelection Selection(int? channel, int channelCount) =>
        channel is { } c && c >= 0 && c < channelCount ? new InputChannelSelection.Mono(c) : InputChannelSelection.Default;
}
