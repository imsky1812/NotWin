using NotWin.Core.Calc;

namespace NotWin.Core.Tests.Apps;

public class CurveTests
{
    [Theory]
    [InlineData("x^2 - 3", 2, 1)]
    [InlineData("y = -x^2", 3, -9)]
    [InlineData("f(x)=2x(x+1)", 2, 12)]
    [InlineData("2xsin(x)", 0, 0)]
    [InlineData("exp(x)", 0, 1)]
    [InlineData("max", 0, double.NaN)]
    [InlineData("sqrt(x)", -1, double.NaN)]
    [InlineData("1/x", 0, double.NaN)]
    [InlineData("x × 2 ÷ 4", 6, 3)]
    public void Values(string typed, double x, double y) => Assert.Equal(y, Curve.Read(typed, Math.PI)?.At(x) ?? double.NaN, 9);

    [Theory]
    [InlineData("ln(x - 100)", true)] // no value near the middle, but well written
    [InlineData("1/(x-1)", true)]
    [InlineData("sqrt(-1)", true)]
    [InlineData("abc(x)", false)]
    [InlineData("x +", false)]
    [InlineData("", false)]
    [InlineData("(((x", true)]
    public void SaysWhatCannotBeRead(string typed, bool good) => Assert.Equal(good, Curve.Read(typed, Math.PI) is not null);

    [Fact]
    public void BreaksWhereItJumps()
    {
        Assert.Equal(2, Curve.Read("1/x", Math.PI)!.Line(-10, 10, 333, 20).Count);
        Assert.Single(Curve.Read("1000x", Math.PI)!.Line(-10, 10, 333, 20)); // steep, but one line
        Assert.Single(Curve.Read("sqrt(x)", Math.PI)!.Line(-10, 10, 100, 20));
        Assert.Equal(7, Curve.Read("tan(x)", Math.PI)!.Line(-10, 10, 360, 20).Count);
    }

    [Theory]
    [InlineData(20, 8, 5)]
    [InlineData(8, 8, 1)]
    [InlineData(0.15, 8, 0.02)]
    [InlineData(1000, 8, 200)]
    public void Steps(double span, int lines, double step) => Assert.Equal(step, Curve.Step(span, lines), 9);

    [Fact]
    public void Money()
    {
        var m = MoneyRates.Read("<a xmlns='x'><Cube><Cube time='2026-12-22'><Cube currency='USD' rate='1.25'/><Cube currency='JPY' rate='160.5'/><Cube currency='XXX' rate='-1'/></Cube></Cube></a>")!;
        Assert.Equal(new DateOnly(2026, 12, 22), m.Day);
        Assert.Equal(3, m.Rates.Count);
        Assert.Equal(128.4m, m.Between(1, "USD", "JPY"));
        Assert.Equal(0.8m, m.Between(1, "USD", "EUR"));
        Assert.Equal(0.007788m, m.Between(1, "JPY", "USD"));
        Assert.Null(m.Between(1, "USD", "XXX"));
        Assert.Null(MoneyRates.Read("<html>no"));
        Assert.Null(MoneyRates.Read("<html/>"));
    }
}
