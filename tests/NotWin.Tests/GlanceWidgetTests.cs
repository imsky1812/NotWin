using System.Windows;
using System.Windows.Controls;
using NotWin.Core.Widgets;
using NotWin.Widgets;
using static NotWin.Tests.WidgetSurfaceTests;

namespace NotWin.Tests;

/// <summary>
/// Glance strip (user 2026-12-05): the new date/time/weather/event strip renders its always-available parts (the day,
/// date and time) at both sizes even with no weather or calendar wired, and never throws.
/// </summary>
public sealed class GlanceWidgetTests
{
    [Theory]
    [InlineData(4, 2)]
    [InlineData(2, 1)]
    public void Glance_RendersDateAndTime_WithNoServices(int w, int h) => OnSta(() =>
    {
        var when = new DateTime(2026, 8, 9, 10, 20, 0);
        using var widget = new GlanceWidget(() => when, null, null);
        var host = widget.Build(new WidgetSize(w, h));
        host.Measure(new Size(600, 300));
        host.Arrange(new Rect(0, 0, 600, 300));
        host.UpdateLayout();
        var texts = ClockWidgetsTests.Tree(host).OfType<TextBlock>().Select(t => t.Text).ToList();
        // Compact shows the time as one "10:20"; the 4×2 Hero layout splits it "10" : "20" for the red colon.
        Assert.True(texts.Contains("10:20") || (texts.Contains("10") && texts.Contains("20")), "time");
        Assert.Contains("9", texts);     // the date number (red)
        Assert.Contains("AUG", texts);   // the month
    });
}
