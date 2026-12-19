using NotWin.Core.Widgets;

namespace NotWin.Core.Tests.Widgets;

/// <summary>
/// Life in Dots (user 2026-12-13): elapsed fraction of the year / month / day / hour, rendered as rows of lit dots.
/// </summary>
public sealed class LifeInDotsTests
{
    [Fact]
    public void Fractions_AtStartOfYear_AreNearZero()
    {
        var (year, month, day, hour) = LifeInDots.Fractions(new DateTime(2026, 1, 1, 0, 0, 0));
        Assert.Equal(0, year, 3);
        Assert.Equal(0, month, 3);
        Assert.Equal(0, day, 3);
        Assert.Equal(0, hour, 3);
    }

    [Fact]
    public void Fractions_AtMidPoints_MatchExpected()
    {
        // Noon on 16 Jan: half the day; just under half of a 31-day month; just under one twelfth of the year.
        var (year, month, day, hour) = LifeInDots.Fractions(new DateTime(2026, 1, 16, 12, 0, 0));
        Assert.Equal(0.5, day, 3);
        Assert.Equal(0.0, hour, 3); // 12:00:00 is the very start of the 12th hour
        Assert.InRange(month, 0.48, 0.52);
        Assert.InRange(year, 0.03, 0.06);
    }

    [Fact]
    public void Fractions_AtHalfPastTheHour_IsHalfTheHour()
    {
        var (_, _, _, hour) = LifeInDots.Fractions(new DateTime(2026, 6, 1, 9, 30, 0));
        Assert.Equal(0.5, hour, 3);
    }

    [Theory]
    [InlineData(0.0, 24, 0)]
    [InlineData(1.0, 24, 24)]
    [InlineData(0.5, 24, 12)]
    [InlineData(0.01, 24, 1)] // a just-started period still lights one dot
    [InlineData(0.99, 24, 24)] // ceiling, but not "full" until it truly reaches 1 — 0.99*24 = 23.76 -> 24 is fine
    public void Lit_CountsDots(double fraction, int total, int expected) =>
        Assert.Equal(expected, LifeInDots.Lit(fraction, total));
}
