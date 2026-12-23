using System.IO;
using System.Windows;
using System.Windows.Controls;
using NotWin.Core;
using NotWin.Core.Dock;
using NotWin.Dock;
using NotWin.Native;
using NotWin.Panel;

namespace NotWin.Tests;

/// <summary>The dock's additions of 2026-12-23. No window is shown, no key is sent, nothing is started.</summary>
public sealed class DockExtrasTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nw-dock-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    private sealed class Sounds : SoundHands
    {
        public int Level = 50;
        public List<int> Set = [];
        public List<uint> Pids = [];
        public override List<AppSound> Read() => [new(11, Level, false, true), new(12, 20, false, false), new(20, 90, false, true), new(0, 100, false, false)];
        public override (string File, string Name) About(uint pid) => pid switch { 11 or 12 => (@"C:\x\browser.exe", "Browser"), 20 => (@"C:\x\music.exe", "Music"), _ => ("", "Windows' sounds") };
        public override void Volume(IReadOnlyCollection<uint> pids, int percent) { Set.Add(percent); Pids = [.. pids]; Level = percent; }
        public override void Mute(IReadOnlyCollection<uint> pids, bool muted) { }
    }

    [Fact]
    public async Task Wheel_ChangesOnlyThatApp_OneStepAfterTheOther()
    {
        var hands = new Sounds();
        var sound = new DockSound(hands);
        string[] browser = [@"c:\X\Browser.exe"];
        var steps = await Task.WhenAll(sound.StepAsync(browser, 4), sound.StepAsync(browser, 4), sound.StepAsync(browser, -100));
        Assert.Equal([54, 58, 0], steps);
        Assert.Equal([11u, 12u], hands.Pids);
        Assert.Null(await sound.StepAsync([@"C:\x\quiet.exe"], 4));
        Assert.Null(await sound.ReadAsync([]));
        Assert.Equal(3, hands.Set.Count);
    }

    private (DockWindow Dock, DockViewModel Vm, DockController Controller) Make(ShellSettings? settings = null)
    {
        WidgetGalleryTests.LoadFonts(); // the window is drawn with the app's own fonts and measures
        var vm = new DockViewModel();
        var dock = new DockWindow(vm);
        var reveal = new DockReveal(vm, () => dock.Placement);
        var store = new SettingsStore(_dir);
        return (dock, vm, new DockController(dock, vm, reveal, store, settings ?? new(), new DockAppBar(), () => { }));
    }

    private static DockItem Item(string name, bool pinned = true, params AppWindow[] windows) => new(name, name, @"C:\Windows\System32\notepad.exe", pinned, windows);
    private static AppWindow W(string app, int h = 1, bool front = false) => new(h, app, "Window " + h, @"C:\Windows\System32\notepad.exe", front);

    [Fact]
    public void Menu_HasRecentFiles_Volume_AndWhatItHadBefore() => Stand.Run(() =>
    {
        var (_, _, c) = Make();
        var rows = c.ItemRows(Item("a", true, W("a"), W("a", 2)), [new("Plan", @"C:\plan.txt")], 64);
        Assert.Equal(["", "Plan", "", "New window", "Run as administrator", "Unpin from dock", "Close all windows"], rows.Select(r => r.Text));
        Assert.Equal(64, Stand.All<PanelSlider>(rows[2].Part!).Single().Value);
        rows = c.ItemRows(Item("a"), [], null);
        Assert.Equal(["Open", "Run as administrator", "Unpin from dock"], rows.Select(r => r.Text));
        Assert.False(rows[0].Line); // no line above the first row
        rows = c.ItemRows(new DockItem("Family_x!App", "Store", @"shell:AppsFolder\Family_x!App", false, [W("Family_x!App")]), [], null);
        Assert.Equal(["New window", "Pin to dock", "Close window"], rows.Select(r => r.Text)); // a Store app cannot run as administrator
    });

    [Fact]
    public void Marks_ShowOnlyWhenThereIsSomething() => Stand.Run(() =>
    {
        var (dock, vm, c) = Make();
        vm.Items.Add(new(Item("Chat", true, W("Chat")), IconGlyphs.App()));
        ReadAloudTests.Check((DependencyObject)dock.Content, "dock");
        var before = dock.ContentWidth;
        c.SetNotifications([]);
        Assert.Null(vm.Items[0].Badge);
        c.SetNotifications([new(1, "Chat", "Chat", "", DateTimeOffset.Now.AddMinutes(1))]);
        Assert.Equal("1", vm.Items[0].Badge);
        Assert.Equal(before, dock.ContentWidth); // the bar never gets wider for it
        c.UpdateSettings(s => s with { DockUnread = false });
        c.PaintMarks();
        Assert.Null(vm.Items[0].Badge);
    });

    [Fact]
    public void Pictures() => Stand.Run(() =>
    {
        var output = Environment.GetEnvironmentVariable("NOTWIN_GALLERY");
        foreach (var marks in new[] { false, true })
        {
            var (dock, vm, c) = Make();
            for (var i = 0; i < 6; i++)
                vm.Items.Add(new(Item("App " + i, true, i is 1 or 3 or 4 ? [W("App " + i, i, i == 3)] : []), IconGlyphs.App()));
            if (marks) { vm.Items[1].Badge = "3"; vm.Items[2].Badge = "9+"; vm.Items[4].Attention = true; }
            var bar = (Grid)dock.Content;
            var pill = (Border)bar.Children[0];
            (pill.Opacity, pill.RenderTransform) = (1, System.Windows.Media.Transform.Identity);
            dock.Content = null;
            bar.DataContext = vm;
            bar.Resources = dock.Resources;
            Look(bar, dock.ContentWidth, 60);
            Assert.Equal(marks ? 2 : 0, Stand.All<Border>(bar).Count(b => b.Name == "Badge" && b.Visibility == Visibility.Visible));
            if (output is not null) WidgetGalleryTests.Save(bar, dock.ContentWidth, 60, false, Path.Combine(output, $"dock-{(marks ? "marks" : "rest")}.png"));

            if (marks) continue;
            var popup = new DockPopup(c.ItemRows(Item("a", true, W("a"), W("a", 2)), [new("Budget notes.txt", @"C:\a.txt"), new("A very long name of a file that does not fit in the menu at all.docx", @"C:\b.txt")], 64));
            var menu = (FrameworkElement)popup.Content;
            popup.Content = null;
            System.Windows.Documents.TextElement.SetForeground(menu, (System.Windows.Media.Brush)Application.Current.FindResource("Dock.Text"));
            menu.Measure(new Size(400, 600));
            Look(menu, menu.DesiredSize.Width, menu.DesiredSize.Height);
            Assert.InRange(menu.DesiredSize.Width, 200, 340);
            if (output is not null) WidgetGalleryTests.Save(menu, menu.DesiredSize.Width, menu.DesiredSize.Height, false, Path.Combine(output, "dock-menu.png"));
        }
    });

    private static TrayIcon Tray(uint id, string tip) => new(1, id, Guid.Empty, 0x8001, 4, tip, false, IconGlyphs.App());

    [Fact]
    public void TrayMenu_KeepsItsCells_AndSaysWhatIsPressed() => Stand.Run(() =>
    {
        WidgetGalleryTests.LoadFonts();
        var menu = new TrayMenu(() => { });
        menu.Show([Tray(1, "Chat"), Tray(2, "Drive"), Tray(3, "Looks"), Tray(4, "Security"), Tray(5, "Bluetooth"), Tray(6, "Camera"), Tray(7, "")]);
        using var stand = new Stand(menu, TrayMenu.Columns * 44, 130);
        System.Windows.Documents.TextElement.SetForeground(menu, (System.Windows.Media.Brush)Application.Current.FindResource("Dock.Text"));
        var grid = Stand.All<System.Windows.Controls.Primitives.UniformGrid>(menu).Single();
        Assert.Equal(7, grid.Children.Count);
        var drive = grid.Children[1];
        var heard = new List<(uint, TrayPress)>();
        var closed = 0;
        menu.Pressed += (i, p, _) => heard.Add((i.Id, p));
        menu.CloseAsked += () => closed++;
        void Mouse(RoutedEvent what, System.Windows.Input.MouseButton button) =>
            drive.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, button) { RoutedEvent = what });
        Mouse(UIElement.MouseDownEvent, System.Windows.Input.MouseButton.Left);
        Mouse(UIElement.MouseUpEvent, System.Windows.Input.MouseButton.Left);
        Assert.Equal(0, closed); // a double click may follow
        Mouse(UIElement.MouseDownEvent, System.Windows.Input.MouseButton.Left);
        Mouse(UIElement.MouseUpEvent, System.Windows.Input.MouseButton.Left);
        Assert.Equal([(2u, TrayPress.LeftDown), (2u, TrayPress.LeftUp), (2u, TrayPress.LeftDouble), (2u, TrayPress.LeftUp)], heard);
        Assert.Equal(1, closed);
        Mouse(UIElement.MouseDownEvent, System.Windows.Input.MouseButton.Right);
        Mouse(UIElement.MouseUpEvent, System.Windows.Input.MouseButton.Right);
        Assert.Equal(2, closed);
        Assert.Equal((2u, TrayPress.RightUp), heard[^1]);
        if (Environment.GetEnvironmentVariable("NOTWIN_GALLERY") is { } output) WidgetGalleryTests.Save(menu, menu.ActualWidth, menu.ActualHeight, false, Path.Combine(output, "tray.png"));
        menu.Show([Tray(2, "Drive, up to date"), Tray(3, "Looks")]);
        Assert.Same(drive, grid.Children[0]); // the same cell: a press is never lost to an update
        Assert.Equal("Drive, up to date", System.Windows.Automation.AutomationProperties.GetName(drive));
        menu.Done();
    });

    private static void Look(FrameworkElement e, double w, double h)
    {
        e.Measure(new Size(w, h));
        e.Arrange(new Rect(0, 0, w, h));
        e.UpdateLayout();
        Stand.Settle();
    }
}
