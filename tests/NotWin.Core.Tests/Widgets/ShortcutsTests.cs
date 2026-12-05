using NotWin.Core.Widgets;

namespace NotWin.Core.Tests.Widgets;

/// <summary>The files/folders shortcut model (user 2026-12-05): storing, parsing, de-duplicating and naming filesystem paths.</summary>
public sealed class ShortcutsTests
{
    [Fact]
    public void Parse_TrimsAndDropsBlanks()
    {
        var parsed = Shortcuts.Parse(new List<string> { @"  C:\a.txt ", "", "   ", @"D:\dir" });
        Assert.Equal([@"C:\a.txt", @"D:\dir"], parsed);
    }

    [Fact]
    public void Parse_NullIsEmpty() => Assert.Empty(Shortcuts.Parse(null));

    [Fact]
    public void Add_AppendsTrimmed()
    {
        var paths = Shortcuts.Add(null, @"  C:\a.txt ");
        Assert.Equal([@"C:\a.txt"], paths);
    }

    [Fact]
    public void Add_IgnoresBlank() => Assert.Empty(Shortcuts.Add(null, "   "));

    [Fact]
    public void Add_DedupesCaseInsensitively()
    {
        var once = Shortcuts.Add(null, @"C:\Users\Me\Doc.txt");
        var twice = Shortcuts.Add(once, @"c:\users\me\doc.txt");
        Assert.Single(twice); // same path, different case: not added again
    }

    [Fact]
    public void Remove_DropsMatchCaseInsensitively()
    {
        var paths = Shortcuts.Add(Shortcuts.Add(null, @"C:\a.txt"), @"C:\b.txt");
        var after = Shortcuts.Remove(paths, @"c:\A.TXT");
        Assert.Equal([@"C:\b.txt"], after);
    }

    [Fact]
    public void DisplayName_UsesFileOrFolderName()
    {
        Assert.Equal("doc.txt", Shortcuts.DisplayName(@"C:\Users\Me\doc.txt"));
        Assert.Equal("Projects", Shortcuts.DisplayName(@"C:\Users\Me\Projects"));
        Assert.Equal("Projects", Shortcuts.DisplayName(@"C:\Users\Me\Projects\")); // trailing slash ignored
    }

    [Fact]
    public void DisplayName_DriveRootShowsLetter() => Assert.Equal("C:", Shortcuts.DisplayName(@"C:\"));
}
