using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NotWin.Core.Files;
using NotWin.Files;
using NotWin.Files.Shell;
using NotWin.Files.Ui;
using NotWin.Notch;
using NotWin.Theme;

namespace NotWin.Tests;

/// <summary>
/// The explorer's own view over real files in a throwaway folder, in a window that is never shown. With NOTWIN_GALLERY set,
/// each screen is saved as a picture.
/// </summary>
[Collection("WidgetTheme")]
public sealed partial class FilesViewTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "NotWinFilesView" + Guid.NewGuid().ToString("N")[..8]);
    private static readonly DateTime Now = new(2026, 12, 23, 10, 42, 0);

    private string Home => Path.Combine(_dir, "home");
    private string Down => Path.Combine(Home, "Downloads");
    private string Pics => Path.Combine(Home, "Pictures");

    public FilesViewTests()
    {
        foreach (var d in new[] { "Desktop", "Downloads", "Documents", "Pictures", "Music", "Videos" }) Directory.CreateDirectory(Path.Combine(Home, d));
        var samples = Environment.GetEnvironmentVariable("NOTWIN_SAMPLES");
        for (var i = 0; i < 10; i++)
        {
            var to = Path.Combine(Pics, new[] { "Fjord", "Ridge", "Lake", "Dunes", "Coast", "Forest", "Peak", "Valley", "Harbour", "Dusk" }[i] + ".jpg");
            if (samples is not null) File.Copy(Path.Combine(samples, i + ".jpg"), to); else Jpeg(to, i % 3 == 0 ? 300 : 480, i % 2 == 0 ? 320 : 400);
            Aged(to, i * 9);
        }
        foreach (var (name, bytes, hours) in new[] { ("Lease agreement.pdf", 420_000, 1), ("Budget 2027.xlsx", 88_000, 3), ("Notes from the call.txt", 900, 20), ("NotWin-Setup.exe", 5_400_000, 26), ("Interview.mp3", 3_100_000, 27), ("Site backup.zip", 9_100_000, 60), ("Talk outline.docx", 51_000, 200) })
        {
            var p = Path.Combine(Down, name);
            File.WriteAllText(p, new string('x', bytes));
            Aged(p, hours);
        }
        foreach (var (name, count) in new[] { ("Client work", 3), ("Fonts", 12), ("Invoices", 24), ("Old", 0) })
        {
            var d = Directory.CreateDirectory(Path.Combine(Down, name)).FullName;
            for (var i = 0; i < count; i++) File.WriteAllText(Path.Combine(d, $"file {i}.txt"), "x");
        }
        File.Copy(Path.Combine(Pics, "Lake.jpg"), Path.Combine(Down, "Lake at dawn.jpg"));
        Aged(Path.Combine(Down, "Lake at dawn.jpg"), 0);
        File.WriteAllText(Path.Combine(Home, "Documents", "Letter.txt"), "Dear all");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static void Aged(string p, int hours) { File.SetCreationTime(p, Now.AddHours(-hours - 1)); File.SetLastWriteTime(p, Now.AddHours(-hours)); }

    private static void Jpeg(string path, int w, int h)
    {
        var px = new byte[w * h * 3];
        for (var i = 0; i < px.Length; i++) px[i] = (byte)(i * 7 / w);
        var e = new JpegBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr24, null, px, w * 3)) } };
        using var f = File.Create(path);
        e.Save(f);
    }

    private FilesEnv Env() => new(Path.Combine(_dir, "data"))
    {
        Now = () => Now,
        BinCount = () => 12,
        Drives = () => [new("Local Disk", "C:", @"C:\", 86L << 30, 476L << 30, true), new("Backup", "E:", @"E:\", 212L << 30, 931L << 30, false)],
        Pictures = Pics, Downloads = Down,
        Folders = [.. new[] { ("desk", "Desktop"), ("dl", "Downloads"), ("doc", "Documents"), ("pic", "Pictures"), ("music", "Music"), ("vid", "Videos") }.Select(f => new Place(f.Item1, f.Item2, Path.Combine(Home, f.Item2)))],
        Read = (at, hidden) => at == Places.Bin
            ? new([.. Directory.GetFiles(Down).Select(p => Listing.One(p)!).Select(e => e with { From = Path.Combine(Home, "Documents") })])
            : Listing.Read(at, hidden),
    };

    // ---- a window that is never shown

    private sealed class Stage : IDisposable
    {
        private readonly HwndSource _source;
        public FilesView View { get; }

        public Stage(FilesEnv env, string at, double w = 1300, double h = 820)
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            View = new FilesView(env, [new Tab(at)]) { Width = w, Height = h };
            var scale = 1.0;
            using (var g = System.Drawing.Graphics.FromHwnd(0)) scale = g.DpiX / 96;
            _source = new HwndSource(new HwndSourceParameters("files-test") { WindowStyle = unchecked((int)0x80000000), Width = (int)(w * scale), Height = (int)(h * scale) }) { RootVisual = View };
            Wait(() => View.Tabs.Count > 0 && View.IsLoaded);
            Settle();
        }

        public void Settle(int ms = 350)
        {
            var end = Environment.TickCount64 + ms;
            Wait(() => Environment.TickCount64 > end);
        }

        public static void Wait(Func<bool> done, int ms = 15000)
        {
            var end = Environment.TickCount64 + ms;
            while (!done())
            {
                Assert.True(Environment.TickCount64 < end, "waited too long");
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => frame.Continue = false);
                Dispatcher.PushFrame(frame);
                Thread.Sleep(5);
            }
        }

        public void Dispose() { _source.Dispose(); Dispatcher.CurrentDispatcher.InvokeShutdown(); }
    }

    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T t) yield return t;
            foreach (var x in All<T>(c)) yield return x;
        }
    }

    private static string Name(DependencyObject o) => System.Windows.Automation.AutomationProperties.GetName(o);
    private static void Click(FilesView v, string name) => All<Chip>(v).First(b => Name(b) == name).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    private static string Shown(DependencyObject v) => string.Join("|", All<TextBlock>(v).Where(t => t.IsVisible).Select(t => t.Text));

    private void Theme(bool light) => Look.Light = light;

    // ---- pictures

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryScreen_Draws(bool light) => WidgetSurfaceTests.OnSta(() =>
    {
        var output = Environment.GetEnvironmentVariable("NOTWIN_GALLERY");
        if (output is not null) WidgetGalleryTests.LoadFonts();
        Theme(light);
        try
        {
            var env = Env();
            env.Save(env.State with { LastFile = Path.Combine(Down, "Lease agreement.pdf"), LastOpened = Now.AddHours(-1), Pinned = [Path.Combine(Down, "Client work"), Path.Combine(Down, "Invoices")] });
            using var s = new Stage(env, Places.Home);
            var v = s.View;
            void Shot(string name)
            {
                s.Settle(500);
                v.UpdateLayout();
                if (output is not null) WidgetGalleryTests.Save(v, v.Width, v.Height, light, Path.Combine(output, $"files-{(light ? "light" : "dark")}-{name}.png"));
            }
            s.Settle(1200);
            Shot("1-home");
            Assert.Contains("GB free", Shown(v));

            v.OpenPlace(Down);
            Stage.Wait(() => v.Pane.Entries.Count == 12);
            v.Pane.Select([Path.Combine(Down, "Lake at dawn.jpg")]);
            Shot("2-folder");
            v.Pane.Select([Path.Combine(Down, "Notes from the call.txt")]);
            Shot("2b-text");
            var menu = v.GetType().GetMethod("FileMenu", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            v.Pane.Select([Path.Combine(Down, "Invoices")]);
            menu.Invoke(v, [new Point(520, 250)]);
            Shot("3-menu");
            v.Cover(null);

            v.OpenPlace(Pics);
            Stage.Wait(() => v.Pane.Entries.Count == 10);
            s.Settle(900);
            v.Pane.Select([v.Pane.Entries[1].Path, v.Pane.Entries[4].Path]);
            Shot("4-gallery");
            v.Cover(new QuickLook(v, v.Pane.Entries, 2, () => v.Cover(null)));
            s.Settle(700);
            Shot("5-quicklook");
            v.Cover(null);

            v.OpenPlace(Path.Combine(Down, "Old"));
            Shot("6-empty");
            v.OpenPlace(Places.Bin);
            Stage.Wait(() => v.Pane.Entries.Count == 8);
            v.Pane.Select([v.Pane.Entries[0].Path]);
            Shot("7-bin");

            v.OpenPlace(Down);
            Stage.Wait(() => v.Pane.Entries.Count == 12);
            var job = new FileJob("Copying 24 items to Backup");
            env.Begin(job);
            job.Pause(true);
            s.Settle(400);
            job.Report(0.64, 640, 1000);
            Shot("8-copying");
            env.End(job);
            File.WriteAllText(Path.Combine(Home, "Documents", "Budget 2027.xlsx"), "old");
            _ = v.Bring([Path.Combine(Down, "Budget 2027.xlsx")], Path.Combine(Home, "Documents"), false);
            Stage.Wait(() => Shown(v).Contains("Keep both"));
            Shot("9-clash");
        }
        finally { Look.Light = false; }
    });

    // ---- behaviour

    [Theory]
    [InlineData("jpg")]
    [InlineData("png")]
    [InlineData("bmp")]
    public void AThumbnail_IsTheRightWayUp(string type)
    {
        var px = new byte[200 * 120 * 3];
        Array.Fill(px, (byte)250, 0, px.Length / 2); // white above, black below
        BitmapEncoder e = type switch { "jpg" => new JpegBitmapEncoder(), "png" => new PngBitmapEncoder(), _ => new BmpBitmapEncoder() };
        e.Frames.Add(BitmapFrame.Create(BitmapSource.Create(200, 120, 96, 96, PixelFormats.Bgr24, null, px, 600)));
        var path = Path.Combine(_dir, "way up." + type);
        using (var f = File.Create(path)) e.Save(f);
        foreach (var size in new[] { 96, 480 })
        {
            var t = NotWin.Native.IconNative.GetThumbnail(path, size);
            Assert.NotNull(t);
            var (w, h, bgra) = t.Value;
            Assert.True(bgra[(h / 8 * w + w / 2) * 4] > 200 && bgra[(h * 7 / 8 * w + w / 2) * 4] < 50, $"upside down at {size}");
        }
    }

    private void On(string at, Action<Stage, FilesView, FilesEnv> body) => WidgetSurfaceTests.OnSta(() =>
    {
        var env = Env();
        using var s = new Stage(env, at);
        body(s, s.View, env);
    });

    [Fact]
    public void Folders_OpenGoBackAndUp_AndTheOneLeftIsSelected() => On(Down, (s, v, _) =>
    {
        v.OpenEntry(v.Pane.Entries.First(e => e.Name == "Fonts"));
        Stage.Wait(() => v.Pane.Entries.Count == 12 && v.Current.EndsWith("Fonts"));
        Click(v, "Back (Alt Left)");
        Stage.Wait(() => v.Pane.Selection.Has(Path.Combine(Down, "Fonts")));
        Assert.True(Places.Same(Down, v.Current));
        Click(v, "Forward (Alt Right)");
        Stage.Wait(() => v.Current.EndsWith("Fonts") && v.Pane.Entries.All(e => e.Name.StartsWith("file")));
    });

    [Fact]
    public void Tabs_KeepTheirOwnPlace() => On(Down, (s, v, _) =>
    {
        v.NewTab(Pics);
        Stage.Wait(() => v.Pane.Entries.Count == 10);
        Assert.Equal(2, v.Tabs.Count);
        Click(v, "Close tab (Ctrl W)");
        Stage.Wait(() => v.Pane.Entries.Count == 12);
        Assert.True(Places.Same(Down, v.Current));
    });

    [Fact]
    public void AFileMadeOutside_ShowsUpByItself() => On(Down, (s, v, _) =>
    {
        s.Settle();
        File.WriteAllText(Path.Combine(Down, "arrived.txt"), "x");
        Stage.Wait(() => v.Pane.Entries.Any(e => e.Name == "arrived.txt"));
    });

    [Fact]
    public void Bring_AsksAboutATakenName_KeepsBoth_AndUndoes() => On(Down, (s, v, env) =>
    {
        var docs = Path.Combine(Home, "Documents");
        var there = Path.Combine(docs, "Budget 2027.xlsx");
        File.WriteAllText(there, "old");
        var bring = v.Bring([Path.Combine(Down, "Budget 2027.xlsx")], docs, false);
        Stage.Wait(() => Shown(v).Contains("is already in"));
        Click(v, "Keep both");
        Stage.Wait(() => bring.IsCompleted);
        Assert.True(bring.Result);
        Assert.Equal("old", File.ReadAllText(there));
        Assert.Equal(3, Directory.GetFiles(docs).Length);
        Stage.Wait(() => All<Chip>(v).Any(b => Name(b) == "Undo"));
        Click(v, "Undo");
        Stage.Wait(() => Directory.GetFiles(docs).Length == 2);
        Assert.Equal("old", File.ReadAllText(there));
    });

    [Fact]
    public void Bring_Skip_TouchesNothing() => On(Down, (s, v, env) =>
    {
        var there = Path.Combine(Home, "Documents", "Budget 2027.xlsx");
        File.WriteAllText(there, "old");
        var bring = v.Bring([Path.Combine(Down, "Budget 2027.xlsx")], Path.GetDirectoryName(there)!, true);
        Stage.Wait(() => Shown(v).Contains("is already in"));
        Click(v, "Skip");
        Stage.Wait(() => bring.IsCompleted);
        Assert.False(bring.Result);
        Assert.Equal("old", File.ReadAllText(there));
        Assert.True(File.Exists(Path.Combine(Down, "Budget 2027.xlsx")));
    });

    [Fact]
    public void DeletingForGood_AsksFirst_AndCancelKeepsTheFile() => On(Down, (s, v, env) =>
    {
        var file = v.Pane.Entries.First(e => e.Name == "Site backup.zip");
        var delete = v.Delete([file], true);
        Stage.Wait(() => Shown(v).Contains("for good?"));
        Click(v, "Cancel");
        Stage.Wait(() => delete.IsCompleted);
        Assert.True(File.Exists(file.Path));
        delete = v.Delete([file], true);
        Stage.Wait(() => Shown(v).Contains("for good?"));
        Click(v, "Delete");
        Stage.Wait(() => delete.IsCompleted);
        Assert.False(File.Exists(file.Path));
    });

    [Fact]
    public void Search_FindsInFoldersBelow_AndClearingBringsTheFolderBack() => On(Home, (s, v, _) =>
    {
        var box = All<TextBox>(v).First(t => Name(t) == "Search");
        box.Text = "budget";
        Stage.Wait(() => v.Pane.Entries.Count == 1 && v.Pane.Entries[0].Name == "Budget 2027.xlsx");
        box.Text = "nothing has this name";
        Stage.Wait(() => Shown(v).Contains("Nothing found"));
        box.Text = "";
        Stage.Wait(() => v.Pane.Entries.Count == 6);
    });

    [Fact]
    public void Renaming_TypesOverTheNameOnly_AndRenamesTheFile() => On(Down, (s, v, _) =>
    {
        v.Pane.Select([Path.Combine(Down, "Interview.mp3")]);
        v.UpdateLayout();
        Click(v, "Rename (F2)");
        var box = All<TextBox>(v.Pane).Single();
        Assert.Equal("Interview", box.SelectedText);
        box.Text = "Radio.mp3";
        box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box)!, 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Stage.Wait(() => File.Exists(Path.Combine(Down, "Radio.mp3")));
        Stage.Wait(() => v.Pane.Selection.Has(Path.Combine(Down, "Radio.mp3")));
        Assert.False(File.Exists(Path.Combine(Down, "Interview.mp3")));
    });

    [Fact]
    public void AShortFolder_StartsAtTheTop() => On(Path.Combine(Home, "Documents"), (s, v, _) =>
    {
        var y = All<TileView>(v.Pane).Single().TranslatePoint(default, v.Pane).Y;
        Assert.InRange(y, 0, 80);
    });

    [Fact]
    public void Dropping_OnTheSameDriveMoves_WithCtrlCopies_AndOnAFolderGoesInside() => On(Down, (s, v, _) =>
    {
        var letter = Path.Combine(Home, "Documents", "Letter.txt");
        var empty = new Point(v.Pane.ActualWidth / 2, v.Pane.ActualHeight - 4);
        var ctrl = Drop(v, letter, empty, DragDropKeyStates.ControlKey);
        Assert.Equal(DragDropEffects.Copy, ctrl);
        Stage.Wait(() => File.Exists(Path.Combine(Down, "Letter.txt")));
        Assert.True(File.Exists(letter));

        var budget = Path.Combine(Down, "Budget 2027.xlsx");
        var old = All<TileView>(v.Pane).First(t => t.Entry?.Name == "Old");
        var moved = Drop(v, budget, old.TranslatePoint(new(old.ActualWidth / 2, 60), v.Pane), DragDropKeyStates.None);
        Assert.Equal(DragDropEffects.None, moved); // we moved it: the source must not delete anything
        Stage.Wait(() => File.Exists(Path.Combine(Down, "Old", "Budget 2027.xlsx")) && !File.Exists(budget));
    });

    // Windows normally makes these arguments; the constructor is not public.
    private static DragDropEffects Drop(FilesView v, string path, Point at, DragDropKeyStates keys)
    {
        var e = (DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null,
            [FileClipboard.Data([path], null), keys, DragDropEffects.Copy | DragDropEffects.Move, v.Pane, at], null)!;
        e.RoutedEvent = DragDrop.DropEvent;
        v.Pane.RaiseEvent(e);
        return e.Effects;
    }

    [Fact]
    public void AFolderOfTenThousand_DrawsOnlyWhatIsInView() => On(Down, (s, v, _) =>
    {
        var many = Enumerable.Range(0, 10_000).Select(i => new FileEntry($@"C:\none\{i}.txt", $"{i}.txt", false, i, Now, Now)).ToList();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        v.Pane.Show(many, new(FileView.List, FileSort.Name, false), false, false, Now);
        v.UpdateLayout();
        Assert.InRange(All<TileView>(v.Pane).Count(), 5, 60);
        Assert.True(clock.ElapsedMilliseconds < 1500, $"took {clock.ElapsedMilliseconds} ms");
        v.Pane.Go(9_999);
        v.UpdateLayout();
        Stage.Wait(() => All<TileView>(v.Pane).Any(t => t.Entry?.Name == "9999.txt"));
        Assert.InRange(All<TileView>(v.Pane).Count(), 5, 60);
    });
}
