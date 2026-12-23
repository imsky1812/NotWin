using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using NotWin.Core.Widgets;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// "Life in Dots" (Nothing Playground widget, user 2026-12-13; redesigned 2026-12-22): one dot for every day of the year,
/// lit up to today, today red, with the year's percentage and days left; under it the month, day and hour as rows of
/// dots. Pure maths (<see cref="LifeInDots"/>) feeds the rows; redraws once a minute.
/// </summary>
public sealed class LifeInDotsWidget : IDesktopWidget
{
    private readonly Func<DateTime> _now;
    private readonly MinuteTicker _minute;
    private Border? _host;
    private WidgetSize _size;
    private bool _paused;

    public LifeInDotsWidget(Func<DateTime> now)
    {
        _now = now;
        _minute = new MinuteTicker(Fill);
    }

    public WidgetKind Kind => WidgetKind.Life;

    public FrameworkElement Build(WidgetSize size)
    {
        _size = size;
        _host = new Border();
        Fill();
        if (!_paused) _minute.Start();
        return _host;
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        if (paused) { _minute.Stop(); return; }
        Fill();
        _minute.Start();
    }

    private void Fill()
    {
        if (_host is null) return;
        try
        {
            var now = _now();
            var (year, month, day, hour) = LifeInDots.Fractions(now);
            var wide = _size.W >= 4;
            var f = Face.Card(_size);
            var days = DateTime.IsLeapYear(now.Year) ? 366 : 365;
            var left = days - now.DayOfYear;
            var leftText = left == 0 ? "LAST DAY" : left == 1 ? "1 DAY LEFT" : $"{left} DAYS LEFT";
            var today = now.DayOfYear - 1;
            // 4×2: a column a week; 2×2: rows of 26.
            (double, double) At(int i) => wide ? (28 + i / 7 * 10.05, 130 + i % 7 * 10.05) : (22.4 + i % 26 * 9.6, 84 + i / 26 * 9.6);
            var dot = wide ? 6.2 : 5.4;
            f.Field(Enumerable.Range(today + 1, days - today - 1).Select(At), dot, WidgetTheme.Unlit);
            f.Field(Enumerable.Range(0, today).Select(At), dot, WidgetTheme.Text);
            f.Field([At(today)], dot * 1.7, TileChrome.Accent);
            if (wide)
            {
                f.Dots(Percent(year), 24, 24, 8, 2.6);
                f.Text(now.Year.ToString(CultureInfo.InvariantCulture), 556, 48, 24, FontWeights.Medium, at: Widgets.At.End);
                f.Label(leftText, 556, 72, null, Widgets.At.End, 12);
                Meter(f, "Month", month, 24, 238, 164, 20, 5);
                Meter(f, "Day", day, 208, 238, 164, 20, 5);
                Meter(f, "Hour", hour, 392, 238, 164, 20, 5);
            }
            else
            {
                f.Dots(Percent(year), 20, 20, 4.6, 1.6);
                f.Label("Year", 264, 32, WidgetTheme.Text, Widgets.At.End);
                f.Label(leftText, 264, 49, null, Widgets.At.End);
                Meter(f, "Mon", month, 20, 246, 70, 10, 4);
                Meter(f, "Day", day, 107, 246, 70, 10, 4);
                Meter(f, "Hr", hour, 194, 246, 70, 10, 4);
            }
            _host.Child = f;
        }
        catch (Exception e) { Log.Error("life-in-dots draw failed", e); }
    }

    private static string Percent(double fraction) => ((int)Math.Round(fraction * 100, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture) + "%";

    private static void Meter(Face f, string label, double fraction, double x, double y, double width, int count, double dot)
    {
        f.Label(label, x, y);
        f.Label(Percent(fraction), x + width, y, WidgetTheme.Text, Widgets.At.End);
        f.Bar(x, y + 13, width, count, LifeInDots.Lit(fraction, count), dot);
    }

    public void Dispose() => _minute.Dispose();
}
