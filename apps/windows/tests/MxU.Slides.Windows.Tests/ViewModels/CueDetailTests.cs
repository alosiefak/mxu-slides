using MxU.Slides.Core.Model;
using MxU.Slides.Windows.ViewModels;

namespace MxU.Slides.Windows.Tests.ViewModels;

/// <summary>The line under "NEXT UP" says what Take will do (Preview first, MainViewModel.Cue.cs).</summary>
public class CueDetailTests
{
    [Fact]
    public void TheNextUpLineSaysWhatTakeWillDo()
    {
        Assert.Equal("Image", MainViewModel.CueDetail(new MediaItem { Id = "i", Name = "Logo", MediaKind = MediaKind.Image }));
        Assert.Equal("Video · 2:35 · plays once",
            MainViewModel.CueDetail(new MediaItem { Id = "v", Name = "Film", MediaKind = MediaKind.Video, DurationSeconds = 155.4, Loops = false }));
        Assert.Equal("Video · 0:30 · loops",
            MainViewModel.CueDetail(new MediaItem { Id = "l", Name = "Loop", MediaKind = MediaKind.Video, DurationSeconds = 30, Loops = true }));
        // Nobody measured its length: the line simply leaves it out.
        Assert.Equal("Video · plays once", MainViewModel.CueDetail(new MediaItem { Id = "u", Name = "Clip", MediaKind = MediaKind.Video }));
    }
}
