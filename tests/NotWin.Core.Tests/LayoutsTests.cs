using NotWin.Core.Notch;
using NotWin.Core.Widgets;

namespace NotWin.Core.Tests;

public sealed class LayoutsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("notwin-layouts").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private static readonly ShellSettings Mine = new()
    {
        Accent = "blue", WidgetScale = "L", Weather = new("Secretville", "", 1, 2), CustomWallpaper = "C:\\secret.png", SyncFolder = "C:\\secret",
        WidgetList = new(
        [
            new(WidgetKind.Photo, new(2, 2), 0, 0, "aa", new(Shape: "circle", Photos: ["secret.jpg"])),
            new(WidgetKind.Folder, new(1, 1), 296, 0, "bb", new(Apps: ["secret.app"], Title: "secret")),
            new(WidgetKind.Toggle, new(1, 1), 444, 0, "cc", new(Choice: "wifi")),
            new(WidgetKind.Toggle, new(1, 1), 592, 0, "dd", new(Choice: "dark")),
            new(WidgetKind.Bookmarks, new(1, 1), 740, 0, "ee", new(Links: ["https://secret"])),
            new(WidgetKind.Files, new(1, 1), 888, 0, "ff", new(Paths: ["C:\\secret"])),
        ]),
    };

    [Fact]
    public void NothingPersonalIsShared()
    {
        var text = SharedLayout.From(Mine, "My desk").Text();
        Assert.DoesNotContain("secret", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"aa\"", text);
        var back = SharedLayout.Read(text)!;
        Assert.Equal(("My desk", "blue", "L", 6), (back.Name, back.Accent, back.Scale, back.Desktop!.Widgets.Count));
        Assert.Equal("circle", back.Desktop.Widgets[0].Config!.Shape);
    }

    [Fact]
    public void MyThingsStayAndICanGoBack()
    {
        var theirs = new SharedLayout("x", "green", "S", new(
        [
            new(WidgetKind.Toggle, new(1, 1), 0, 0, Config: new(Choice: "dark")),
            new(WidgetKind.Photo, new(1, 1), 148, 0, Config: new(Shape: "square")),
            new(WidgetKind.Photo, new(2, 2), 296, 0),
            new(WidgetKind.Toggle, new(1, 1), 592, 0, Config: new(Choice: "mic")),
        ]), DashboardLayout.Default);
        var after = theirs.On(Mine, 1480, 740);
        var w = after.WidgetList!.Widgets;
        Assert.Equal(["dd", "aa"], w.Take(2).Select(p => p.Id));
        Assert.Equal(("square", "secret.jpg"), (w[1].Config!.Shape, w[1].Config!.Photos![0]));
        Assert.DoesNotContain(w[2].Id, new[] { "", "aa" });
        Assert.Equal(("cc", "mic"), (w[3].Id, w[3].Config!.Choice));
        Assert.Equal(("green", "S"), (after.Accent, after.WidgetScale));
        Assert.Equal(Mine.Weather, after.Weather);
        var back = SharedLayout.Back(after);
        Assert.Equal((Mine.WidgetList, "blue", "L", null), (back.WidgetList, back.Accent, back.WidgetScale, back.LayoutBefore));
    }

    [Fact]
    public void ABigDesktopFitsASmallOne()
    {
        var big = new DesktopLayout([.. Enumerable.Range(0, 6).Select(i => new WidgetPlacement(WidgetKind.Toggle, new(1, 1), 2000 + i * 148, 0))]);
        var l = new SharedLayout("x", null, "M", big, null).On(new(), 888, 444).WidgetList!;
        Assert.Equal(6, l.Widgets.Count);
        Assert.All(Enumerable.Range(0, 6), i => Assert.False(l.Overlaps(i)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("[1]")]
    [InlineData("not json")]
    [InlineData("""{"name":"x","desktop":{"widgets":[]}}""")]
    [InlineData("""{"notWinLayout":1,"desktop":null}""")]
    [InlineData("""{"notWinLayout":0,"desktop":{"widgets":[]}}""")]
    public void OtherFilesAreRefused(string text) => Assert.Null(SharedLayout.Read(text));

    [Fact]
    public void AStrangersFileBringsOnlyALayout()
    {
        var l = SharedLayout.Read("""
            {"notWinLayout":1,"name":"..\\..\\evil:<b>","accent":"zz","scale":"XXL","notch":{"pages":[null],"removed":[null]},
             "desktop":{"widgets":[null,{"kind":999,"size":{"w":1,"h":1},"x":0,"y":0},
             {"kind":18,"size":{"w":9,"h":9},"x":-5,"y":99999999,"id":"..\\x","config":{"photos":["a"],"apps":["b"],"links":["file:///c:/x"],"paths":["c:/x"],"title":"t","shape":"?"}}]}}
            """)!;
        Assert.DoesNotContain(l.Name, c => "\\/:<>".Contains(c));
        Assert.Equal(("red", "M"), (l.Accent, l.Scale));
        var p = Assert.Single(l.Desktop!.Widgets);
        Assert.Equal("", p.Id);
        Assert.Equal((null, null, null, null, null), (p.Config!.Photos, p.Config.Apps, p.Config.Links, p.Config.Paths, p.Config.Title));
        Assert.Single(l.On(new(), 1480, 740).WidgetList!.Widgets);
    }

    [Theory]
    [InlineData("  Work  ", "Work")]
    [InlineData("a/b\\c", "abc")]
    [InlineData("...", "Layout")]
    [InlineData("CON", "Layout")]
    [InlineData(null, "Layout")]
    public void Names(string? typed, string name) => Assert.Equal(name, SharedLayout.Tidy(typed));

    [Fact]
    public void TheShelf()
    {
        var s = new LayoutShelf(_dir);
        Assert.Empty(s.Names());
        Assert.Equal("Work", s.Add(SharedLayout.From(Mine, "Work")));
        Assert.Equal("Work 2", s.Add(SharedLayout.From(Mine, "Work")));
        Assert.Equal(["Work", "Work 2"], s.Names());
        Assert.Equal("Work 2", s.Get("Work 2")!.Name);
        s.Delete("Work");
        Assert.Equal(["Work 2"], s.Names());
        Assert.Null(s.Get("Work"));
    }

    [Fact]
    public void AccentsCanBeRead()
    {
        static double Lum(uint c) { double P(int s) { var v = ((c >> s) & 0xFF) / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); } return 0.2126 * P(16) + 0.7152 * P(8) + 0.0722 * P(0); }
        static double Contrast(uint a, uint b) { var (x, y) = (Lum(a) + 0.05, Lum(b) + 0.05); return Math.Max(x, y) / Math.Min(x, y); }
        Assert.All(AccentColours.All, a =>
        {
            Assert.True(Contrast(a.Fill, 0xFFFFFF) >= 4.5, a.Id + " fill");
            Assert.True(Contrast(a.Deep, 0xFFFFFF) >= 4.5, a.Id + " deep");
            Assert.True(Contrast(a.OnDark, 0x222222) >= 4.5, a.Id + " on dark");
            Assert.True(Contrast(a.OnLight, 0xEFEFEF) >= 4.5, a.Id + " on light");
        });
        Assert.Equal("red", AccentColours.Of("nope").Id);
        Assert.Null(AccentColours.InSettings(_dir));
        new SettingsStore(_dir).Save(new() { Accent = "teal" });
        Assert.Equal("teal", AccentColours.InSettings(_dir));
        new SettingsStore(_dir).Save(new());
        Assert.Equal("red", AccentColours.InSettings(_dir));
    }
}
