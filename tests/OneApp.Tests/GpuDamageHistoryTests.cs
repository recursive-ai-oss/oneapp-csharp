using OneRender.Painting;

namespace OneApp.Tests;

public sealed class GpuDamageHistoryTests
{
    private static bool Plan(GpuDamageHistory h, int age, out List<PixelCopy> moves, out List<RectI> draw, out List<RectI> present)
    {
        moves = [];
        draw = [];
        present = [];
        return h.TryPlan(age, 1000, 800, moves, draw, present);
    }

    [Fact]
    public void AnImageWithoutAnAgeIsDrawnWhole()
    {
        var h = new GpuDamageHistory();
        h.Add(true, [new RectI(10, 10, 20, 20)], default);
        Assert.False(Plan(h, 0, out _, out _, out _));
        Assert.False(Plan(h, 2, out _, out _, out _));
    }

    [Fact]
    public void AFullFrameSinceTheImageWasShownMeansDrawWhole()
    {
        var h = new GpuDamageHistory();
        h.Add(true, [new RectI(0, 0, 5, 5)], default);
        h.Add(false, [], default);
        h.Add(true, [new RectI(0, 0, 5, 5)], default);
        Assert.False(Plan(h, 2, out _, out _, out _));
        Assert.True(Plan(h, 1, out _, out var draw, out var present));
        Assert.Single(draw);
        Assert.Single(present);
    }

    [Fact]
    public void TheDamageOfEveryFrameSinceTheImageWasShownIsDrawn()
    {
        var h = new GpuDamageHistory();
        h.Add(true, [new RectI(0, 0, 10, 10)], default);
        h.Add(true, [new RectI(900, 700, 10, 10)], default);
        Assert.True(Plan(h, 2, out _, out var draw, out var present));
        Assert.Equal(2, draw.Count);
        Assert.Equal([new RectI(900, 700, 10, 10)], present);
    }

    [Fact]
    public void AMoveIsReplayedAndTheStaleAreaTravelsWithTheKeptPixels()
    {
        var h = new GpuDamageHistory();
        // Frame 1 redraws a strip at y 100..120; frame 2 scrolls the pixels of 0..800 up by 50 and draws the strip that came into view.
        h.Add(true, [new RectI(0, 100, 1000, 20)], default);
        var copy = new PixelCopy(new RectI(0, 0, 1000, 750), 0, -50);
        h.Add(true, [new RectI(0, 750, 1000, 50)], copy);
        Assert.True(Plan(h, 2, out var moves, out var draw, out var present));
        Assert.Single(moves);
        Assert.Equal(copy, moves[0]);
        // The stale strip was at y 100..120 in the image; after the move its pixels are at y 50..70.
        Assert.Contains(draw, r => r.Y <= 50 && r.Bottom >= 70);
        Assert.Contains(draw, r => r.Y <= 750 && r.Bottom >= 800);
        Assert.Contains(new RectI(0, 0, 1000, 750), present);
    }

    [Fact]
    public void ManyScatteredRectanglesAreJoinedToAtMostEight()
    {
        var h = new GpuDamageHistory();
        var regions = Enumerable.Range(0, 20).Select(i => new RectI(i * 45, i * 35, 12, 12)).ToList();
        h.Add(true, regions, default);
        Assert.True(Plan(h, 1, out _, out var draw, out _));
        Assert.True(draw.Count <= 8);
        foreach (var region in regions)
        {
            Assert.Contains(draw, d => d.X <= region.X && d.Y <= region.Y && d.Right >= region.Right && d.Bottom >= region.Bottom);
        }
    }

    [Fact]
    public void ADrawnAreaThatCoversMostOfTheImageIsDrawnWhole()
    {
        var h = new GpuDamageHistory();
        h.Add(true, [new RectI(0, 0, 1000, 700)], default);
        Assert.False(Plan(h, 1, out _, out _, out _));
    }
}
