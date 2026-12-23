using NotWin.Core.Launcher;

namespace NotWin.Core.Tests.Launcher;

public class HomeGridTests
{
    // Eight pins in rows of six (6 + 2), then four recent files in rows of two.
    private static int Go(int at, HomeMove move, int pins = 8, int recents = 4) => HomeGrid.Move(at, move, pins, 6, recents, 2);

    [Theory]
    [InlineData(-1, HomeMove.Down, 0)] [InlineData(-1, HomeMove.Up, 0)] [InlineData(-1, HomeMove.Right, 0)] // nothing chosen yet: the first
    [InlineData(0, HomeMove.Left, 0)] [InlineData(5, HomeMove.Right, 6)] [InlineData(11, HomeMove.Right, 11)]
    [InlineData(1, HomeMove.Down, 7)] [InlineData(4, HomeMove.Down, 7)] // a short last row: its last one
    [InlineData(6, HomeMove.Down, 8)] [InlineData(8, HomeMove.Down, 10)] [InlineData(11, HomeMove.Down, 11)]
    [InlineData(10, HomeMove.Up, 8)] [InlineData(8, HomeMove.Up, 6)] [InlineData(9, HomeMove.Up, 7)] [InlineData(7, HomeMove.Up, 1)] [InlineData(3, HomeMove.Up, 3)]
    public void Arrows_FollowTheRows(int from, HomeMove move, int to) => Assert.Equal(to, Go(from, move));

    [Fact]
    public void AnyMix_StaysInside()
    {
        Assert.Equal(-1, Go(0, HomeMove.Down, 0, 0));
        for (var pins = 0; pins < 15; pins++)
            for (var recents = 0; recents < 5; recents++)
                for (var at = -1; at < pins + recents; at++)
                    foreach (var move in Enum.GetValues<HomeMove>())
                        Assert.InRange(Go(at, move, pins, recents), pins + recents == 0 ? -1 : 0, Math.Max(pins + recents - 1, -1));
    }

    [Fact]
    public void Down_ReachesTheRecentFiles_FromAFullRow()
    {
        Assert.Equal(12, Go(7, HomeMove.Down, 12)); // left half: the left file
        Assert.Equal(13, Go(11, HomeMove.Down, 12)); // right half: the right one
        Assert.Equal(0, Go(-1, HomeMove.Down, 0));
    }
}
