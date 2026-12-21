using MxU.Slides.Core.Motion;
using MxU.Slides.Core.Openers;

namespace MxU.Slides.Core.Tests.Openers;

/// <summary>
/// Phase 25's title collection, none of which draws anything: the fifteen new looks (each its own
/// set piece, on a shelf), the ready-made title cards (every moment covered, every one pointing at
/// things that exist), and the set piece's timing in the plan.
/// </summary>
public sealed class TitleCollectionTests
{
    private static IEnumerable<OpenerLook> NewLooks => OpenerLooks.All.Skip(7);

    [Fact]
    public void FifteenNewLooksEachWithItsOwnSetPiece()
    {
        Assert.Equal(15, NewLooks.Count());
        Assert.Equal(OpenerLooks.All.Count, OpenerLooks.All.Select(l => l.Id).Distinct().Count());
        // Every new look has a set piece, and no two share one.
        Assert.All(NewLooks, l => Assert.NotEqual(TitleScene.None, l.Style.Scene));
        Assert.Equal(15, NewLooks.Select(l => l.Style.Scene).Distinct().Count());
        // The old looks are as they were: no set piece, no delay.
        Assert.All(OpenerLooks.All.Take(7), l => Assert.Equal((TitleScene.None, 0.0), (l.Style.Scene, l.Style.Delay)));
        Assert.All(NewLooks, l => Assert.InRange(l.Style.Delay, 0, 2));
        // Every shelf has looks, and the shelves hold every look once.
        Assert.Equal(Enum.GetValues<LookGroup>().Length, OpenerLooks.Shelves().Count());
        Assert.Equal(OpenerLooks.All.Count, OpenerLooks.Shelves().Sum(s => s.Looks.Count));
        Assert.All(OpenerLooks.All, l => Assert.NotNull(MotionPalette.Find(l.Palette)));
        Assert.All(OpenerLooks.All, l => Assert.NotNull(MotionStyles.Find(l.Background)));
        Assert.All(OpenerLooks.All, l => Assert.False(string.IsNullOrWhiteSpace(l.Description)));
    }

    [Fact]
    public void EveryMomentHasAReadyMadeCard()
    {
        string[] moments =
        [
            "welcome", "welcome-warm", "welcome-home", "welcome-yoruba", "notices", "praise-worship", "the-word", "offering", "prayer",
            "communion", "baptism", "dedication", "testimony", "altar-call", "benediction", "sermon-series", "guest-speaker",
            "thanksgiving", "harvest", "fathers-day", "mothers-day", "easter", "palm-sunday", "pentecost", "christmas",
            "carol-service", "watch-night", "new-year", "youth-sunday", "childrens-sunday", "anniversary", "wedding", "memorial",
        ];
        Assert.All(moments, id => Assert.NotNull(TitleCards.Find(id)));
        Assert.Equal(TitleCards.All.Count, TitleCards.All.Select(c => c.Id).Distinct().Count());
        Assert.Null(TitleCards.Find("nothing"));
        Assert.All(TitleCards.All, card =>
        {
            var recipe = card.Recipe;
            Assert.Equal(OpenerKind.Welcome, recipe.Kind);
            Assert.NotNull(OpenerLooks.Find(recipe.Look));
            Assert.True(recipe.Palette is null || MotionPalette.Find(recipe.Palette) is not null, $"{card.Id}: palette {recipe.Palette}");
            Assert.True(recipe.Background is null || MotionStyles.Find(recipe.Background) is not null, $"{card.Id}: background {recipe.Background}");
            // Tidying the recipe changes nothing: it's already in range.
            var tidy = recipe.Normalized();
            Assert.Equal((recipe.Look, recipe.Palette, recipe.Background, recipe.Seconds), (tidy.Look, tidy.Palette, tidy.Background, tidy.Seconds));
            Assert.False(string.IsNullOrWhiteSpace(recipe.Title));
            Assert.Null(recipe.Picture); // The logo is the volunteer's to add.
        });
        // The Yoruba welcome is spelt with its tone marks and under-dots.
        Assert.Equal("Ẹ káàbọ̀", TitleCards.Find("welcome-yoruba")!.Recipe.Title);
        // Every shelf has cards, in the shelves' order.
        Assert.Equal(Enum.GetValues<LookGroup>(), TitleCards.Shelves().Select(s => s.Group));
        // Together the cards use most of the new looks.
        Assert.True(TitleCards.All.Select(c => c.Recipe.Look).Distinct().Count() >= 14);
    }

    [Fact]
    public void TheSetPieceComesInHoldsAndGoes()
    {
        foreach (var look in NewLooks)
        {
            var plan = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Welcome) with { Look = look.Id, Seconds = 10 });
            var start = plan.FrameAt(0).Stage!;
            var middle = plan.FrameAt(5).Stage!;
            var end = plan.FrameAt(plan.Seconds - 0.01).Stage!;
            Assert.Equal(look.Style.Scene, middle.Scene);
            Assert.Equal((0.0, 0.0), (start.In, start.Out));
            Assert.Equal((1.0, 0.0), (middle.In, middle.Out));
            Assert.True(end.Out > 0.9, $"{look.Id} hasn't gone at the end: {end.Out}");
            Assert.True(middle.Landed > 0 && start.Landed < 0, look.Id);
            // The title lands later for a look that waits for its set piece.
            Assert.True(plan.TitleLands >= OpenerPlan.For(OpenerRecipe.For(OpenerKind.Welcome)).TitleLands - 1e-9);
            // In a loop the set piece is simply there.
            var loop = OpenerPlan.For(OpenerRecipe.For(OpenerKind.Offering) with { Look = look.Id }).FrameAt(3).Stage!;
            Assert.True(loop.Held && loop.In == 1 && loop.Out == 0, look.Id);
        }
        // The old looks have none, and a montage never does.
        Assert.Null(OpenerPlan.For(OpenerRecipe.For(OpenerKind.Welcome) with { Look = "cinematic" }).FrameAt(5).Stage);
        Assert.Null(OpenerPlan.For(OpenerRecipe.For(OpenerKind.Montage) with { Look = "glass" }).FrameAt(1).Stage);
    }
}
