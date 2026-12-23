using System.IO;
using NotWin.Core.Files;
using NotWin.Files.Shell;

namespace NotWin.Tests;

/// <summary>Real copies, moves, deletes and undos through Windows, only ever inside a temp folder of this test.</summary>
public sealed class FileOpsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("nwfileops").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private string Put(string relative, string text = "x")
    {
        var p = Path.Combine(_dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text);
        return p;
    }

    private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_dir, name)).FullName;
    private static FileJob Job => new("test");
    private static List<TransferItem> Plan(string to, params string[] sources) => Transfers.Plan(sources, to, new Dictionary<string, ClashChoice>());

    [Fact]
    public async Task Copy_ThenUndo_RecyclesOnlyTheCopy()
    {
        string a = Put(@"a\1.txt", "one"), to = Folder("to");
        var undo = new UndoStack();
        var r = await FileOps.Transfer(Job, Plan(to, a), to, false, 0);
        undo.Made("Copy", r);
        Assert.Equal([(a, Path.Combine(to, "1.txt"))], r.Items);
        Assert.Equal("one", File.ReadAllText(Path.Combine(to, "1.txt")));
        var back = await undo.Undo(0);
        Assert.False(File.Exists(Path.Combine(to, "1.txt")));
        Assert.True(File.Exists(a));
        Clean(back!);
    }

    [Fact]
    public async Task MoveAFolder_ThenUndo_PutsEverythingBack()
    {
        Put(@"a\d\1.txt", "one"); Put(@"a\d\sub\2.txt", "two");
        string d = Path.Combine(_dir, @"a\d"), to = Folder("to");
        var undo = new UndoStack();
        undo.Moved("Move", await FileOps.Transfer(Job, Plan(to, d), to, true, 0));
        Assert.False(Directory.Exists(d));
        Assert.Equal("two", File.ReadAllText(Path.Combine(to, @"d\sub\2.txt")));
        await undo.Undo(0);
        Assert.Equal("two", File.ReadAllText(Path.Combine(d, @"sub\2.txt")));
        Assert.False(Directory.Exists(Path.Combine(to, "d")));
    }

    [Fact]
    public async Task Rename_ThenUndo()
    {
        var a = Put("old.txt");
        var undo = new UndoStack();
        undo.Moved("Rename", await FileOps.Rename(a, "new.txt", 0));
        Assert.True(File.Exists(Path.Combine(_dir, "new.txt")));
        await undo.Undo(0);
        Assert.True(File.Exists(a));
        Assert.False(File.Exists(Path.Combine(_dir, "new.txt")));
    }

    [Fact]
    public async Task Create_FolderAndFile()
    {
        var made = Assert.Single((await FileOps.Create(_dir, "New folder", true, 0)).Items).To;
        Assert.True(Directory.Exists(made));
        Assert.True(File.Exists(Assert.Single((await FileOps.Create(_dir, "a.txt", false, 0)).Items).To));
    }

    [Fact]
    public async Task Recycle_ShowsInTheBin_AndUndoRestoresIt_LeavingNoNote()
    {
        var a = Put("gone-" + Guid.NewGuid().ToString("N") + ".txt", "keep me");
        var undo = new UndoStack();
        var r = await FileOps.Recycle(Job, [a], 0);
        undo.Moved("Delete", r);
        Assert.False(File.Exists(a));
        var inBin = Assert.Single(RecycleBin.Read(), e => e.Name == Path.GetFileName(a));
        Assert.Equal((_dir, 7L), (inBin.From, inBin.Size));
        Assert.Equal(inBin.Path, Assert.Single(r.Items).To, ignoreCase: true);
        await undo.Undo(0);
        Assert.Equal("keep me", File.ReadAllText(a));
        Assert.DoesNotContain(RecycleBin.Read(), e => e.Name == Path.GetFileName(a));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(inBin.Path)!, "$I" + Path.GetFileName(inBin.Path)[2..])));
    }

    [Fact]
    public async Task Replace_Replaces_KeepBoth_KeepsBoth_AndThereIsNoUndo()
    {
        string a = Put(@"from\a.txt", "new"), b = Put(@"from\b.txt", "new"), to = Folder("to");
        Put(@"to\a.txt", "old"); Put(@"to\b.txt", "old");
        var plan = Transfers.Plan([a, b], to, new Dictionary<string, ClashChoice> { [a] = ClashChoice.Replace, [b] = ClashChoice.KeepBoth });
        var r = await FileOps.Transfer(Job, plan, to, false, 0);
        Assert.Equal(["new", "old", "new"], new[] { "a.txt", "b.txt", "b (2).txt" }.Select(n => File.ReadAllText(Path.Combine(to, n))));
        Assert.True(r.Replaced);
        var undo = new UndoStack();
        undo.Made("Copy", r);
        Assert.False(undo.Any);
    }

    [Fact]
    public async Task MergingAFolder_KeepsWhatWasThere()
    {
        Put(@"from\d\1.txt", "new"); Put(@"to\d\1.txt", "old"); Put(@"to\d\mine.txt", "mine");
        string d = Path.Combine(_dir, @"from\d"), to = Path.Combine(_dir, "to");
        await FileOps.Transfer(Job, Transfers.Plan([d], to, new Dictionary<string, ClashChoice> { [d] = ClashChoice.Replace }), to, false, 0);
        Assert.Equal("new", File.ReadAllText(Path.Combine(to, @"d\1.txt")));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(to, @"d\mine.txt")));
    }

    [Fact]
    public async Task PausedCopy_Waits_ThenCancel_LeavesTheSourceAndNoHalfFile()
    {
        var big = Path.Combine(_dir, "big.bin");
        using (var f = File.Create(big)) { var b = new byte[1 << 20]; Random.Shared.NextBytes(b); for (var i = 0; i < 200; i++) f.Write(b); }
        var to = Folder("to");
        var job = Job;
        job.Pause(true);
        var run = FileOps.Transfer(job, Plan(to, big), to, false, 0);
        await Task.Delay(700);
        Assert.False(run.IsCompleted);
        job.Cancel();
        var r = await run;
        Assert.True(r.Stopped);
        Assert.Empty(Directory.GetFiles(to));
        Assert.Equal(200L << 20, new FileInfo(big).Length);
    }

    [Fact]
    public async Task Copy_ReportsProgress_UpToTheEnd()
    {
        var files = Enumerable.Range(0, 12).Select(i => Put($@"many\{i}.bin", new string('x', 4_000_000))).ToArray();
        var to = Folder("to");
        var job = Job;
        await FileOps.Transfer(job, Plan(to, files), to, false, 0);
        Assert.InRange(job.Share, 0.5, 1);
        Assert.Equal(12, Directory.GetFiles(to).Length);
    }

    [Fact]
    public async Task Zip_AndUnzip_RoundTrip_AndCancelLeavesNothing()
    {
        Put(@"z\1.txt", "one"); Put(@"z\sub\2.txt", "two"); Folder(@"z\empty");
        string z = Path.Combine(_dir, "z"), zip = Path.Combine(_dir, "z.zip");
        Assert.Equal(zip, await FileOps.Zip(Job, [z], zip));
        var outTo = Path.Combine(_dir, "out");
        await FileOps.Unzip(Job, zip, outTo);
        Assert.Equal("two", File.ReadAllText(Path.Combine(outTo, @"z\sub\2.txt")));
        Assert.True(Directory.Exists(Path.Combine(outTo, @"z\empty")));
        var stopped = Job;
        stopped.Cancel();
        Assert.Null(await FileOps.Zip(stopped, [z], Path.Combine(_dir, "no.zip")));
        Assert.Null(await FileOps.Unzip(stopped, zip, Path.Combine(_dir, "no")));
        Assert.Empty(Directory.GetFileSystemEntries(_dir, "no*"));
    }

    [Fact]
    public async Task Unzip_RefusesAnEntryThatPointsOutside()
    {
        var zip = Path.Combine(_dir, "bad.zip");
        using (var z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create)) { using var s = z.CreateEntry("../evil.txt").Open(); s.WriteByte(1); }
        await Assert.ThrowsAsync<InvalidDataException>(() => FileOps.Unzip(Job, zip, Path.Combine(_dir, "o")));
        Assert.False(File.Exists(Path.Combine(_dir, "evil.txt")));
        Assert.False(Directory.Exists(Path.Combine(_dir, "o")));
    }

    // The undone copy of a test is a test file in the user's bin: take it out again.
    private static void Clean(OpResult recycled)
    {
        foreach (var (_, inBin) in recycled.Items)
            if (Path.GetFileName(inBin).StartsWith("$R", StringComparison.Ordinal)) { File.Delete(inBin); RecycleBin.Forget(inBin); }
    }
}
