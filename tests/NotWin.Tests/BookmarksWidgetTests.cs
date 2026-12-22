using System.IO;
using System.Windows;
using System.Windows.Controls;
using NotWin.Core.Widgets;
using NotWin.Widgets;
using static NotWin.Tests.WidgetSurfaceTests;

namespace NotWin.Tests;

/// <summary>
/// URL bookmarks folder (user 2026-12-05): with no links it shows its name and the "ADD LINKS" prompt at both sizes and
/// never throws. (Favicon rendering needs the network, so it is exercised manually, not here; the link model is covered
/// by <c>BookmarksTests</c>.)
/// </summary>
public sealed class BookmarksWidgetTests
{
    private static BookmarksWidget Empty() =>
        new(new WidgetConfig(Title: "Dev"), new FaviconCache(Path.Combine(Path.GetTempPath(), "notwin-fav-test")), _ => { }, _ => { });

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    public void Bookmarks_RendersNameAndPrompt_WhenEmpty(int w, int h) => OnSta(() =>
    {
        using var widget = Empty();
        var host = widget.Build(new WidgetSize(w, h));
        host.Measure(new Size(400, 400));
        host.Arrange(new Rect(0, 0, 400, 400));
        host.UpdateLayout();
        var texts = ClockWidgetsTests.Tree(host).OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("DEV", texts, StringComparer.OrdinalIgnoreCase); // the folder name
        Assert.Contains("ADD LINKS", texts); // the empty-state count label
    });
}
