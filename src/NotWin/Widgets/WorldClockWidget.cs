using System.Windows.Media;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using NotWin.Core.Widgets;
using NotWin.Notch;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// World clock (Plan 13, redesigned 2026-12-22; repeatable; 1×1 circle, 2×1 pill): the time in the chosen zone in dots,
/// the zone's city and the difference from local time (with the day when it is another one). The 1×1 has a 24-hour ring,
/// midnight at the bottom: lit = daylight there today, red = now. The 2×1 marks the city on a dot map. Ticks once a minute.
/// </summary>
public sealed class WorldClockWidget : IDesktopWidget
{
    private readonly Func<DateTime> _utcNow;
    private readonly TimeZoneInfo _local;
    private readonly MinuteTicker _minute;
    private TimeZoneInfo _zone = TimeZoneInfo.Utc;
    private WidgetSize _size;
    private Border? _host;
    private bool _paused;

    /// <param name="local">This PC's zone (tests pass a fixed one).</param>
    public WorldClockWidget(Func<DateTime> utcNow, TimeZoneInfo? local = null)
    {
        _utcNow = utcNow;
        _local = local ?? TimeZoneInfo.Local;
        _minute = new MinuteTicker(Fill);
    }

    public WidgetKind Kind => WidgetKind.WorldClock;

    public void Configure(WidgetConfig? config)
    {
        var id = WidgetChoices.Normalize(WidgetKind.WorldClock, config?.Choice) ?? "UTC";
        try { _zone = TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { _zone = TimeZoneInfo.Utc; }
    }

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
        if (paused) _minute.Stop();
        else
        {
            Fill();
            _minute.Start();
        }
    }

    private void Fill()
    {
        if (_host is null) return;
        var utc = DateTime.SpecifyKind(_utcNow(), DateTimeKind.Utc);
        var there = TimeZoneInfo.ConvertTimeFromUtc(utc, _zone);
        var offset = ZoneLabels.Offset(_zone, utc);
        var localOffset = ZoneLabels.Offset(_local, utc);
        var time = there.ToString("HH:mm", CultureInfo.InvariantCulture);
        var gmt = ZoneLabels.GmtLabel(offset);
        var city = ZoneCity.For(_zone.Id);
        var name = city?.Name ?? gmt;
        var difference = ZoneLabels.Difference(localOffset, offset);
        if (there.Date != (utc + localOffset).Date) difference = there.ToString("ddd", CultureInfo.InvariantCulture).ToUpperInvariant() + " " + difference;
        var f = Face.Round(_size);
        f.ToolTip = $"{_zone.DisplayName}\n{there.ToString("dddd d MMMM", CultureInfo.CurrentCulture)}";
        f.Background = Brushes.Transparent; // the tooltip shows anywhere on the tile
        if (_size.W == 1)
        {
            var hours = Enumerable.Range(0, 48).Select(i => i / 2.0).ToList();
            var sun = city is { } p ? SolarPosition.SunTimes(DateOnly.FromDateTime(there), p.Lat, p.Lon, _zone) : null;
            bool Day(double h) => sun is { } s && (s.Rise <= s.Set ? h >= Hour(s.Rise) && h <= Hour(s.Set) : h >= Hour(s.Rise) || h <= Hour(s.Set));
            (double, double) At24(double h) => Face.Polar(68, 68, 57, h * 15 + 180);
            f.Field(hours.Where(h => !Day(h)).Select(At24), 2.6, WidgetTheme.Unlit);
            f.Field(hours.Where(Day).Select(At24), 2.6, WidgetTheme.Text);
            f.Field([At24(there.TimeOfDay.TotalHours)], 6.2, TileChrome.Accent);
            f.Label(name, 68, 50, WidgetTheme.Text, At.Middle, name.Length > 9 ? 10 : 11);
            f.Dots(time, 68, 59, 2.5, 1, at: At.Middle);
            f.Label(difference, 68, 97, at: At.Middle, size: 10);
        }
        else
        {
            f.Dots(time, 24, 37, 3.5, 1.1);
            f.Label(name, 25, 90, WidgetTheme.Text, size: 12);
            f.Label(difference, 25, 107);
            f.Field(DotMap.Dots(126, 4.2).Select(d => (142 + d.X, 44 + d.Y)), 2.8, WidgetTheme.Dash);
            if (city is { } p)
            {
                var (x, y) = DotMap.At(p.Lon, p.Lat, 126);
                f.Circle(142 + x, 44 + y, 7, null, TileChrome.Accent, 1.2);
                f.Dot(142 + x, 44 + y, 5.5, TileChrome.Accent);
            }
        }
        _host.Child = f;
    }

    private static double Hour(TimeOnly t) => t.Hour + t.Minute / 60.0;

    public void Dispose() => _minute.Dispose();
}
