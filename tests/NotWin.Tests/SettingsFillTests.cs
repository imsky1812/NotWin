using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Core;
using NotWin.Core.Widgets;
using NotWin.GoogleCalendar;
using NotWin.Settings;

namespace NotWin.Tests;

/// <summary>Settings leaves no empty corner and no half empty rows of buttons (user 2026-12-23).</summary>
[Collection("WidgetTheme")]
public sealed class SettingsFillTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("notwin-fill").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private static Rect Where(FrameworkElement e, Visual root) => e.TransformToAncestor(root).TransformBounds(new(0, 0, e.ActualWidth, e.ActualHeight));

    private (Window Window, FrameworkElement Root) Make(bool everything)
    {
        var now = new ShellSettings { Accent = "teal", WidgetList = DesktopLayout.Default };
        string[] labels = ["Volume and brightness in the notch", "Win+1 to 9 open the dock's apps", "Unread numbers on the dock's icons", "Quiet clicks for switches and the timer", "Recent files in Start",
            "Hidden icons in NotWin's own list", "Alt+Tab: NotWin's windows", "Drag a window to the notch for layouts", "Win+V: NotWin's clipboard", "Win+Shift+S: NotWin's screenshots", "Ctrl+Shift+Esc opens NotWin Tasks",
            "Files opens photos, videos and notes in NotWin", "Phones and pen drives open in NotWin Files", "Search opens NotWin's apps, not Windows'"];
        var rows = labels.Select((l, i) => new SettingsWindow.PartSwitch(l, () => i % 3 != 0, _ => { })).ToList();
        var make = typeof(SettingsWindow).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
        var window = (Window)make.Invoke(make.GetParameters().Select(p => p.Name switch
        {
            "settings" => () => now,
            "setStart" or "setKeep" => (Action<bool>)(_ => { }),
            "saveWeather" => (Action<Core.Forecast.WeatherPlace>)(_ => { }),
            "quit" => (Action)(() => { }),
            "widgets" => new SettingsWindow.WidgetOptions(_ => { }, () => { }, () => true, _ => Task.CompletedTask)
                { Accent = () => "teal", SetAccent = _ => { }, Layouts = new(new LayoutShelf(_dir), _ => { }, () => { }) },
            "effects" => new SettingsWindow.DockEffects(_ => { }, _ => { }, new(everything ? rows : rows[..3], everything ? _ => { } : null) { WindowsSnapBar = everything ? () => { } : null }),
            "calendar" => everything ? new GoogleCalendarService(_dir) : null,
            "sync" => everything ? new SettingsWindow.SyncOptions(() => @"C:\Users\Someone\Documents\NotWin", () => "SYNCED JUST NOW", _ => { }) : null,
            "wallpaper" => everything ? new SettingsWindow.WallpaperOptions(() => true, _ => { }, () => { }) : null,
            "update" => new SettingsWindow.UpdateOptions(() => "1.5.15", () => Task.FromResult("You're up to date."), () => { }),
            _ => (object?)null,
        }).ToArray());
        var root = (FrameworkElement)window.Content; // never shown
        window.Content = null;
        return (window, root);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BothColumnsEndOnTheSameLine_WhateverIsInThem(bool everything) => Stand.Run(() =>
    {
        WidgetGalleryTests.LoadFonts();
        var (window, root) = Make(everything);
        root.VerticalAlignment = VerticalAlignment.Top; // as tall as its contents, like the window
        using var s = new Stand(new Grid { Children = { root } }, 696, 1500);
        Stand.Settle();
        s.Save(everything ? "settings-full" : "settings-few");
        var columns = Stand.All<CardColumns>(root).Single();
        var cards = columns.Children.Cast<FrameworkElement>().ToList();

        void Full()
        {
            root.UpdateLayout();
            var sides = cards.Select(c => Where(c, columns)).GroupBy(r => r.X).OrderBy(g => g.Key).Select(g => g.OrderBy(r => r.Y).ToList()).ToList();
            Assert.Equal(2, sides.Count);
            foreach (var side in sides)
            {
                Assert.Equal(0, side[0].Top, 1);
                Assert.Equal(sides[0][^1].Bottom, side[^1].Bottom, 1);
                Assert.Equal(columns.ActualHeight, side[^1].Bottom, 1);
                for (var i = 1; i < side.Count; i++) Assert.Equal(16, side[i].Top - side[i - 1].Bottom, 1);
            }
        }
        Full();
        Assert.All(cards, c => Assert.InRange(c.ActualHeight - c.DesiredSize.Height, -0.1, 24)); // no card is made much taller than what is in it

        foreach (var row in Stand.All<FilledRow>(root).Where(r => r.IsVisible))
        {
            var last = Where(row.Children.Cast<FrameworkElement>().Last(c => c.IsVisible), row);
            Assert.Equal(row.ActualWidth, last.Right, 1);
        }

        var links = Stand.All<FilledRow>(root).FirstOrDefault(r => r.Children.Count == 3 && r.Children[0] is Border { Child: TextBlock { Text: "Photos by default…" } });
        if (everything) Assert.Equal(Where((FrameworkElement)links!.Children[0], links).Y, Where((FrameworkElement)links.Children[1], links).Y);
        Assert.DoesNotContain(Stand.All<TextBlock>(root), t => t.IsVisible && t.Text.Length == 0 && t.ActualHeight > 0); // no empty lines

        // A little more in a card moves no card to the other side; a lot less deals them again. Both end filled.
        var before = cards.Select(c => Where(c, columns).X).ToList();
        ((StackPanel)((Border)cards[0]).Child).Children.Add(new Border { Height = 40 });
        Full();
        Assert.Equal(before, cards.Select(c => Where(c, columns).X));
        ((StackPanel)((Border)cards[0]).Child).Children.Add(new Border { Height = 500 });
        Full();
        window.Close();
    });

    [Fact]
    public void Tab_GoesDownOneColumn_ThenTheOther() => Stand.Run(() =>
    {
        var columns = new CardColumns { ColumnWidth = 100, Gap = 10 };
        foreach (var h in new[] { 50.0, 50, 50, 50 }) columns.Children.Add(new Border { Height = h, Child = new Button { Content = "Button" } });
        using var s = new Stand(columns, 210, 110);
        var order = columns.Children.Cast<FrameworkElement>().OrderBy(KeyboardNavigation.GetTabIndex).Select(c => Where(c, columns)).ToList();
        Assert.Equal([0.0, 0, 110, 110], order.Select(r => r.X));
        Assert.True(order[0].Y < order[1].Y && order[2].Y < order[3].Y);
    });

    [Fact]
    public void ARowOfButtons_FillsItsWidth_AndAFullOneGoesOn() => Stand.Run(() =>
    {
        var row = new FilledRow();
        foreach (var w in new[] { 60.0, 80, 100 }) row.Children.Add(new Border { MinWidth = w, Height = 20 });
        using var s = new Stand(row, 200, 60);
        var at = row.Children.Cast<FrameworkElement>().Select(c => Where(c, row)).ToList();
        Assert.Equal((200.0, 28.0, 200.0), (at[1].Right, at[2].Top, at[2].Right));
        Assert.Equal(8, at[1].Left - at[0].Right, 1);
    });
}
