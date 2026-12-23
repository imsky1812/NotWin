using NotWin.Core.Tools;
using NotWin.Core.Viewer;
using Xunit;

namespace NotWin.Core.Tests.Apps;

public class PhotoMathTests
{
    private static byte[] One(byte b, byte g, byte r, Tone t) { byte[] p = [b, g, r, 200]; t.Apply(p, 1, 1); return p; }

    [Fact]
    public void PlainToneChangesNothing()
    {
        Assert.True(new Tone().IsPlain);
        for (var i = 0; i < 256; i += 15) Assert.Equal([(byte)i, 7, 250, 200], One((byte)i, 7, 250, new()));
    }

    [Fact]
    public void SlidersGoTheirWay()
    {
        Assert.True(One(100, 100, 100, new(Light: 0.5))[0] > 100);
        Assert.True(One(100, 100, 100, new(Light: -0.5))[0] < 100);
        Assert.True(One(200, 200, 200, new(Contrast: 0.5))[0] > 200 && One(50, 50, 50, new(Contrast: 0.5))[0] < 50);
        var warm = One(100, 100, 100, new(Warmth: 1));
        Assert.True(warm[2] > 100 && warm[0] < 100);
        var grey = One(20, 120, 220, new(Colour: -1));
        Assert.True(grey[0] == grey[1] && grey[1] == grey[2]);
        Assert.Equal(200, grey[3]);
    }

    [Fact]
    public void ShadeDarkensTheCornersOnly()
    {
        var p = Enumerable.Repeat((byte)200, 9 * 9 * 4).ToArray();
        new Tone(Shade: 0.8).Apply(p, 9, 9);
        Assert.Equal(200, p[(4 * 9 + 4) * 4]);
        Assert.InRange(p[0], 0, 60);
    }

    [Fact]
    public void FourTurnsComeBack()
    {
        for (var o = 1; o <= 8; o++) Assert.Equal(o, PhotoMath.TurnRight(PhotoMath.TurnRight(PhotoMath.TurnRight(PhotoMath.TurnRight(o)))));
        Assert.Equal(6, PhotoMath.TurnRight(1));
    }

    [Theory]
    [InlineData(Grip.Right | Grip.Bottom)]
    [InlineData(Grip.Left | Grip.Top)]
    [InlineData(Grip.Right)]
    [InlineData(Grip.Top)]
    public void ShapeKeepsRatioAndStaysInside(Grip g)
    {
        RectI all = new(0, 0, 1200, 760), r = new(100, 100, 1100, 700);
        var s = PhotoMath.Shape(r, g, 1, all);
        Assert.InRange((double)(s.Right - s.Left) / (s.Bottom - s.Top), 0.99, 1.01);
        Assert.True(s.Left >= 0 && s.Top >= 0 && s.Right <= 1200 && s.Bottom <= 760);
    }

    [Fact]
    public void LargestAndCover()
    {
        Assert.Equal(new RectI(220, 0, 980, 760), PhotoMath.Largest(1200, 760, 1));
        Assert.Equal(1, PhotoMath.Cover(100, 50, 0), 6);
        Assert.True(PhotoMath.Cover(100, 50, 5) > 1.1);
    }
}
