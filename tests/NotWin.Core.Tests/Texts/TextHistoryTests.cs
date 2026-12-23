using NotWin.Core.Texts;

namespace NotWin.Core.Tests.Texts;

public class TextHistoryTests
{
    private static readonly DateTime T = new(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void AWordIsOneStep()
    {
        var h = new TextHistory("");
        var typed = "";
        var n = 0;
        foreach (var c in "one two") h.Note(typed += c, T.AddMilliseconds(100 * n++));
        Assert.Equal(new TextEdit(3, 4, "", 3), h.Undo());
        Assert.Equal("one", h.Now);
        h.Undo();
        Assert.Equal("", h.Now);
        Assert.Null(h.Undo());
        h.Redo(); h.Redo();
        Assert.Equal("one two", h.Now);
        Assert.False(h.CanRedo);
    }

    [Fact]
    public void AChangeAfterUndoForgetsRedo()
    {
        var h = new TextHistory("a");
        h.Note("ab", T);
        h.Undo();
        h.Note("ac", T.AddSeconds(5));
        Assert.False(h.CanRedo);
        h.Undo();
        Assert.Equal("a", h.Now);
    }

    [Theory]
    [InlineData("a\r\nb", "a\r\n\r\nb")]
    [InlineData("a\r\n\r\nb", "a\r\nb")]
    [InlineData("aaa", "aa")]
    [InlineData("x\r\ny", "z")]
    [InlineData("", "\r\n")]
    [InlineData("a\r\nb", "ab")]
    public void EveryChangeGoesBackAndForth(string from, string to)
    {
        var h = new TextHistory(from);
        h.Note(to, T);
        var u = h.Undo()!;
        Assert.Equal(from, h.Now);
        Assert.Equal(from, to[..u.At] + u.Put + to[(u.At + u.Length)..]);
        Assert.False(u.At > 0 && u.At < to.Length && to[u.At] == '\n' && to[u.At - 1] == '\r'); // never between \r and \n
        h.Redo();
        Assert.Equal(to, h.Now);
    }
}
