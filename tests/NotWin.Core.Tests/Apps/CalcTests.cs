using NotWin.Core.Calc;

namespace NotWin.Core.Tests.Apps;

public class CalcTests
{
    [Theory]
    [InlineData("1248*1.18", "1472.64")]
    [InlineData("1248 × 1.18 =", "1472.64")]
    [InlineData("2+3*4", "14")]
    [InlineData("(2+3)*4", "20")]
    [InlineData("2^3^2", "512")]
    [InlineData("-2^2", "-4")]
    [InlineData("10%", "0.1")]
    [InlineData("200+10%", "220")]
    [InlineData("200-10%", "180")]
    [InlineData("18% of 1248", "224.64")]
    [InlineData("sqrt(2)*sqrt(2)", "2")]
    [InlineData("√16", "4")]
    [InlineData("sin(30)", "0.5")]
    [InlineData("2(3+4)", "14")]
    [InlineData("0.1+0.2", "0.3")]
    [InlineData("1/3", "0.333333333333")]
    [InlineData("1,250/2", "625")]
    [InlineData("(1+2", "3")]
    public void Sums(string typed, string answer) => Assert.Equal(answer, Sum.Typed(typed) is { } v ? Sum.Show(v) : null);

    [Theory]
    [InlineData("2026")] [InlineData("notepad")] [InlineData("c++")] [InlineData("1/0")] [InlineData("")] [InlineData("a-b")] [InlineData("7-zip")] [InlineData("2+")] [InlineData("sqrt(-1)")] [InlineData("9^999")]
    public void NotSums(string typed) => Assert.Null(Sum.Typed(typed));

    [Fact]
    public void DeepBracketsDoNotCrash() => Assert.Null(Sum.Typed(new string('(', 190) + "1"));

    [Theory]
    [InlineData("1248 mm", "1248 mm", "1.248 m")]
    [InlineData("5 km in miles", "5 km", "3.1069 mi")]
    [InlineData("20 c", "20 °C", "68 °F")]
    [InlineData("98.6f to c", "98.6 °F", "37 °C")]
    [InlineData("2 GB", "2 GB", "2048 MB")]
    public void Converts(string typed, string asked, string answer) => Assert.Equal((asked, answer), Units.Convert(typed));

    [Theory]
    [InlineData("5 km in kg")] [InlineData("5 apples")] [InlineData("km")]
    public void DoesNotConvert(string typed) => Assert.Null(Units.Convert(typed));

    private static Calculator Pressed(string keys)
    {
        var c = new Calculator();
        foreach (var k in keys.Split(' ')) c.Press(k);
        return c;
    }

    [Theory]
    [InlineData("1 2 4 8 × 1 . 1 8 =", "1472.64", "1248 × 1.18")]
    [InlineData("2 + 3 × 4 =", "20", "5 × 4")] // from left to right, as Windows' Standard one
    [InlineData("2 + 3 = =", "8", "5 + 3")]
    [InlineData("2 0 0 + 1 0 % =", "220", "200 + 20")]
    [InlineData("5 ±", "-5", "")]
    [InlineData("1 2 back", "1", "")]
    [InlineData("9 √", "3", "√(9)")]
    [InlineData("4 x² =", "16", "(4)²")]
    [InlineData("8 1/x", "0.125", "1 ÷ (8)")]
    [InlineData("5 + − 2 =", "3", "5 − 2")]
    [InlineData("5 + 7 CE 2 =", "7", "5 + 2")]
    [InlineData("2 + 3 = 7", "7", "")]
    [InlineData("0 . 1 + 0 . 2 =", "0.3", "0.1 + 0.2")]
    public void Keys(string keys, string entry, string line)
    {
        var c = Pressed(keys);
        Assert.Equal((entry, line), (c.Entry, c.Line));
    }

    [Fact]
    public void ZeroIsSaidAndTheNextFigureStartsOver()
    {
        var c = Pressed("5 ÷ 0 =");
        Assert.True(c.Wrong);
        Assert.Equal("Can't divide by zero", c.Line);
        c.Press("7");
        Assert.Equal("7", c.Entry);
        Assert.False(c.Wrong);
    }

    [Fact]
    public void MemoryAndHistory()
    {
        var c = Pressed("6 M+ C 2 + 1 = MR");
        Assert.Equal("6", c.Entry);
        Assert.Equal([new CalcLine("2 + 1", 3)], c.History);
        c.Press("MC");
        Assert.Null(c.Memory);
    }
}

public class MoreCalcTests
{
    [Theory]
    [InlineData("5!", 180, "120")]
    [InlineData("10 mod 4", 180, "2")]
    [InlineData("asin(1)", 180, "90")]
    [InlineData("sin(π÷2)", Math.PI, "1")]
    [InlineData("tan(90)", 180, null)]
    [InlineData("ln(e)", 180, "1")]
    [InlineData("exp(0)+2^10", 180, "1025")]
    [InlineData("28!", 180, null)]
    public void Scientific(string typed, double turn, string? answer) => Assert.Equal(answer, Sum.Evaluate(typed, turn) is { } v ? Sum.Show(v) : null);

    private static Programmer Pressed(int radix, int bits, string keys)
    {
        var p = new Programmer();
        p.Resize(bits);
        p.Use(radix);
        foreach (var k in keys.Split(' ')) p.Press(k);
        return p;
    }

    [Theory]
    [InlineData(16, 64, "F F AND 0 F =", 15)]
    [InlineData(10, 8, "1 2 7 + 1 =", -128)]
    [InlineData(10, 8, "1 2 8", 12)] // does not fit
    [InlineData(16, 8, "F F", -1)]
    [InlineData(10, 64, "1 << 1 0 =", 1024)]
    [InlineData(2, 16, "1 0 1 2 1", 11)] // 2 is no binary figure
    [InlineData(10, 32, "5 NOT", -6)]
    [InlineData(10, 64, "2 + 3 × 4 =", 20)]
    [InlineData(16, 16, "A B back", 10)]
    [InlineData(10, 64, "7 mod 4 =", 3)]
    public void Programmers(int radix, int bits, string keys, long value) => Assert.Equal(value, Pressed(radix, bits, keys).Value);

    [Fact]
    public void AllBasesAtOnce()
    {
        var p = Pressed(10, 64, "4 0 9 5 0");
        Assert.Equal(["9FF6", "40,950", "117 766", "1001 1111 1111 0110"], new[] { 16, 10, 8, 2 }.Select(p.Show));
        p.Flip(0);
        Assert.Equal(40951, p.Value);
        Assert.Equal("FFFF", Pressed(10, 16, "1 ±").Show(16));
        var zero = Pressed(10, 64, "5 ÷ 0 =");
        Assert.True(zero.Wrong);
        zero.Press("3");
        Assert.Equal((false, 3L), (zero.Wrong, zero.Value));
    }

    [Fact]
    public void Dates()
    {
        Assert.Equal("1 year, 1 month, 1 week, 2 days", DateSpan.Say(new(2025, 11, 14), new(2026, 12, 23)));
        Assert.Equal("1 month", DateSpan.Say(new(2026, 2, 28), new(2026, 1, 28)));
        Assert.Equal("1 month, 1 day", DateSpan.Say(new(2026, 1, 31), new(2026, 3, 1)));
        Assert.Equal(new DateOnly(2028, 2, 29), DateSpan.Add(new(2026, 1, 31), 2, 1, 0));
        Assert.Null(DateSpan.Add(new(2026, 1, 1), 9000, 0, 0));
    }

    [Fact]
    public void ConverterKnowsEveryPair()
    {
        foreach (var kind in Units.Kinds)
            foreach (var a in Units.Of(kind))
                foreach (var b in Units.Of(kind))
                {
                    var there = Units.Between(5, a, b);
                    Assert.True(there is not null, a + " " + b);
                    Assert.InRange(Units.Between(there!.Value, b, a)!.Value, 4.9999m, 5.0001m);
                }
        Assert.Equal(373.15m, Units.Between(100, "°C", "K"));
        Assert.Null(Units.Between(1, "kg", "m"));
    }

    [Fact]
    public void TheLauncherAnswers()
    {
        var a = Answer.For("1248 × 1.18")!;
        Assert.Equal(("1248 × 1.18 =", "1472.64", ""), (a.Asked, a.Value, a.Unit));
        Assert.Equal([("Also", "18% of 1248", "224.64"), ("Units", "1248 mm", "1.248 m")], a.More);
        Assert.Equal(("5 km", "3.1069", "mi"), (Answer.For("5 km to miles")!.Asked, Answer.For("5 km to miles")!.Value, Answer.For("5 km to miles")!.Unit));
        Assert.Null(Answer.For("7-zip"));
        Assert.Null(Answer.For("notepad"));
    }
}
