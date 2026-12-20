using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Json;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;

namespace MxU.Slides.Core.Tests.Library;

/// <summary>A library saved by an older build gets one-press lyric and verse designs, once, keeping other edits.</summary>
public sealed class OnePressWordsTests : ScratchFolderTest
{
    private static readonly AnimationStep OldExit = new()
    {
        Id = "pack.cleanGeometric.theme.lyrics.text.out", Kind = AnimationKind.Out, Animation = StepAnimation.Fade,
        Trigger = AnimationTrigger.OnClick, DurationSeconds = 0.4,
    };

    private static Slide Lyrics(Theme theme) => theme.Slides!.Single(s => s.Name == "Lyrics");

    [Fact]
    public void AnOlderLibrarysLooksLoseTheirWordExitsOnceAndKeepOtherEdits()
    {
        var library = NewLibrary();
        // As an older build saved it: the words leave on a click, and someone renamed the look.
        var old = StarterPack.CleanGeometric.MakeTheme();
        old.Name = "Our Sunday look";
        var words = Lyrics(old).Objects.First(o => o.AnimationSteps is { Count: > 0 });
        words.AnimationSteps = [.. words.AnimationSteps!, OldExit];
        Lyrics(old).AnimationOrder = [.. Lyrics(old).AnimationOrder ?? [], OldExit.Id];
        library.Save(old);
        Assert.Equal(1, AnimationSequence.AdvanceCount(Lyrics(library.Get<Theme>(old.Id)!).Objects, Lyrics(library.Get<Theme>(old.Id)!).AnimationOrder));

        LibrarySeeder.OnePressWords(library);
        var fixedTheme = library.Get<Theme>(old.Id)!;
        Assert.Equal(0, AnimationSequence.AdvanceCount(Lyrics(fixedTheme).Objects, Lyrics(fixedTheme).AnimationOrder));
        Assert.Equal("Our Sunday look", fixedTheme.Name);

        // Someone adds an exit back by hand: a later launch leaves it.
        var again = MxuJson.Clone(fixedTheme);
        var w = Lyrics(again).Objects.First(o => o.AnimationSteps is { Count: > 0 });
        w.AnimationSteps = [.. w.AnimationSteps!, OldExit];
        library.Save(again);
        LibrarySeeder.OnePressWords(library);
        Assert.Contains(Lyrics(library.Get<Theme>(old.Id)!).Objects.SelectMany(o => o.AnimationSteps ?? []), s => s.Id == OldExit.Id);
    }
}
