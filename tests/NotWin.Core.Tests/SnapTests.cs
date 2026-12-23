using NotWin.Core;
using NotWin.Core.Snap;

namespace NotWin.Core.Tests;

public class SnapTests
{
    [Theory, InlineData(1920, 1080), InlineData(1080, 1920), InlineData(1000, 700)]
    public void EveryLayoutFillsTheScreenOnce(double w, double h)
    {
        foreach (var l in SnapLayouts.For(w, h))
        {
            Assert.Equal(1, l.Sum(z => z.W * z.H), 6);
            Assert.All(l, z => Assert.True(z.X >= 0 && z.Y >= 0 && z.X + z.W <= 1.000001 && z.Y + z.H <= 1.000001));
        }
    }

    [Fact]
    public void TheGapIsTheSameEverywhere()
    {
        var work = new RectI(0, 40, 1920, 1080);
        var (l, r) = (SnapLayouts.Place(new(0, 0, .5, 1), work, 8), SnapLayouts.Place(new(.5, 0, .5, 1), work, 8));
        Assert.Equal((8, 48, 1072), (l.Left, l.Top, l.Bottom));
        Assert.Equal(8, r.Left - l.Right);
        Assert.Equal(1912, r.Right);
    }

    [Fact]
    public void ItComesAtTheNotchAndStaysNearThePicker()
    {
        var reach = new SnapReach(1.5);
        var picker = new RectI(500, 87, 1420, 230);
        Assert.False(reach.Moved(new(960, 400), 960, 0, default));
        Assert.False(reach.Moved(new(300, 10), 960, 0, default));
        Assert.True(reach.Moved(new(900, 20), 960, 0, default));
        Assert.True(reach.Moved(new(520, 200), 960, 0, picker));
        Assert.False(reach.Moved(new(960, 500), 960, 0, picker));
        Assert.False(reach.Moved(new(960, 200), 960, 0, default)); // gone: it has to come back to the notch
    }
}
