using MxU.Slides.Audio;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Tests;

public class SpotterChannelsTests
{
    [Fact]
    public void AFourInputCardOffersBothAndEachInputAlone()
    {
        var choices = SpotterChannels.Choices(4);
        Assert.Equal(["Inputs 1–2", "Input 1 only", "Input 2 only", "Input 3 only", "Input 4 only"], choices.Select(c => c.Label));
        Assert.Equal([null, 0, 1, 2, 3], choices.Select(c => c.Channel));
    }

    [Fact]
    public void AOneInputMicrophoneHasOnlyOneChoice() =>
        Assert.Equal([(null, "Input 1")], SpotterChannels.Choices(1));

    [Fact]
    public void TheChosenInputIsHeardAloneAndAMissingOneFallsBackToOneAndTwo()
    {
        Assert.Equal(new InputChannelSelection.Mono(2), SpotterChannels.Selection(2, 4));
        Assert.Equal(InputChannelSelection.Default, SpotterChannels.Selection(null, 4));
        // The card was swapped for a two-input one: input 3 no longer exists.
        Assert.Equal(InputChannelSelection.Default, SpotterChannels.Selection(2, 2));
    }
}
