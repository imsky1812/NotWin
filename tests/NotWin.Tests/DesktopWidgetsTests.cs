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
}
