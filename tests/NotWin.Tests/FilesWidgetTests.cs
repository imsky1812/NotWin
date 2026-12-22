using System.Windows;
using System.Windows.Controls;
using NotWin.Core.Widgets;
using NotWin.Dock;
using NotWin.Widgets;
using static NotWin.Tests.WidgetSurfaceTests;

namespace NotWin.Tests;

/// <summary>
/// Files folder (user 2026-12-05): with no items it shows its name and the "ADD FILES" prompt at both sizes and never
/// throws. (Shell icons and the native pickers need the desktop, so they are exercised manually; the path model is
/// covered by <c>ShortcutsTests</c>.)
/// </summary>
public sealed class FilesWidgetTests
{
    private static FilesWidget Empty() =>
        new(new WidgetConfig(Title: "Dev"), new AppIconCache((_, _) => null, () => 0), _ => { }, _ => { }, () => null, () => null);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    public void Files_RendersNameAndPrompt_WhenEmpty(int w, int h) => OnSta(() =>
    {
        using var widget = Empty();
        var host = widget.Build(new WidgetSize(w, h));
        host.Measure(new Size(400, 400));
        host.Arrange(new Rect(0, 0, 400, 400));
        host.UpdateLayout();
        var texts = ClockWidgetsTests.Tree(host).OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("DEV", texts, StringComparer.OrdinalIgnoreCase); // the folder name
        Assert.Contains("ADD FILES", texts);  // the empty-state count label
    });
}
