using System.Globalization;
using System.Windows.Media;
using System.Windows;
using System.Windows.Controls;
using NotWin.Core.Widgets;
using NotWin.Notch;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// Screen time (Plan 13, redesigned 2026-12-22; 2×1 / 2×2): today's time at the PC in dots ("6H20"), how it compares
/// with the 7-day average, and the week as columns of dots (one dot per hour, more on a very long day), today red. The
/// 2×2 marks the average as a line across the week. No app names. Redraws when the tracker counts another minute.
/// </summary>
public sealed class ScreenTimeWidget : IDesktopWidget
{
    private readonly ScreenTimeTracker _tracker;
    private WidgetSize _size;
    private Border? _host;

    public ScreenTimeWidget(ScreenTimeTracker tracker)
    {
        _tracker = tracker;
        _tracker.Changed += Fill;
    }

    public WidgetKind Kind => WidgetKind.ScreenTime;

    public FrameworkElement Build(WidgetSize size)
    {
        _size = size;
        _host = new Border();
        Fill();
        return _host;
    }

    private void Fill()
    {
        if (_host is null) return;
        var now = _tracker.Now;
        var log = _tracker.Log;
        var minutes = log.Today(now);
        var average = log.Average7(now);
        var today = ScreenTimeLog.Format(minutes);
        var versus = HourScale.Versus(minutes, average);
        var ink = versus is { Under: true } ? WidgetTheme.GreenText : WidgetTheme.Dim;
        var week = log.Week(now);
        const int rows = 8;
        var perDot = HourScale.PerDot(week.Select(d => d.Minutes), rows);
        List<int> columns = [.. week.Select(d => HourScale.Dots(d.Minutes, perDot))];
        var tip = $"Average {ScreenTimeLog.Format(average)} a day over 7 days" + (perDot > 1 ? $" · one dot is {perDot} hours" : "");
        var f = Face.Card(_size);
        f.ToolTip = tip;
        f.Background = Brushes.Transparent;
        if (_size.H == 1)
        {
            f.Label("Today", 20, 33);
            f.Dots(today, 20, 45, 4.4, 1.5, max: 146);
            if (versus is { } v)
            {
                f.Icon(v.Under ? "down" : "up", 18, 101, 13, ink);
                f.Label(v.Text, 36, 112, ink, max: 136);
            }
            f.Put(new DotChartView { ColumnCount = 7, Rows = rows, Dot = 6, Gap = 3, ColumnGap = 7.6, AccentColumn = 6, On = WidgetTheme.Text, Off = WidgetTheme.Unlit, Columns = columns }, 177, 31);
            Letters(f, week, 180, 13.6, 118, 10.5);
        }
        else
        {
            f.Dots(today, 20, 22, 5.6, 1.9, max: 150);
            f.Label("Today", 264, 36, WidgetTheme.Text, At.End);
            if (versus is { } v)
            {
                var text = ((int)Math.Round(Math.Abs(minutes - average) * 100.0 / average)).ToString(CultureInfo.InvariantCulture) + "% VS AVG";
                f.Label(text, 264, 58, ink, At.End);
                f.Icon(v.Under ? "down" : "up", 264 - text.Length * 6.6 - 17, 47, 13, ink);
            }
            const double bottom = 228, pitch = 15.4;
            f.Put(new DotChartView { ColumnCount = 7, Rows = rows, Dot = 9, Gap = 6.4, Across = 2, ColumnGap = 10.4, AccentColumn = 6, On = WidgetTheme.Text, Off = WidgetTheme.Unlit, Columns = columns },
                25.8, bottom - (rows - 1) * pitch - 4.5);
            if (average > 0)
            {
                var y = bottom - Math.Min(rows - 0.5, average / 60.0 / perDot - 0.5) * pitch;
                var line = f.Line(20, y, 264, y, WidgetTheme.Soft, 1.4);
                line.StrokeDashArray = [0, 3.6];
                line.StrokeDashCap = PenLineCap.Round;
            }
            Letters(f, week, 38, 34.8, 258, 12);
        }
        _host.Child = f;
    }

    private static void Letters(Face f, IReadOnlyList<(DateOnly Day, int Minutes)> week, double x, double pitch, double y, double size)
    {
        for (var i = 0; i < week.Count; i++)
            f.Label(week[i].Day.DayOfWeek.ToString()[..1], x + i * pitch, y, i == week.Count - 1 ? WidgetTheme.AccentText : null, At.Middle, size);
    }

    public void Dispose() => _tracker.Changed -= Fill;
}
