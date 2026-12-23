using NotWin.Core;

namespace NotWin.Core.Tests;

public sealed class GlideTests
{
    private static List<double> Run(Glide g, double up = 1e6, double down = 1e6, double scale = 1.25)
    {
        var steps = new List<double>();
        while (g.Moving && steps.Count < 500) steps.Add(g.Step(1 / 60.0, up, down, scale));
        return steps;
    }

    [Fact]
    public void OneClick_IsShorterThanWpfsJump_AndSpreadOverFrames()
    {
        var g = new Glide();
        g.Push(Glide.Way(-120, 3));
        var steps = Run(g);
        Assert.Equal(36, steps.Sum(), 0.5);
        Assert.InRange(steps.Count, 10, 40); // a sixth to two thirds of a second
        Assert.True(steps.Max() < 10);
        Assert.All(steps.Zip(steps.Skip(1)), p => Assert.True(p.Second <= p.First + 0.81)); // it slows down, a pixel's rounding aside
        Assert.All(steps, s => Assert.Equal(Math.Round(s * 1.25), s * 1.25, 1e-9)); // whole pixels
    }

    [Theory]
    [InlineData(60)]
    [InlineData(144)]
    [InlineData(1000)]
    public void ItTakesTheSameTimeOnEveryDisplay(int hertz)
    {
        var g = new Glide();
        g.Push(36);
        var (moved, frames) = (0.0, 0);
        while (g.Moving && frames < 9999) { moved += g.Step(1.0 / hertz, 1e6, 1e6, 1.25); frames++; }
        Assert.Equal(36, moved, 0.5);
        Assert.InRange(frames / (double)hertz, 0.25, 0.55);
    }

    [Fact]
    public void Clicks_AddUp_ButTurningRoundIsAtOnce()
    {
        var g = new Glide();
        g.Push(36); g.Push(36);
        Assert.Equal(72, g.Left);
        g.Push(-36);
        Assert.Equal(-36, g.Left);
    }

    [Fact]
    public void ItStopsAtTheEnd()
    {
        var g = new Glide();
        g.Push(500);
        Assert.True(g.Step(1 / 60.0, 0, 0) == 0 && !g.Moving);
        g.Push(500);
        g.Step(1 / 60.0, 0, 20);
        Assert.True(g.Left < 20);
    }
}
