using NotWin.Core;

namespace NotWin.Core.Tests;

public class WindowOpeningTests
{
    private static readonly (double, double) Work = (1536, 864), Least = (900, 560), Start = (1300, 820);

    [Fact]
    public void ANewWindowStaysClearOfTheNotchAndTheDock()
    {
        var at = WindowOpening.At(Work, Least, Start, null);
        Assert.Equal((118, 50, 1300, 732), at);
        Assert.Equal(864 - 82, at.Top + at.Height);
    }

    [Fact]
    public void TheSizeItAlwaysHadIsNotAChoice() => Assert.Equal(732, WindowOpening.At(Work, Least, Start, Start).Height);

    [Fact]
    public void AChosenSizeIsKept()
    {
        Assert.Equal((68, 7, 1400, 850), WindowOpening.At(Work, Least, Start, (1400, 850)));
        Assert.Equal((268, 116, 1000, 600), WindowOpening.At(Work, Least, Start, (1000, 600)));
    }

    [Fact]
    public void ASmallScreenGivesWhatItHas() => Assert.Equal((0, 0, 800, 500), WindowOpening.At((800, 500), Least, Start, null));
}
