using NotWin.Core.Clips;

namespace NotWin.Core.Tests;

public sealed class ClipFaceTests
{
    [Fact]
    public void Color_OnlyWhenTheWholeTextIsOne()
    {
        Assert.Equal(((byte)0xD7, (byte)0x19, (byte)0x21), ClipFace.Color(" #D71921\n"));
        Assert.Equal(((byte)0xFF, (byte)0xAA, (byte)0x00), ClipFace.Color("#fa0"));
        foreach (var t in new[] { null, "", "#", "D71921", "#D7192", "#GGGGGG", "#D71921 red", "#12345678" }) Assert.Null(ClipFace.Color(t));
    }

    [Fact]
    public void OneLine_JoinsLinesAndCutsLongText()
    {
        Assert.Equal("a b c", ClipFace.OneLine("  a\r\n\tb   c \n"));
        Assert.Equal("", ClipFace.OneLine(null));
        Assert.Equal(300, ClipFace.OneLine(new string('x', 5000)).Length);
    }
}
