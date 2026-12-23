using NotWin.Core.Clips;

namespace NotWin.Core.Tests.Apps;

public class ClipTests
{
    private static readonly DateTime T = new(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void PinsOutliveCapsAndClear()
    {
        var h = new ClipboardHistory(3, 1);
        h.Add("keep");
        h.Pin(h.Items[0], true);
        foreach (var t in new[] { "a", "b", "c", "d" }) h.Add(t);
        Assert.Equal(["d", "c", "b", "keep"], h.Items.Select(i => i.Text));
        h.Add("keep"); // copied again: moves up, still pinned
        Assert.True(h.Items[0] is { Text: "keep", Pinned: true });
        h.AddImage("one", 1, 1);
        h.Pin(h.Items[0], true);
        h.AddImage("two", 1, 1);
        h.AddImage("three", 1, 1);
        Assert.Equal(["three", "one"], h.Items.Where(i => i.IsImage).Select(i => i.ImageId));
        h.Clear();
        Assert.Equal(["one", null], h.Items.Select(i => i.ImageId));
        Assert.Equal(["two", "three"], h.TakeDropped().Select(i => i.ImageId));
        h.Remove(h.Items[1]);
        Assert.Single(h.Items);
    }

    [Fact]
    public void FilesLooksAndPinsSurviveSaving()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var h = new ClipboardHistory { Now = () => T };
            h.Add(ClipItem.OfFiles([@"C:\a.pdf", @"C:\b.pdf"]));
            h.Add(ClipItem.OfText("bold") with { Html = "<b>bold</b>", Rtf = new string('x', ClipboardHistory.MaxLooks + 1) });
            h.Pin(h.Items[1], true);
            Assert.False(h.Add(ClipItem.OfFiles([])));
            var s = new ClipboardStore(dir);
            s.Save(h.Items);
            var back = ClipboardHistory.From(s.Load()).Items;
            Assert.True(back[0] is { Text: "bold", Html: "<b>bold</b>", Rtf: null, Pinned: false } && back[0].At == T);
            Assert.True(back[1] is { Pinned: true, Files.Count: 2 });
            Assert.True(back[1].Same(h.Items[1]));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("https://fieldguide.example/slow-light", ClipKind.Link)]
    [InlineData("www.example.com", ClipKind.Link)]
    [InlineData("see https://a.example", ClipKind.Text)]
    [InlineData("file:///C:/x", ClipKind.Text)]
    [InlineData("#D71921", ClipKind.Colour)]
    [InlineData("plain", ClipKind.Text)]
    public void Kinds(string text, ClipKind kind) => Assert.Equal(kind, ClipFace.Kind(ClipItem.OfText(text)));

    [Fact]
    public void OrderAgeAndSearch()
    {
        var items = Enumerable.Range(1, 9).Select(n => ClipItem.OfText("t" + n) with { Pinned = n is 2 or 9 }).ToList();
        Assert.Equal("t1 t3 t4 t5 t6 t7 t2 t9 t8", string.Join(' ', ClipFace.Ordered(items).Select(i => i.Text)));
        Assert.Equal(["just now", "9 min", "1 h", "3 d", ""], new DateTime?[] { T.AddSeconds(-5), T.AddMinutes(-9.5), T.AddHours(-1.9), T.AddDays(-3.2), null }.Select(a => ClipFace.Age(a, T)));
        Assert.True(ClipFace.Matches(ClipItem.OfFiles([@"C:\deep\Invoice.pdf"]), "invo"));
        Assert.False(ClipFace.Matches(ClipItem.OfFiles([@"C:\deep\Invoice.pdf"]), "deep"));
        Assert.True(ClipFace.Matches(ClipItem.OfImage("x", 700, 430), "700"));
    }
}
