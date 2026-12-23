using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using NotWin.Core;
using NotWin.Core.Widgets;
using NotWin.Settings;

namespace NotWin.Tests;

[Collection("WidgetTheme")]
public sealed class LookSettingsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("notwin-look").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private static void Up(DependencyObject root, string name) => Stand.All<Border>(root).First(b => AutomationProperties.GetName(b) == name)
        .RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });

    [Fact]
    public void AccentsAndLayouts() => Stand.Run(() =>
    {
        var now = new ShellSettings { Accent = "blue", WidgetList = DesktopLayout.Default };
        var shelf = new LayoutShelf(_dir);
        string? picked = null;
        var rows = SettingsWindow.LayoutRows(new(shelf, l => now = l.On(now, 1480, 740), () => now = SharedLayout.Back(now)), () => now, null);
        var page = new StackPanel { Background = System.Windows.Media.Brushes.Black };
        page.Children.Add(SettingsWindow.Card("THEME", SettingsWindow.AccentRow(now.Accent, id => picked = id)));
        page.Children.Add(SettingsWindow.Card("LAYOUTS", rows));
        using var s = new Stand(page, 392, 420);
        Up(page, "Violet");
        Assert.Equal("violet", picked);
        Up(page, "Save this one");
        Up(page, "Save this one");
        Assert.Equal(["My layout", "My layout 2"], shelf.Names());
        page.UpdateLayout();
        s.Save("settings-look");
        now = now with { Accent = "green", WidgetList = new([]) };
        Up(page, "Use");
        Assert.Equal(("blue", 9), (now.Accent, now.WidgetList!.Widgets.Count));
        Up(page, "Save this one"); // draws again, now with the way back
        Up(page, "Go back to the one before");
        Assert.Equal(("green", 0), (now.Accent, now.WidgetList!.Widgets.Count));
        Up(page, "Delete");
        Assert.Equal(3, shelf.Names().Count); // asked once more
        Up(page, "Delete?");
        Assert.Equal(2, shelf.Names().Count);
    });

    [Fact]
    public void TheAccentIsTheOneChosen() => Stand.Run(() =>
    {
        try
        {
            Assert.True(Theme.Accent.Use("blue"));
            Assert.False(Theme.Accent.Use("blue"));
            var r = new ResourceDictionary();
            Theme.ShellTheme.Apply(r, true);
            Assert.Equal(Theme.Accent.DeepColour, ((System.Windows.Media.SolidColorBrush)r["Shell.OnBg"]).Color);
            Assert.Same(Theme.Accent.Fill, Theme.Look.Accent);
            Assert.NotEqual(Theme.Look.Red, Theme.Look.Accent);
            new SettingsStore(_dir).Save(new() { Accent = "teal" });
            var told = 0;
            using var watch = Theme.Accent.Follow(_dir, System.Windows.Threading.Dispatcher.CurrentDispatcher, () => told++);
            Assert.Equal("teal", Theme.Accent.Id);
            new SettingsStore(_dir).Save(new() { Accent = "pink" });
            Stand.Wait(() => told == 1);
            Assert.Equal("pink", Theme.Accent.Id);
        }
        finally { Theme.Accent.Use(null); }
    });
}
