using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Windows;
using NotWin.Core.Files;
using NotWin.Files;
using NotWin.Files.Shell;
using NotWin.Files.Ui;
using NotWin.Native;
using NotWin.Theme;

namespace NotWin.Tests;

/// <summary>
/// Phones in the explorer. A ZIP stands in for one: Windows' shell lists it the same way, without a real folder behind it.
/// </summary>
public sealed partial class FilesViewTests
{
    private const string Phone = @"notwin:phone\Pixel 7", Camera = Phone + @"\Internal storage\DCIM\Camera";

    private void WithPhone(Action body, bool real = false)
    {
        var inside = Path.Combine(_dir, "phone", "Internal storage", "DCIM", "Camera");
        Directory.CreateDirectory(inside);
        foreach (var n in new[] { "Lake", "Dunes", "Coast" }) File.Copy(Path.Combine(Pics, n + ".jpg"), Path.Combine(inside, n + ".jpg"));
        File.WriteAllText(Path.Combine(_dir, "phone", "Internal storage", "notes.txt"), "from the phone");
        var root = Path.Combine(_dir, "phone");
        if (!real) { ZipFile.CreateFromDirectory(root, root + ".zip"); root += ".zip"; }
        var was = Phones.Roots;
        Phones.Roots = () => [("Pixel 7", Files.Shell.Com.Item(root))];
        Phones.Forget();
        try { body(); }
        finally { Phones.Roots = was; Phones.Forget(); }
    }

    private FilesEnv WithPhoneEnv() => new(Path.Combine(_dir, "data"))
    {
        Now = () => Now, BinCount = () => 12, Pictures = Pics, Downloads = Down, Folders = Env().Folders,
        Drives = () => [new("Local Disk", "C:", @"C:\", 86L << 30, 476L << 30, true), new("Pixel 7", "", Phone, 41L << 30, 128L << 30, false, DriveKind.Phone), new("KINGSTON", "E:", @"E:\", 21L << 30, 58L << 30, false, DriveKind.Removable)],
    };

    [Fact]
    public void APhone_ListsLikeAFolder_AndItsFilesCanBeFetched() => WithPhone(() =>
    {
        var storage = Listing.Read(Phone, false);
        Assert.Equal(["Internal storage"], storage.Entries.Select(e => e.Name));
        Assert.True(storage.Entries[0].IsFolder);
        var photos = Listing.Read(Camera, false).Entries;
        Assert.Equal(["Coast.jpg", "Dunes.jpg", "Lake.jpg"], photos.Select(e => e.Name).Order());
        Assert.All(photos, p => Assert.True(p.OnPhone && p.IsPhoto && p.Size > 0 && p.Modified > new DateTime(2020, 1, 1)));
        var copy = Phones.Fetch(photos[0], new FileJob("")).GetAwaiter().GetResult();
        Assert.Equal(photos[0].Size, new FileInfo(copy!).Length);
        Assert.Equal(photos[0].Name, Path.GetFileName(copy));
        Phones.ClearCopies();
        // Straight to a folder nobody has opened yet, as an address typed by hand.
        Phones.Forget();
        Assert.Equal(3, Listing.Read(Camera, false).Entries.Count);
        Assert.Equal(Listing.PhoneIsGone, Listing.Read(Phone + @"\SD card", false).Problem);
        var found = new List<FileEntry>();
        Listing.Search(Phone, "lake", false, found.AddRange, default);
        Assert.Equal([Camera + @"\Lake.jpg"], found.Select(f => f.Path));
    });

    [Fact]
    public void ALockedPhone_SaysWhatToDo() => WithPhone(() =>
    {
        var empty = Directory.CreateDirectory(Path.Combine(_dir, "locked")).FullName;
        Phones.Roots = () => [("Pixel 7", Files.Shell.Com.Item(empty))];
        Phones.Forget();
        Assert.Equal(Listing.PhoneIsLocked, Listing.Read(Phone, false).Problem);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PhotosFromAPhone_AreCopied_AskedAboutAndUndone(bool real) => WithPhone(() => WidgetSurfaceTests.OnSta(() =>
    {
        using var s = new Stage(WithPhoneEnv(), Camera);
        var v = s.View;
        Stage.Wait(() => v.Pane.Entries.Count == 3);
        File.WriteAllText(Path.Combine(Down, "Coast.jpg"), "old");
        var bring = v.Bring([Camera + @"\Coast.jpg", Camera + @"\Lake.jpg"], Down, false);
        Stage.Wait(() => Shown(v).Contains("is already in"));
        Click(v, "Keep both");
        Stage.Wait(() => bring.IsCompleted);
        Assert.True(bring.Result);
        Assert.True(File.Exists(Path.Combine(Down, "Coast (2).jpg")) && File.Exists(Path.Combine(Down, "Lake.jpg")));
        Stage.Wait(() => Shown(v).Contains("2 items copied to Downloads"));
        Click(v, "Undo");
        Stage.Wait(() => !File.Exists(Path.Combine(Down, "Lake.jpg")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(Down, "Coast.jpg")));
    }), real);

    [Fact]
    public void AFileGoesToAPhone_AndIsDeletedThere_OnlyAfterAsking() => WithPhone(() => WidgetSurfaceTests.OnSta(() =>
    {
        using var s = new Stage(WithPhoneEnv(), Camera);
        var v = s.View;
        Stage.Wait(() => v.Pane.Entries.Count == 3);
        var bring = v.Bring([Path.Combine(Down, "Interview.mp3")], Camera, false);
        Stage.Wait(() => bring.IsCompleted);
        Stage.Wait(() => v.Pane.Entries.Count == 4);
        var sent = v.Pane.Entries.First(e => e.Name == "Interview.mp3");
        var delete = v.Delete([sent], false);
        Stage.Wait(() => Shown(v).Contains("A phone has no Recycle Bin"));
        Click(v, "Delete");
        Stage.Wait(() => delete.IsCompleted);
        Assert.True(delete.Result);
        Stage.Wait(() => v.Pane.Entries.Count == 3);
    }), real: true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Devices_AreOnTheRailAndHome(bool light) => WithPhone(() => WidgetSurfaceTests.OnSta(() =>
    {
        var output = Environment.GetEnvironmentVariable("NOTWIN_GALLERY");
        if (output is not null) WidgetGalleryTests.LoadFonts();
        Theme(light);
        try
        {
            using var s = new Stage(WithPhoneEnv(), Places.Home);
            var v = s.View;
            void Shot(string name)
            {
                s.Settle(700);
                v.UpdateLayout();
                if (output is not null) WidgetGalleryTests.Save(v, v.Width, v.Height, light, Path.Combine(output, $"files-{(light ? "light" : "dark")}-{name}.png"));
            }
            Stage.Wait(() => Shown(v).Contains("KINGSTON"));
            Shot("d1-home");
            v.ShowDevice(Phone);
            Stage.Wait(() => v.Pane.Entries.Count == 1);
            Assert.Equal(2, v.Tabs.Count);
            Shot("d2-phone");
            v.OpenPlace(Camera);
            Stage.Wait(() => v.Pane.Entries.Count == 3);
            v.Pane.Select([v.Pane.Entries[0].Path]);
            Shot("d3-camera");
            v.ShowDevice(@"E:\"); // connected, and pulled out again before it was read
            Shot("d4-gone");
            Assert.Equal(3, v.Tabs.Count);
            v.ShowDevice(@"E:\");
            Assert.Equal(3, v.Tabs.Count);
        }
        finally { Look.Light = false; }
    }));

    [Fact]
    public void Arrivals_AreReadFromWindowsMessages()
    {
        static string? Read(byte[] what, int msg = 0x0219, int w = 0x8000)
        {
            var p = Marshal.AllocHGlobal(what.Length);
            try { Marshal.Copy(what, 0, p, what.Length); return DeviceArrivals.Read(msg, w, p); }
            finally { Marshal.FreeHGlobal(p); }
        }
        static byte[] Drive(int letters, short flags) => [.. BitConverter.GetBytes(20), .. BitConverter.GetBytes(2), 0, 0, 0, 0, .. BitConverter.GetBytes(letters), .. BitConverter.GetBytes(flags), 0, 0];
        static byte[] Device(Guid kind, string name) => [.. BitConverter.GetBytes(32), .. BitConverter.GetBytes(5), 0, 0, 0, 0, .. kind.ToByteArray(), .. System.Text.Encoding.Unicode.GetBytes(name + "\0")];
        var portable = new Guid("6AC27878-A6FA-4155-BA85-F98F491D4F33");
        const string pixel = @"\\?\USB#VID_18D1&PID_4EE1#1#{6ac27878-a6fa-4155-ba85-f98f491d4f33}";
        Assert.Equal(@"E:\", Read(Drive(1 << 4, 0)));
        Assert.Null(Read(Drive(1 << 25, 2)));
        Assert.Null(Read(Drive(1 << 4, 0), w: 0x8004)); // taken out
        Assert.Equal(pixel, Read(Device(portable, pixel)));
        Assert.Null(Read(Device(portable, @"\\?\SWD#WPDBUSENUM#_??_USBSTOR#1")));
        Assert.Null(Read(Device(Guid.NewGuid(), pixel)));
        Assert.True(ExplorerPopHook.Shows(@"E:\", @"E:\"));
        Assert.True(ExplorerPopHook.Shows(@"::{20D04FE0-3AEA-1069-A2D8-08002B30309D}\" + pixel.ToLowerInvariant(), pixel));
        Assert.False(ExplorerPopHook.Shows(@"C:\Users", @"E:\"));
        Assert.False(ExplorerPopHook.Shows(null, pixel));
    }
}
