using System.Reflection;
using NotWin.Core;
using NotWin.Core.Widgets;
using NotWin.Widgets;

namespace NotWin.Tests;

/// <summary>The right-click menu of a widget. Nothing is attached to the real desktop.</summary>
[Collection("WidgetTheme")] // the theme is app-wide
public sealed class DesktopWidgetsTests
{
    private static List<string> Menu(WidgetPlacement p)
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        using var w = new DesktopWidgets(() => new ShellSettings(), _ => { }, (_, _) => null);
        typeof(DesktopWidgets).GetMethod("Measure", Hidden)!.Invoke(w, null);
        typeof(DesktopWidgets).GetField("_layout", Hidden)!.SetValue(w, new DesktopLayout([p]));
        return [.. w.MenuFor(p.Id).Select(r => (r.Checked == true ? "*" : "") + r.Text)];
    }

    [Fact]
    public void Menu_OffersItsSizes_ItsChoice_AndRemoval() => Stand.Run(() =>
    {
        Assert.Equal(["*Medium  2\u00D71", "Small  1\u00D71", "Large  2\u00D72", "Edit widgets", "Remove weather"], Menu(new(WidgetKind.Weather, new(2, 1), 0, 0, "a")));
        Assert.Equal(["*Small  1\u00D71", "Medium  2\u00D71", "Choose what it shows", "Edit widgets", "Remove toggle"], Menu(new(WidgetKind.Toggle, new(1, 1), 0, 0, "b")));
        Assert.Contains("*Round", Menu(new(WidgetKind.Photo, new(1, 1), 0, 0, "c", new WidgetConfig(Shape: "circle"))));
    });

    // User 2026-12-23: on a 1920 wide screen at 125% with large widgets, 150 px at the right could not be reached.
    [Theory]
    [InlineData(1920, 1080, 1.25, "L")]
    [InlineData(1920, 1080, 1.25, "S")]
    [InlineData(1920, 1080, 1, "M")]
    [InlineData(2560, 1440, 1.5, "L")]
    [InlineData(3840, 2160, 2, "M")]
    public void AWidgetGoesAsFarRight_AsLeft(int width, int height, double dpi, string size) => Stand.Run(() =>
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        using var w = new DesktopWidgets(() => new ShellSettings(), _ => { }, (_, _) => null);
        void Set(string field, object to) => typeof(DesktopWidgets).GetField(field, Hidden)!.SetValue(w, to);
        var scale = ShellSettings.ScaleFactor(size);
        Set("_monitor", new RectI(0, 0, width, height));
        Set("_scale", scale);
        Set("_px", dpi * scale);
        foreach (var s in new WidgetSize[] { new(1, 1), new(2, 1), new(2, 2) })
        {
            var layout = new DesktopLayout([new(WidgetKind.Calendar, s, 0, 0, "a")]);
            var left = w.ScreenRect(layout.TryMove(0, -500, 0, w.Area.W, w.Area.H).Layout.Widgets[0]);
            var right = w.ScreenRect(layout.TryMove(0, 99999, 0, w.Area.W, w.Area.H).Layout.Widgets[0]);
            Assert.InRange(left.Left - (width - right.Right), -1, 1);
            Assert.InRange(left.Left / (dpi * scale), DesktopLayout.Side - 1, DesktopLayout.Side + DesktopLayout.Snap / 2 + 1);
        }
    });
}
