using NotWin.Core.Panel;

namespace NotWin.Core.Tests.Panel;

public class QuickSwitchesTests
{
    [Fact]
    public void TheUsualFiveUntilOneIsChosen()
    {
        Assert.Equal(["dark", "nightlight", "awake", "mic", "notifs"], QuickSwitches.Shown(null));
        Assert.Equal(5, QuickSwitches.Shown([]).Count);
        Assert.Equal(["mic", "saver"], QuickSwitches.Shown(["mic", "nonsense", "saver", "mic"]));
    }

    [Fact]
    public void AddsAndTakesAwayButKeepsTheLast()
    {
        Assert.Equal(["dark", "nightlight", "awake", "mic", "notifs", "saver"], QuickSwitches.Flip(null, "saver"));
        Assert.Equal(["mic"], QuickSwitches.Flip(["dark", "mic"], "dark"));
        Assert.Equal(["mic"], QuickSwitches.Flip(["mic"], "mic"));
        Assert.Equal(["mic"], QuickSwitches.Flip(["mic"], "nonsense"));
    }

    [Theory]
    [InlineData(30, 80, 30)]
    [InlineData(30, 30, 25)]
    [InlineData(30, 12, 7)]
    [InlineData(30, 3, 0)]
    public void OffGoesBackUnlessThatKeepsItOn(int usual, int battery, int off) => Assert.Equal(off, SaverRule.Off(usual, battery));
}
