using NotWin.Core.Widgets;

namespace NotWin.Core.Tests.Widgets;

/// <summary>The calculator widget's engine (user 2026-12-03): a click-driven four-function calculator.</summary>
public sealed class CalculatorTests
{
    private static Calculator With(Action<Calculator> keys)
    {
        var c = new Calculator();
        keys(c);
        return c;
    }

    [Fact]
    public void StartsAtZero() => Assert.Equal("0", new Calculator().Display);

    [Fact]
    public void TypingBuildsTheNumber()
    {
        var c = With(c => { c.Digit(1); c.Digit(2); c.Digit(0); });
        Assert.Equal("120", c.Display);
    }

    [Fact]
    public void LeadingZeroIsReplaced() => Assert.Equal("5", With(c => { c.Digit(0); c.Digit(5); }).Display);

    [Fact]
    public void Adds()
    {
        var c = With(c => { c.Digit(2); c.Operator(CalcOp.Add); c.Digit(3); c.Equals(); });
        Assert.Equal("5", c.Display);
    }

    [Fact]
    public void ChainsLeftToRight()
    {
        // 2 + 3 × 4 = 20 (no operator precedence, like a pocket calculator)
        var c = With(c => { c.Digit(2); c.Operator(CalcOp.Add); c.Digit(3); c.Operator(CalcOp.Multiply); c.Digit(4); c.Equals(); });
        Assert.Equal("20", c.Display);
    }

    [Fact]
    public void OperatorShowsTheRunningTotal()
    {
        var c = With(c => { c.Digit(2); c.Operator(CalcOp.Add); c.Digit(3); c.Operator(CalcOp.Add); });
        Assert.Equal("5", c.Display); // the second + folds 2+3 first
    }

    [Fact]
    public void DecimalMathIsExact()
    {
        var c = With(c => { c.Digit(0); c.Dot(); c.Digit(1); c.Operator(CalcOp.Add); c.Digit(0); c.Dot(); c.Digit(2); c.Equals(); });
        Assert.Equal("0.3", c.Display); // not 0.30000000000000004
    }

    [Fact]
    public void DotStartsZeroPoint() => Assert.Equal("0.5", With(c => { c.Dot(); c.Digit(5); }).Display);

    [Fact]
    public void OneDotOnly() => Assert.Equal("1.5", With(c => { c.Digit(1); c.Dot(); c.Dot(); c.Digit(5); }).Display);

    [Fact]
    public void DivideByZeroIsError()
    {
        var c = With(c => { c.Digit(7); c.Operator(CalcOp.Divide); c.Digit(0); c.Equals(); });
        Assert.Equal("Error", c.Display);
    }

    [Fact]
    public void ADigitClearsAnError()
    {
        var c = With(c => { c.Digit(7); c.Operator(CalcOp.Divide); c.Digit(0); c.Equals(); c.Digit(5); });
        Assert.Equal("5", c.Display);
    }

    [Fact]
    public void Percent() => Assert.Equal("0.5", With(c => { c.Digit(5); c.Digit(0); c.Percent(); }).Display);

    [Fact]
    public void Negate()
    {
        Assert.Equal("-5", With(c => { c.Digit(5); c.Negate(); }).Display);
        Assert.Equal("0", With(c => c.Negate()).Display); // never "-0"
    }

    [Fact]
    public void Backspace()
    {
        Assert.Equal("12", With(c => { c.Digit(1); c.Digit(2); c.Digit(3); c.Back(); }).Display);
        Assert.Equal("0", With(c => { c.Digit(7); c.Back(); }).Display); // last digit gone -> 0
    }

    [Fact]
    public void ClearResets()
    {
        var c = With(c => { c.Digit(9); c.Operator(CalcOp.Add); c.Digit(9); c.Clear(); });
        Assert.Equal("0", c.Display);
    }

    [Fact]
    public void EntryIsLengthCapped()
    {
        var c = With(c => { for (var i = 0; i < 20; i++) c.Digit(9); });
        Assert.Equal(12, c.Display.Count(char.IsDigit));
    }
}
