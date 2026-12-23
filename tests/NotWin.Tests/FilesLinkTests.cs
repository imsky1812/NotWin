using System.IO;
using System.Runtime.InteropServices;
using NotWin.Core.Files;
using NotWin.Core.Shelving;
using NotWin.Files;
using NotWin.Files.Shell;
using NotWin.Native;

namespace NotWin.Tests;

/// <summary>How folders reach NotWin Files, and how setup knows it is busy. Nothing is started.</summary>
[Collection("ShellLink")]
public sealed class FilesLinkTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("notwin link ").FullName;
    private readonly Func<string, string?, bool> _before = ShellLinkNative.UnelevatedOpener;
    private readonly List<string> _files = [], _windows = [];

    public FilesLinkTests()
    {
        ShellLinkNative.UnelevatedOpener = (p, _) => { _windows.Add(p); return true; };
        ShellLinkNative.FolderOpener = a => { _files.Add(a); return true; };
    }

    public void Dispose()
    {
        ShellLinkNative.UnelevatedOpener = _before;
        ShellLinkNative.FolderOpener = null;
        Directory.Delete(_dir, true);
    }

    [Fact]
    public void AFolder_GoesToFiles_AFileAndALinkDoNot()
    {
        var file = Path.Combine(_dir, "a.txt");
        File.WriteAllText(file, "x");
        ShellLinkNative.Open(_dir);
        ShellLinkNative.Open(file);
        ShellLinkNative.Open("https://example.com");
        ShellLinkNative.Open("ms-settings:sound");
        Assert.Equal([$"\"{_dir}\""], _files);
        Assert.Equal([file, "https://example.com", "ms-settings:sound"], _windows);
    }

    [Fact]
    public void WhenFilesDoesNotStart_ExplorerDoes()
    {
        ShellLinkNative.FolderOpener = _ => false;
        Assert.True(ShellLinkNative.Open(_dir));
        Assert.Equal([_dir], _windows);
    }

    [Fact]
    public void Reveal_SelectsTheFile()
    {
        ShellLinkNative.Reveal(@"C:\some folder\a b.txt");
        Assert.Equal(["--select \"C:\\some folder\\a b.txt\""], _files);
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"C:\a b\c")]
    [InlineData(@"\\server\share\")]
    public void Arguments_ArriveAsTheyWere(string path)
    {
        var argv = CommandLineToArgvW("x.exe " + FilesArgs.File(path), out var n);
        try
        {
            Assert.Equal(3, n);
            Assert.Equal(FilesArgs.Select, Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, nint.Size)));
            Assert.Equal(path, Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, 2 * nint.Size)));
        }
        finally { Marshal.FreeHGlobal(argv); }
    }

    [Fact]
    public void WhileFilesAreMoving_SetupCanSeeIt()
    {
        var env = new FilesEnv(_dir);
        Assert.False(Busy());
        FileJob a = new("a"), b = new("b");
        env.Begin(a);
        env.Begin(b);
        env.End(a);
        Assert.True(Busy());
        env.End(b);
        Assert.False(Busy());

        static bool Busy()
        {
            if (!EventWaitHandle.TryOpenExisting(FilesArgs.BusyName, out var h)) return false;
            h.Dispose();
            return true;
        }
    }

    [Fact]
    public void SendToShelf_KeepsWhatIsThere()
    {
        var file = Path.Combine(_dir, "a.txt");
        File.WriteAllText(file, "x");
        var store = new ShelfStore(_dir);
        store.Save([_dir]);
        var env = new FilesEnv(_dir);
        Assert.Equal(1, env.ToShelf([file, _dir]));
        Assert.Equal([_dir, file], store.Load());
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CommandLineToArgvW(string line, out int count);
}

public sealed class PartsSetupTests
{
    [Fact]
    public void SetupListsTheProgramsAndTakesThemAway()
    {
        var name = @"Software\NotWinTests\" + Guid.NewGuid().ToString("N");
        using (var root = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(name))
        {
            using (var other = root.CreateSubKey(@"SOFTWARE\Classes\.jpg\OpenWithProgids")) other.SetValue("Another", "");
            NotWin.Setup.Programs.Register(root, @"C:\Program Files\NotWin");
            Assert.Equal("\"C:\\Program Files\\NotWin\\NotWin.Photos.exe\" \"%1\"", root.OpenSubKey(@"SOFTWARE\Classes\NotWin.Photo\shell\open\command")!.GetValue(""));
            var where = (string)root.OpenSubKey(@"SOFTWARE\RegisteredApplications")!.GetValue("NotWin Photos")!;
            using (var files = root.OpenSubKey(where + @"\FileAssociations")!)
            {
                Assert.Equal("NotWin.Photo", files.GetValue(".jpg"));
                Assert.Equal("NotWin.Video", files.GetValue(".mp4"));
            }
            NotWin.Setup.Programs.Unregister(root);
            Assert.Equal(["Another"], root.OpenSubKey(@"SOFTWARE\Classes\.jpg\OpenWithProgids")!.GetValueNames());
            Assert.Null(root.OpenSubKey(@"SOFTWARE\Classes\NotWin.Photo"));
            Assert.Empty(root.OpenSubKey(@"SOFTWARE\RegisteredApplications")!.GetValueNames());
        }
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(name);
    }

    [Fact]
    public void SetupAndTheViewerKnowTheSameKinds()
    {
        Assert.Equal(NotWin.Core.Viewer.ViewerFiles.Photos, NotWin.Setup.Programs.Photos);
        Assert.Equal(NotWin.Core.Viewer.ViewerFiles.Videos, NotWin.Setup.Programs.Videos);
    }

    [Theory]
    [InlineData(@"C:\a b\c.JPG", "Photos")]
    [InlineData(@"C:\c.mkv", "Photos")]
    [InlineData(@"C:\c.txt", "Notepad")]
    [InlineData(@"C:\c.docx", null)]
    [InlineData(@"C:\c.exe", null)]
    public void FilesKnowsWhichProgram(string path, string? name) => Assert.Equal(name, NotWin.Launcher.PartLink.For(path));

    [Theory]
    [InlineData(@"C:\a b\c.jpg", "\"C:\\a b\\c.jpg\"")]
    [InlineData(@"C:\a\", "\"C:\\a\\\\\"")]
    [InlineData("a\"b", "\"a\\\"b\"")]
    public void OneArgumentStaysOne(string arg, string quoted) => Assert.Equal(quoted, NotWin.Launcher.PartLink.Quoted(arg));
}
