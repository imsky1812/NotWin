using NotWin.Core.Viewer;

namespace NotWin.Core.Tests.Apps;

public class TrimTests
{
    [Fact]
    public void TheEndsNeverPass()
    {
        var t = new TrimRange(10);
        Assert.True(t.Whole);
        t.From(4); t.To(6);
        Assert.Equal((4, 6, false), (t.Start, t.End, t.Whole));
        t.From(9);
        Assert.Equal(6 - TrimRange.Least, t.Start, 9);
        t.To(-3);
        Assert.Equal(6, t.End, 9);
        t.To(99); t.From(-1); t.From(double.NaN);
        Assert.Equal((0, 10), (t.Start, t.End));
        Assert.False(new TrimRange(0.1).Possible);
        new TrimRange(0).From(1);
    }

    [Theory]
    [InlineData(0, "0:00.0")]
    [InlineData(59.97, "1:00.0")]
    [InlineData(62.44, "1:02.4")]
    [InlineData(3725.5, "1:02:05.5")]
    public void Says(double s, string says) => Assert.Equal(says, TrimRange.Says(s));
}
