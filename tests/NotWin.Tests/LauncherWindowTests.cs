using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using NotWin.Core.Launcher;
using NotWin.Launcher;
using NotWin.Notch;

namespace NotWin.Tests;

/// <summary>Start ("Panel") and Search ("Tiles") of 2026-12-23. The window is never shown: its contents stand in a hidden one. Nothing is started.</summary>
[Collection("WidgetTheme")]
public sealed class LauncherWindowTests
{
    private static LaunchItem App(string name, string target = @"C:\Windows\System32\notepad.exe") => new(name == "Spotify" ? target : "app:" + name, name, LaunchKind.App, target, []);
    private static LaunchItem File(string name) => new(@"C:\Users\Public\Documents\" + name, name, LaunchKind.File, @"C:\Users\Public\Documents\" + name, []);

    private sealed class Case : IDisposable
    {
        public readonly List<LaunchItem> Pins = [.. "Chrome Files Spotify Code Notepad Photos Calculator Tasks Settings".Split(' ').Select(n => App(n))];
        public readonly List<LaunchItem> Files = [File("Budget notes.txt"), File("Holiday 14.jpg"), File("Marks.xlsx"), File("A very long name of a file that cannot fit in its row at all.pdf")];
        public readonly List<string> Did = [];
        public readonly Dictionary<string, int> Open;
        public readonly LauncherViewModel Vm;
        public readonly LauncherWindow Window;
        public readonly Stand Stand;
        public readonly Grid Root;

        public Case(LauncherSurface surface, double w = 1280, double h = 720, int pins = 9, Dictionary<string, int>? open = null)
        {
            Open = open ?? [];
            WidgetGalleryTests.LoadFonts();
            if (pins > Pins.Count) Pins.AddRange(Enumerable.Range(0, pins - Pins.Count).Select(i => App("App " + i)));
            LaunchItem[] all = [App("Spotify"), new LaunchItem("ms-settings:x", "Spot check", LaunchKind.Setting, "ms-settings:x", []), App("Store Spot", @"shell:AppsFolder\x!App"), .. Commands.All];
            Vm = new(new(() => all, () => Pins.Take(6).ToList(), () => Pins, () => new Dictionary<string, LaunchUsage>(),
                (_, _) => Task.FromResult<IReadOnlyList<LaunchItem>>([File("Spot prices.txt"), File("Spotlight mix.mp3")]),
                () => Pins, id => Pins.Exists(p => p.Id == id), Recent: () => Task.FromResult<IReadOnlyList<LaunchItem>>(Files),
                Windows: id => Open.GetValueOrDefault(id)), TimeSpan.Zero);
            Vm.LaunchRequested += i => Did.Add("open " + i.Name);
            Window = new(Vm) { Weather = () => new("c", "24°", "Partly cloudy"), Note = () => "Alarm 07:30" };
            Window.SwitchRequested += i => Did.Add("switch " + i.Name);
            Window.CloseWindowsRequested += i => Did.Add("close " + i.Name);
            Window.RunAsAdminRequested += i => Did.Add("admin " + i.Name);
            Window.PinRequested += i => { Did.Add("pin " + i.Name); Pins.Add(i); Vm.RefreshPinned(); };
            Window.UnpinRequested += i => { Did.Add("unpin " + i.Name); Pins.RemoveAll(p => p.Id == i.Id); Vm.RefreshPinned(); };
            Window.PowerRequested += p => Did.Add(p);
            Root = (Grid)Window.Content;
            Window.Content = null;
            Vm.LoadRecentAsync().Wait();
            Window.Prepare(surface, w, h);
            Stand = new(Root, w, h);
            Stand.Settle();
        }

        public Border Panel => Part<Border>("Panel");
        public T Part<T>(string name) where T : FrameworkElement => (T)Window.FindName(name);
        public Rect Where(FrameworkElement e) => e.TransformToAncestor(Root).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
        public Border Button(string says) => Stand.All<Border>(Root).Single(b => b.IsVisible && AutomationProperties.GetName(b) == says);
        public void Type(string text) { Part<TextBox>("SearchBox").Text = text; Stand.Settle(); }
        public void Key(Key key) { Window.OnKey(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(Root), 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent }); Stand.Settle(60); }
        public void Press(Border b) { b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent }); Stand.Settle(60); }
        public void Save(string name) { if (Environment.GetEnvironmentVariable("NOTWIN_GALLERY") is { Length: > 0 } dir) WidgetGalleryTests.Save(Root, Root.ActualWidth, Root.ActualHeight, Theme.ShellTheme.Light, Path.Combine(dir, name + ".png")); }
        public void Dispose() { Stand.Dispose(); Window.CloseForGood(); }
    }

    [Fact]
    public void AllApps_ComesFromTheRight_HomeFromTheLeft_AndTypingOnlyFades() => Stand.Run(() =>
    {
        var before = Theme.Motion.Enabled;
        Theme.Motion.Enabled = true;
        try
        {
            using var c = new Case(LauncherSurface.Start);
            (double Furthest, double Faintest) Watch(string part, Action act)
            {
                var (x, seen) = (0.0, 1.0);
                var view = c.Part<FrameworkElement>(part);
                void Look(object? s, EventArgs e) { var at = view.RenderTransform.Value.OffsetX; if (Math.Abs(at) > Math.Abs(x)) x = at; seen = Math.Min(seen, view.Opacity); }
                System.Windows.Media.CompositionTarget.Rendering += Look;
                act();
                Stand.Settle(400);
                System.Windows.Media.CompositionTarget.Rendering -= Look;
                Assert.Equal((0, 1), (view.RenderTransform.Value.OffsetX, view.Opacity)); // and all is as it was
                return (x, seen);
            }
            var all = Watch("AllAppsView", () => c.Vm.ShowAllApps());
            Assert.True(all.Furthest > 0 && all.Faintest < 1, all.ToString());
            Assert.True(Watch("HomeView", () => c.Vm.Back()).Furthest < 0);
            var typed = Watch("ResultsView", () => c.Type("spot"));
            Assert.True(typed.Furthest == 0 && typed.Faintest < 1, typed.ToString());
            Assert.Equal(1, Watch("ResultsView", () => c.Type("spoti")).Faintest); // the next letters change nothing but the results
        }
        finally { Theme.Motion.Enabled = before; }
    });

    [Fact]
    public void Start_ShowsTime_Pins_Recent_AndStaysAboveTheDock() => Stand.Run(() =>
    {
        using var c = new Case(LauncherSurface.Start);
        Assert.Equal(9, c.Part<System.Windows.Controls.Primitives.UniformGrid>("PinGrid").Children.Count);
        Assert.Equal(4, c.Part<System.Windows.Controls.Primitives.UniformGrid>("RecentGrid").Children.Count);
        var warm = Stand.All<DotMatrix>(c.Root).Single(d => d.Text == "24°");
        Assert.True(warm.IsVisible && warm.ActualWidth > 30, $"{warm.IsVisible} {warm.RenderSize} {warm.DesiredSize} {warm.Fill} {c.Where(warm)}");
        var at = c.Where(c.Panel);
        Assert.InRange(at.Bottom, 641, 643);
        Assert.True(at.Top >= 0);
        c.Save("start");

        var field = c.Where(c.Part<Border>("SearchField")).Top;
        c.Type("spot");
        c.Save("start-results");
        Assert.InRange(c.Where(c.Part<Border>("SearchField")).Top, field - 1, field + 1);
        Assert.InRange(c.Where(c.Button("Sleep")).Bottom, 600, 642);
        c.Type("");
        c.Vm.ShowAllApps();
        Stand.Settle();
        Assert.InRange(c.Where(c.Part<Border>("SearchField")).Top, field - 1, field + 1);
        c.Save("start-all");
    });

    [Fact]
    public void Start_ArrowsReachTheFiles_AndRestartAsksFirst() => Stand.Run(() =>
    {
        using var c = new Case(LauncherSurface.Start);
        foreach (var k in new[] { Key.Down, Key.Down, Key.Down, Key.Right, Key.Enter }) c.Key(k);
        Assert.Equal(["open Holiday 14.jpg"], c.Did);
        c.Press(c.Button("Restart"));
        Assert.Single(c.Did);
        c.Save("start-restart");
        c.Key(Key.Escape); // takes the question back
        c.Press(c.Button("Restart"));
        Assert.Single(c.Did);
        c.Press(c.Button("Shut down")); // asks anew: the other one is off
        Assert.Single(c.Did);
        c.Press(c.Button("Shut down"));
        Assert.Equal("shutdown", c.Did[^1]);
        c.Press(c.Button("Sleep"));
        Assert.Equal("sleep", c.Did[^1]);
    });

    [Fact]
    public void Search_TilesFollowTheChosenOne_AndTabWalksThem() => Stand.Run(() =>
    {
        using var c = new Case(LauncherSurface.Search);
        Assert.Equal(6, c.Part<System.Windows.Controls.Primitives.UniformGrid>("SuggestTiles").Children.Count);
        c.Save("search");
        c.Type("spot");
        Assert.Equal(5, c.Part<StackPanel>("ResultRows").Children.Count);
        Assert.Equal(6, c.Part<Grid>("ActionTiles").Children.Count);
        c.Save("search-app");
        c.Key(Key.Enter);
        Assert.Equal("open Spotify", c.Did[^1]);
        c.Key(Key.Tab);
        c.Key(Key.Enter);
        Assert.Equal("admin Spotify", c.Did[^1]);
        c.Press(c.Button("Unpin from Start"));
        Assert.Equal("unpin Spotify", c.Did[^1]);
        c.Press(c.Button("Pin to Start")); // the tile turned round
        Assert.Equal("pin Spotify", c.Did[^1]);
        c.Key(Key.Down);
        Assert.Equal(5, c.Part<Grid>("ActionTiles").Children.Count); // a Store app has no file to show
        c.Save("search-store");
        c.Key(Key.Enter); // back on Open
        Assert.Equal("open Store Spot", c.Did[^1]);
        c.Key(Key.Down);
        Assert.Single(c.Part<Grid>("ActionTiles").Children);
        c.Type("spotify");
        Assert.False(c.Part<Border>("RowsTile").IsVisible);
        c.Type("12*4");
        Assert.Empty(c.Part<Grid>("ActionTiles").Children);
        c.Save("search-sum");
        c.Key(Key.Enter);
        Assert.StartsWith("open 48", c.Did[^1]);
        c.Type("zzzz");
        Assert.True(c.Part<Border>("NoResults").IsVisible);
        c.Save("search-none");
    });

    private const string SpotifyId = @"C:\Windows\System32\notepad.exe";

    [Fact]
    public void Search_AnOpenApp_IsSwitchedTo() => Stand.Run(() =>
    {
        using var c = new Case(LauncherSurface.Search, open: new() { [SpotifyId] = 2 });
        c.Save("search-suggest");
        c.Type("spot");
        c.Save("search-open");
        c.Key(Key.Enter);
        c.Press(c.Button("Open new"));
        c.Press(c.Button("Close all windows"));
        Assert.Equal(["switch Spotify", "open Spotify", "close Spotify"], c.Did);
    });

    [Fact]
    public void Search_CompletesWhatIsTyped_AndScopesTheList() => Stand.Run(() =>
    {
        using var c = new Case(LauncherSurface.Search);
        var box = c.Part<TextBox>("SearchBox");
        var rest = c.Part<TextBlock>("Rest");
        string Shown() => string.Concat(rest.Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text));
        c.Type("Spo");
        box.CaretIndex = 3;
        Stand.Settle();
        Assert.Equal("Spotify", Shown());
        c.Save("search-rest");
        box.CaretIndex = 1; // in the middle of the word: nothing to finish
        Assert.Equal("", Shown());
        box.CaretIndex = 3;
        c.Key(Key.Right);
        Assert.Equal("Spotify", box.Text);
        c.Type("spot");
        c.Press(c.Button("Files"));
        Assert.Equal(2, c.Part<StackPanel>("ResultRows").Children.Count);
        c.Save("search-files");
        c.Press(c.Button("Settings"));
        Assert.Single(c.Vm.Results);
        c.Type("zzzz");
        Assert.True(c.Part<Border>("NoResults").IsVisible);
        c.Type("");
        c.Type("spot"); // starting over: everything again
        Assert.Equal(5, c.Vm.Results.Count);
    });

    [Fact]
    public void Search_Commands_RestartAsksFirst_AndAddressesOpen() => Stand.Run(() =>
    {
        using var c = new Case(LauncherSurface.Search);
        c.Type("lock");
        c.Save("search-command");
        c.Key(Key.Enter);
        Assert.Equal(["open Lock"], c.Did);
        c.Type("restart");
        c.Key(Key.Enter);
        Assert.Single(c.Did); // asked
        c.Save("search-restart");
        c.Type("shut down"); // another one: the question is gone
        c.Key(Key.Enter);
        Assert.Single(c.Did);
        c.Type("restart");
        c.Key(Key.Enter);
        Assert.Single(c.Did);
        c.Key(Key.Enter);
        Assert.Equal("open Restart", c.Did[^1]);
        c.Type("github.com/imsky1812");
        Assert.Equal((LaunchKind.Address, "https://github.com/imsky1812"), (c.Vm.SelectedItem!.Kind, c.Vm.SelectedItem.Target));
        c.Save("search-address");
        c.Type(@"C:\Windows");
        Assert.Equal(LaunchKind.Folder, c.Vm.SelectedItem!.Kind);
    });

    [Fact]
    public void Start_Commands_AlsoAskFirst() => Stand.Run(() =>
    {
        using var c = new Case(LauncherSurface.Start);
        c.Type("shut down");
        c.Key(Key.Enter);
        Assert.Empty(c.Did);
        c.Key(Key.Enter);
        Assert.Equal(["open Shut down"], c.Did);
    });

    [Fact]
    public void FileFace_SaysSizeAndAge_AndReadsPictures()
    {
        var dir = Directory.CreateTempSubdirectory("nw-face-").FullName;
        try
        {
            var text = Path.Combine(dir, "a.png");
            System.IO.File.WriteAllText(text, "not a picture");
            var (words, picture) = FileFace.Read(text, 64);
            Assert.StartsWith("13 B   today ", words);
            Assert.Null(picture);
            var real = Path.Combine(dir, "b.png");
            using (var s = System.IO.File.Create(real))
            {
                var e = new System.Windows.Media.Imaging.PngBitmapEncoder();
                e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(200, 100, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, new byte[80000], 800)));
                e.Save(s);
            }
            Assert.Equal(64, FileFace.Read(real, 64).Picture!.PixelWidth);
            Assert.Equal((null, null), FileFace.Read(Path.Combine(dir, "gone.png"), 64));
        }
        finally { Directory.Delete(dir, true); }
        var now = new DateTime(2026, 12, 23, 9, 0, 0);
        Assert.Equal(["1.5 MB", "2 KB", "3 GB"], new[] { 1572864L, 2048, 3L << 30 }.Select(FileFace.Size));
        Assert.Equal(["today 08:05", "yesterday"], new[] { now.AddMinutes(-55), now.AddHours(-20) }.Select(t => FileFace.Age(t, now)));
    }

    [Fact]
    public void SmallScreen_ManyPins_NothingIsCutOff() => Stand.Run(() =>
    {
        using var c = new Case(LauncherSurface.Start, 1024, 600, 40);
        Assert.InRange(c.Where(c.Panel).Top, 0, 30);
        c.Save("start-small");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Light(bool start) => Stand.Run(() =>
    {
        WidgetGalleryTests.LoadFonts();
        Theme.ShellTheme.Apply(Application.Current.Resources, true);
        try
        {
            using var c = new Case(start ? LauncherSurface.Start : LauncherSurface.Search);
            if (!start) c.Type("spot");
            c.Save(start ? "start-light" : "search-light");
        }
        finally { Theme.ShellTheme.Apply(Application.Current.Resources, false); }
    }, light: true);

    [Fact]
    public async Task RecentFiles_NewestFirst_OnlyWhatIsThere()
    {
        var dir = Directory.CreateTempSubdirectory("nw-recent-").FullName;
        try
        {
            Assert.Empty(await new FileSearchService((_, _) => [], dir).RecentAsync(4));
            Assert.Empty(await new FileSearchService((_, _) => [], null).RecentAsync(4));
            var shell = (dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            foreach (var (name, minutes, there) in new[] { ("old.txt", 30, true), ("new.txt", 1, true), ("gone.txt", 0, false) })
            {
                var file = Path.Combine(dir, name);
                System.IO.File.WriteAllText(file, "x");
                var link = shell.CreateShortcut(Path.Combine(dir, name + ".lnk"));
                link.TargetPath = file;
                link.Save();
                System.IO.File.SetLastWriteTimeUtc(Path.Combine(dir, name + ".lnk"), DateTime.UtcNow.AddMinutes(-minutes));
                if (!there) System.IO.File.Delete(file);
            }
            var files = new FileSearchService((_, _) => [], dir);
            Assert.Equal(["new.txt", "old.txt"], (await files.RecentAsync(4)).Select(i => i.Name));
            Assert.Equal(["new.txt"], (await files.RecentAsync(1)).Select(i => i.Name));
        }
        finally { Directory.Delete(dir, true); }
    }
}
