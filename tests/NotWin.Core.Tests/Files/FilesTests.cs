using NotWin.Core.Files;

namespace NotWin.Core.Tests.Files;

public sealed class FilesTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 23, 15, 0, 0);
    private readonly string _dir = Directory.CreateTempSubdirectory("nwfiles").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private static FileEntry F(string name, bool folder = false, long size = 1, int daysAgo = 0) =>
        new(@"C:\x\" + name, name, folder, size, Now.AddDays(-daysAgo), Now.AddDays(-daysAgo));

    private string Put(string relative, string text = "x")
    {
        var p = Path.Combine(_dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text);
        return p;
    }

    [Theory]
    [InlineData("Invoice.pdf", "Invoice", "PDF")]
    [InlineData(".gitignore", ".gitignore", "FILE")]
    [InlineData("README", "README", "FILE")]
    [InlineData("a.b.zip", "a.b", "ZIP")]
    public void TitleAndTag(string name, string title, string tag) => Assert.Equal((title, tag), (F(name).Title, F(name).Tag));

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(245760, "240 KB")]
    [InlineData(120362415, "115 MB")]
    [InlineData(8808038, "8.4 MB")]
    [InlineData(1048575, "1 MB")]
    public void Size(long bytes, string text) => Assert.Equal(text, FileText.Size(bytes));

    [Fact]
    public void Sort_NaturalNames_FoldersFirst_EvenDescending()
    {
        var all = new[] { F("b10.txt"), F("B2.txt"), F("z", true), F("a", true) };
        Assert.Equal(["a", "z", "B2.txt", "b10.txt"], FileOrder.Sort(all, FileSort.Name, false).Select(e => e.Name));
        Assert.Equal(["z", "a", "b10.txt", "B2.txt"], FileOrder.Sort(all, FileSort.Name, true).Select(e => e.Name));
    }

    [Theory]
    [InlineData(0, "Today")]
    [InlineData(1, "Yesterday")]
    [InlineData(5, "Earlier this week")]
    [InlineData(20, "Earlier this month")]
    [InlineData(30, "Last month")]
    [InlineData(200, "Earlier this year")]
    [InlineData(500, "2025")]
    [InlineData(-2, "Later")]
    public void Groups(int daysAgo, string group) => Assert.Equal(group, FileOrder.Group(Now.AddDays(-daysAgo), Now));

    [Fact]
    public void Crumbs_AndUp()
    {
        Assert.Equal([("C:", @"C:\"), ("Users", @"C:\Users"), ("Me", @"C:\Users\Me")], Places.Crumbs(@"C:\Users\Me"));
        Assert.Equal([("Network", Places.Network), ("nas", @"\\nas"), ("films", @"\\nas\films")], Places.Crumbs(@"\\nas\films"));
        Assert.Equal(@"C:\", Places.Up(@"C:\Users"));
        Assert.Equal(Places.Home, Places.Up(@"C:\"));
        Assert.Null(Places.Up(Places.Home));
    }

    [Fact]
    public void APhone_IsAPlaceWithFoldersLikeAnyDrive()
    {
        const string dcim = @"notwin:phone\Pixel 7\Internal storage\DCIM";
        Assert.False(Places.IsPlace(dcim));
        Assert.True(Places.IsPhone(dcim));
        Assert.True(Places.IsWholePhone(@"notwin:phone\Pixel 7"));
        Assert.False(Places.IsWholePhone(dcim));
        Assert.Equal([("Pixel 7", @"notwin:phone\Pixel 7"), ("Internal storage", @"notwin:phone\Pixel 7\Internal storage"), ("DCIM", dcim)], Places.Crumbs(dcim));
        Assert.Equal(@"notwin:phone\Pixel 7\Internal storage", Places.Up(dcim));
        Assert.Equal(Places.Home, Places.Up(@"notwin:phone\Pixel 7"));
        Assert.Equal("Pixel 7", Places.Title(@"notwin:phone\Pixel 7"));
        Assert.Equal(@"Pixel 7\Internal storage\DCIM", Places.Shown(dcim));
        Assert.Equal(@"--device ""E:\\""", FilesArgs.Connected(@"E:\"));
    }

    [Fact]
    public void Clashes_OnAPhone_AreAskedOfThePhone()
    {
        const string folder = @"notwin:phone\Pixel 7\Internal storage\DCIM";
        var look = new DiskLook(p => p is folder + @"\a.jpg" or @"C:\x\a.jpg", _ => false, p => new(2026, 1, p.StartsWith('C') ? 2 : 1));
        var clash = Assert.Single(Transfers.Clashes([@"C:\x\a.jpg", @"C:\x\b.jpg"], folder, look));
        Assert.True(clash.SourceIsNewer);
        Assert.Equal(["a (2).jpg", "b.jpg"], Transfers.Plan([@"C:\x\a.jpg", @"C:\x\b.jpg"], folder, new Dictionary<string, ClashChoice> { [@"C:\x\a.jpg"] = ClashChoice.KeepBoth }, look).Select(p => p.NewName));
    }

    [Fact]
    public void Within_NeedsAWholeFolderName()
    {
        Assert.True(Places.Within(@"C:\a\b", @"c:\A"));
        Assert.False(Places.Within(@"C:\ab", @"C:\a"));
    }

    [Fact]
    public void History_GoingSomewhereNew_DropsForward()
    {
        var h = new FileHistory("a");
        h.Go("b"); h.Go("c");
        Assert.Equal("b", h.Back());
        h.Go("d");
        Assert.False(h.CanForward);
        Assert.Equal("b", h.Back());
    }

    [Theory]
    [InlineData("ok.txt", true)]
    [InlineData("a/b", false)]
    [InlineData("nul.txt", false)]
    [InlineData("end.", false)]
    [InlineData("  ", false)]
    public void NameProblems(string name, bool fine) => Assert.Equal(fine, FileNames.Problem(name) is null);

    [Fact]
    public void FreeName_CountsUp_KeepsTheEnding() =>
        Assert.Equal("a (3).txt", FileNames.Free("a.txt", false, n => n is "a.txt" or "a (2).txt"));

    [Fact]
    public void List_GroupsByDate_AndRowsNeverOverlap()
    {
        var all = FileOrder.Sort([F("d", true), F("a.txt"), F("b.txt", daysAgo: 1), F("c.txt", daysAgo: 1)], FileSort.Date, true);
        var l = FileLayout.Build(all, FileView.List, true, 700, Now);
        Assert.Equal(["Today", "Yesterday"], l.Tiles.Where(t => t.Shape == TileShape.Heading).Select(t => t.Text));
        var rows = l.Tiles.Where(t => t.Shape != TileShape.Folder).ToList();
        for (var i = 1; i < rows.Count; i++) Assert.Equal(rows[i - 1].Bottom, rows[i].Y, 3);
        Assert.Equal(l.Height, rows[^1].Bottom, 3);
    }

    [Fact]
    public void ManyFolders_AreRowsInTheList()
    {
        var all = Enumerable.Range(0, FileLayout.FolderCards + 1).Select(i => F("d" + i, true)).ToList();
        Assert.All(FileLayout.Build(all, FileView.List, false, 700, Now).Tiles, t => Assert.Equal(TileShape.Row, t.Shape));
    }

    [Fact]
    public void Gallery_RowsFillTheWidth_ExceptTheLast_AndKeepEachShape()
    {
        var all = Enumerable.Range(0, 11).Select(i => F(i + ".jpg")).ToList();
        double Aspect(FileEntry e) => 0.7 + int.Parse(e.Title) % 4 * 0.4;
        var rows = FileLayout.Build(all, FileView.Gallery, false, 1000, Now, Aspect).Tiles.GroupBy(t => t.Y).ToList();
        Assert.All(rows.SkipLast(1), r => Assert.Equal(1000, r.Max(t => t.Right), 3));
        Assert.All(rows.SelectMany(r => r), t => Assert.Equal(Aspect(all[t.Index]), t.W / t.H, 3));
        Assert.All(rows, r => Assert.True(r.First().H <= FileLayout.PhotoRow));
    }

    [Fact]
    public void In_FindsExactlyTheVisibleTiles_InABigFolder()
    {
        var all = Enumerable.Range(0, 10_000).Select(i => F(i + ".txt")).ToList();
        var l = FileLayout.Build(all, FileView.List, false, 700, Now);
        Assert.Equal(l.Tiles.Where(t => t.Bottom >= 48_010 && t.Y <= 48_700).Select(t => t.Index), l.In(0, 48_010, 700, 48_700).Select(t => t.Index));
    }

    [Fact]
    public void ArrowKeys_FromFoldersIntoRows_AndBack()
    {
        var all = new List<FileEntry> { F("a", true), F("b", true), F("c", true), F("x.txt"), F("y.txt") };
        var l = FileLayout.Build(all, FileView.List, false, 700, Now);
        Assert.Equal(1, l.Move(0, Step.Right));
        Assert.Equal(3, l.Move(1, Step.Down));
        Assert.Equal(4, l.Move(3, Step.Down));
        Assert.Equal(4, l.Move(4, Step.Down));
        Assert.True(l.Move(3, Step.Up) < 3);
        Assert.Equal(0, l.Move(-1, Step.Down));
    }

    [Fact]
    public void Selection_CtrlShift_AndRefresh()
    {
        var all = new List<FileEntry> { F("a"), F("b"), F("c"), F("d") };
        var s = new FileSelection();
        s.Click(all, 1, false, false);
        s.Click(all, 3, false, true);
        Assert.Equal(["b", "c", "d"], s.Of(all).Select(e => e.Name));
        s.Click(all, 2, true, false);
        Assert.Equal(["b", "d"], s.Of(all).Select(e => e.Name));
        s.Keep([all[0], all[1]]);
        Assert.Equal(1, s.Count);
        Assert.Null(s.Focus);
    }

    [Fact]
    public void Looks_PhotosAreAGallery_DownloadsNewestFirst_AndChoicesStay()
    {
        var photos = Enumerable.Range(0, 5).Select(i => F(i + ".jpg")).ToList();
        var state = new FilesState();
        Assert.Equal(FileView.Gallery, state.LookOf(@"C:\p", photos, null).View);
        Assert.Equal(new FolderLook(FileView.List, FileSort.Date, true), state.LookOf(@"C:\dl", [], @"C:\dl\"));
        var mine = new FolderLook(FileView.List, FileSort.Size, true);
        Assert.Equal(mine, state.WithLook(@"C:\P\", mine).LookOf(@"C:\p", photos, null));
    }

    [Fact]
    public void State_RoundTrips_AndBadFilesGiveDefaults()
    {
        var store = new FilesStateStore(_dir);
        store.Save(new FilesState { Pinned = [@"C:\a"] }.WithLook(@"C:\a", new(FileView.Gallery, FileSort.Type, true)));
        var back = store.Load();
        Assert.Equal([@"C:\a"], back.Pinned);
        Assert.Equal(FileSort.Type, back.Looks[@"C:\a"].Sort);
        File.WriteAllText(Path.Combine(_dir, "files.json"), "{ nope");
        Assert.Empty(store.Load().Pinned);
    }

    [Fact]
    public void Clashes_CountsFilesInsideMergedFolders()
    {
        var a = Put(@"from\a.txt");
        Put(@"from\d\1.txt"); Put(@"from\d\2.txt"); Put(@"from\d\sub\3.txt");
        Put(@"to\a.txt"); Put(@"to\d\1.txt"); Put(@"to\d\sub\3.txt");
        var c = Transfers.Clashes([a, Path.Combine(_dir, @"from\d"), Put(@"from\free.txt")], Path.Combine(_dir, "to"));
        Assert.Equal([(false, 0), (true, 2)], c.Select(x => (x.IsFolder, x.Inside)));
    }

    [Fact]
    public void Plan_SkipKeepReplace_AndSameNamesFromTwoFolders()
    {
        string a = Put(@"1\a.txt"), b = Put(@"1\b.txt"), c = Put(@"1\c.txt"), twin = Put(@"2\new.txt"), twin2 = Put(@"3\new.txt"), to = Path.Combine(_dir, "to");
        Put(@"to\a.txt"); Put(@"to\b.txt"); Put(@"to\c.txt");
        var plan = Transfers.Plan([a, b, c, twin, twin2], to, new Dictionary<string, ClashChoice> { [a] = ClashChoice.Skip, [b] = ClashChoice.KeepBoth, [c] = ClashChoice.Replace });
        Assert.Equal([("b (2).txt", false), ("c.txt", true), ("new.txt", false), ("new (2).txt", false)], plan.Select(p => (p.NewName, p.Replaces)));
    }

    [Fact]
    public void CopyIntoItsOwnFolder_GetsANewName()
    {
        var a = Put(@"1\a.txt");
        Assert.Empty(Transfers.Clashes([a], Path.GetDirectoryName(a)!));
        Assert.Equal("a (2).txt", Assert.Single(Transfers.Plan([a], Path.GetDirectoryName(a)!, new Dictionary<string, ClashChoice>())).NewName);
    }

    [Fact]
    public void Refusal_IntoItself_AndMovingNowhere()
    {
        Assert.NotNull(Transfers.Refusal([@"C:\a"], @"C:\a\b", false, _ => true));
        Assert.NotNull(Transfers.Refusal([@"C:\a\f"], @"C:\a", true, _ => false));
        Assert.Null(Transfers.Refusal([@"C:\a\f"], @"C:\a", false, _ => false));
    }
}
