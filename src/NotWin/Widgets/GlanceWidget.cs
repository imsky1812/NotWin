using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using NotWin.Core.Forecast;
using NotWin.Core.GoogleCalendar;
using NotWin.Core.Widgets;
using NotWin.Forecast;
using NotWin.GoogleCalendar;
using NotWin.Notch;
using NotWin.Notch.Dashboard;
using WpfDock = System.Windows.Controls.Dock;

namespace NotWin.Widgets;

/// <summary>
/// Glance strip (user 2026-12-05, Nothing-OS lock-strip direction; redesigned 2026-12-22): the time in dots, the day and
/// date (the date in red), a dotted rule, the weather and the next calendar event with a countdown pill, red when it is
/// soon. Invents no data — it composes the clock, <see cref="WeatherService"/> and <see cref="GoogleCalendarService"/>
/// the rest of the shell already runs. Redraws every minute and whenever the weather or calendar changes. Titles never logged.
/// </summary>
public sealed class GlanceWidget : IDesktopWidget
{
    private readonly Func<DateTime> _now;
    private readonly WeatherService? _weather;
    private readonly GoogleCalendarService? _calendar;
    private readonly MinuteTicker _minute;
    private Border? _host;
    private WidgetSize _size;
    private bool _paused;

    public GlanceWidget(Func<DateTime> now, WeatherService? weather, GoogleCalendarService? calendar)
    {
        _now = now;
        _weather = weather;
        _calendar = calendar;
        _minute = new MinuteTicker(Fill);
        if (_weather is not null) _weather.Changed += Fill;
        if (_calendar is not null) _calendar.Changed += Fill;
    }

    public WidgetKind Kind => WidgetKind.Glance;

    // Transparent, like the clock: the Nothing lock-strip sits straight on the wallpaper, no card (user 2026-12-05).
    public bool Bare => true;

    public FrameworkElement Build(WidgetSize size)
    {
        _size = size;
        _host = new Border();
        Fill();
        if (!_paused)
        {
            _minute.Start();
            _calendar?.RefreshSoon();
        }
        return _host;
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        if (paused) { _minute.Stop(); return; }
        Fill();
        _minute.Start();
        _calendar?.RefreshSoon();
    }

    private void Fill()
    {
        if (_host is null) return;
        try { _host.Child = _size.H == 2 ? Big() : Compact(); }
        catch (Exception e) { Log.Error("glance widget draw failed", e); }
    }

    private static string Up(DateTime t, string format) => t.ToString(format, CultureInfo.InvariantCulture).ToUpperInvariant();

    private WeatherReport? Weather => _weather is { Current: { } r, Place: not null } ? r : null;

    // 4×2: the time as a large dot hero, the date on its right, then a dotted rule and the weather beside the next event.
    private FrameworkElement Big()
    {
        var now = _now();
        var f = Face.Bare(_size);
        f.Dots(Up(now, "HH:mm"), 24, 26, 10.6, 3.4);
        Dot(f, Up(now, "ddd"), 556, 50, 24, WidgetTheme.Soft, At.End);
        Dot(f, now.Day.ToString(CultureInfo.InvariantCulture), 558, 100, 50, WidgetTheme.AccentText, At.End);
        Dot(f, Up(now, "MMM"), 556, 126, 24, WidgetTheme.Soft, At.End);
        f.Rule(24, 156, 532, 8.98, 3);
        var x = 24.0;
        if (Weather is { } r)
        {
            f.Dots(WeatherRules.Glyph(r.Kind, r.IsDay).ToString(), 24, 182, 6, 2.2);
            Dot(f, $"{r.Temp}°C", 110, 210, 30, WidgetTheme.Text);
            Dot(f, Condition(r.Kind), 110, 236, 17, WidgetTheme.Dim, max: 116);
            f.Field(Enumerable.Range(0, 9).Select(i => (236.0, 182.0 + i * 7)), 2.4, WidgetTheme.Unlit);
            x = 256;
        }
        if (NextEvent() is not { } ev)
        {
            // The long connect prompt stays in plain text; it is too wide to read as dots.
            if (_calendar?.Status == CalendarStatus.SignedIn) Dot(f, "NOTHING PLANNED", x, 212, 20, WidgetTheme.Dim);
            else f.Label("Connect Google Calendar in Settings", x, 212);
            return f;
        }
        Dot(f, ev.Title.ToUpperInvariant(), x, 203, 24, WidgetTheme.Text, max: 556 - x);
        var pill = Pill(f, ev.When, 556, 212, 30, 16, ev.Soon);
        pill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Dot(f, ev.Detail, x, 234, 17, WidgetTheme.Dim, max: Math.Max(0, 556 - x - pill.DesiredSize.Width - 12));
        return f;
    }

    // 2×1: the time and date on top, then the weather and the next event in one pill.
    private FrameworkElement Compact()
    {
        var now = _now();
        var f = Face.Bare(_size);
        f.Dots(Up(now, "HH:mm"), 18, 20, 5.2, 1.7);
        Dot(f, Up(now, "ddd"), 266, 40, 18, WidgetTheme.Soft, At.End);
        Dot(f, now.Day.ToString(CultureInfo.InvariantCulture), 266, 64, 22, WidgetTheme.AccentText, At.End);
        f.Rule(18, 82, 248, 9.1, 2.4);
        var x = 18.0;
        if (Weather is { } r)
        {
            f.Dots(WeatherRules.Glyph(r.Kind, r.IsDay).ToString(), 18, 95, 2.6, 1);
            Dot(f, $"{r.Temp}°", 56, 114, 20, WidgetTheme.Text);
            x = 104;
        }
        if (NextEvent() is not { } ev)
        {
            Dot(f, "NOTHING NEXT", x, 113, 15, WidgetTheme.Dim);
            return f;
        }
        var ink = ev.Soon ? Brushes.White : WidgetTheme.Text;
        TextBlock Part(string text) => new() { Text = text, FontFamily = TileChrome.Dot, FontSize = 15, Foreground = ink, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var when = Part(ev.When);
        when.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(when, WpfDock.Right);
        f.Put(new Border
        {
            Height = 26, MaxWidth = 266 - x, CornerRadius = new CornerRadius(13), Padding = new Thickness(11, 0, 11, 0), Background = ev.Soon ? TileChrome.Accent : WidgetTheme.Unlit,
            Child = new DockPanel { Children = { when, Part(ev.Title.ToUpperInvariant()) } },
        }, 266, 95, At.End);
        return f;
    }

    private static Border Pill(Face f, string text, double x, double y, double height, double size, bool red) =>
        f.Pill(text, x, y, height, size, red ? TileChrome.Accent : WidgetTheme.Unlit, red ? Brushes.White : WidgetTheme.Text, At.End);

    // Dot-matrix text (DotGothic16) — the Nothing lock-strip look (user 2026-12-05).
    private static TextBlock Dot(Face f, string text, double x, double baseline, double size, Brush fill, At at = At.Start, double max = double.PositiveInfinity) =>
        f.Text(text, x, baseline, size, null, fill, at, max, TileChrome.Dot);

    private (string Title, string When, bool Soon, string Detail)? NextEvent()
    {
        if (_calendar?.Status != CalendarStatus.SignedIn) return null;
        var events = CalendarFeed.Upcoming(_calendar.Events, DateTimeOffset.Now, 1);
        if (events.Count == 0) return null;
        var (when, soon) = CalendarFeed.Countdown(events[0], DateTimeOffset.Now, TimeZoneInfo.Local);
        var e = events[0];
        var start = e.AllDay ? "ALL DAY" : e.Start.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
        return (e.Title, when, soon, $"{start} {e.Location?.ToUpperInvariant()}".Trim());
    }

    private static string Condition(WeatherKind k) => k switch
    {
        WeatherKind.Clear => "CLEAR",
        WeatherKind.PartlyCloudy => "PARTLY CLOUDY",
        WeatherKind.Cloudy => "OVERCAST",
        WeatherKind.Fog => "FOG",
        WeatherKind.Drizzle => "DRIZZLE",
        WeatherKind.Rain => "RAINY",
        WeatherKind.Snow => "SNOW",
        _ => "STORM",
    };

    public void Dispose()
    {
        _minute.Dispose();
        if (_weather is not null) _weather.Changed -= Fill;
        if (_calendar is not null) _calendar.Changed -= Fill;
    }
}
