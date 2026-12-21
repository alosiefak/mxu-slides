using MxU.Slides.Windows.Views.ServiceBuilder;

namespace MxU.Slides.Windows.Tests.Views;

/// <summary>The Service builder's start-time box reads times as people type them (review b-ux-9).</summary>
public class ServiceBuilderStartTimeTests
{
    [Theory]
    [InlineData("10:30", 10, 30)]
    [InlineData("10.30", 10, 30)]
    [InlineData("10.30am", 10, 30)]
    [InlineData("7:00 pm", 19, 0)]
    [InlineData("12pm", 12, 0)]
    [InlineData("1030", 10, 30)]
    [InlineData("9", 9, 0)]
    public void AStartTimeIsReadAsTyped(string text, int hour, int minute) =>
        Assert.Equal(new TimeOnly(hour, minute), ServiceBuilderWindow.StartTimeOf(text));

    [Theory]
    [InlineData("half ten")]
    [InlineData("25:00")]
    [InlineData("10:75")]
    [InlineData("")]
    public void AStartTimeThatCantBeReadIsNull(string text) => Assert.Null(ServiceBuilderWindow.StartTimeOf(text));
}
