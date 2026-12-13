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
/// Glance strip (user 2026-12-05, Nothing-OS lock-strip direction): one wide widget that stacks the day and date (the
/// date in red), the time, the weather (temperature + a red condition pill) and the next calendar event (title + a
/// countdown pill, red when it is soon). Invents no data — it composes the clock, <see cref="WeatherService"/> and
/// <see cref="GoogleCalendarService"/> the rest of the shell already runs. 4×2 shows all three rows; 2×1 a compact two
/// rows. Redraws every minute (the time and the countdown) and whenever the weather or calendar changes. Titles never logged.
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
        // Bare removes the card's padding too, so the strip supplies its own breathing room.
        _host = new Border { Padding = new Thickness(_size.H == 2 ? 18 : 12, _size.H == 2 ? 14 : 8, _size.H == 2 ? 18 : 12, _size.H == 2 ? 14 : 8) };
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

    // 4×2 (Hero time, user 2026-12-13): the time as a large dot hero, the date beneath, then a dotted rule and the
    // weather + next event as quieter rows — a Nothing lock-screen read.
    private FrameworkElement Big()
    {
        var now = _now();
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(HeroTime(now, 54));
        stack.Children.Add(DateLine(now, 17));
        var rule = DottedRule(3);
        rule.Margin = new Thickness(0, 14, 0, 0);
        stack.Children.Add(rule);
        var weather = WeatherRow(6, 26, 11);
        if (weather is not null) { weather.Margin = new Thickness(0, 14, 0, 0); stack.Children.Add(weather); }
        var ev = EventRow(20);
        ev.Margin = new Thickness(0, weather is null ? 14 : 12, 0, 0);
        stack.Children.Add(ev);
        return stack;
    }

    // Big dot HH : mm, the colon in Nothing red — the hero of the strip.
    private FrameworkElement HeroTime(DateTime now, double size)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Dot(now.ToString("HH", CultureInfo.InvariantCulture), size, WidgetTheme.Text, default, FontWeights.SemiBold));
        row.Children.Add(Dot(":", size, TileChrome.Red, new Thickness(2, 0, 2, 0), FontWeights.SemiBold));
        row.Children.Add(Dot(now.ToString("mm", CultureInfo.InvariantCulture), size, WidgetTheme.Text, default, FontWeights.SemiBold));
        return row;
    }

    // SUN · 9 · AUG under the time, the day number in red.
    private FrameworkElement DateLine(DateTime now, double size)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        row.Children.Add(Dot(now.ToString("ddd", CultureInfo.InvariantCulture).ToUpperInvariant(), size, WidgetTheme.Soft));
        row.Children.Add(Dot(now.Day.ToString(CultureInfo.InvariantCulture), size, TileChrome.Red, new Thickness(7, 0, 7, 0), FontWeights.SemiBold));
        row.Children.Add(Dot(now.ToString("MMM", CultureInfo.InvariantCulture).ToUpperInvariant(), size, WidgetTheme.Soft));
        return row;
    }

    // A faint dotted rule across the strip's inner width (card width minus the strip's own padding).
    private FrameworkElement DottedRule(double dot)
    {
        var inner = _size.PxW - 2 * (_size.H == 2 ? 18 : 12);
        var pitch = dot * 3;
        var count = Math.Max(3, (int)(inner / pitch));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < count; i++)
            row.Children.Add(new Ellipse { Width = dot, Height = dot, Fill = WidgetTheme.Unlit, Margin = new Thickness(0, 0, pitch - dot, 0) });
        return row;
    }

    // 2×1: date + time on top, then weather and the next-event countdown on one compact line.
    private FrameworkElement Compact()
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(DateRow(20, 26));
        var second = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        var weather = WeatherRow(4.2, 20, 10);
        if (weather is not null) { weather.Margin = new Thickness(0, 0, 10, 0); second.Children.Add(weather); }
        if (NextEvent() is { } ev) second.Children.Add(Pill(ev.When, ev.Soon));
        else second.Children.Add(Dot("NOTHING NEXT", 15, WidgetTheme.Dim));
        stack.Children.Add(second);
        return stack;
    }

    // SUN · 9 · AUG on the left (the date number in red), the time on the right.
    private FrameworkElement DateRow(double labelSize, double timeSize)
    {
        var now = _now();
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(Dot(now.ToString("ddd", CultureInfo.InvariantCulture).ToUpperInvariant(), labelSize, WidgetTheme.Soft));
        left.Children.Add(Dot(now.Day.ToString(CultureInfo.InvariantCulture), labelSize, TileChrome.Red, new Thickness(8, 0, 8, 0), FontWeights.SemiBold));
        left.Children.Add(Dot(now.ToString("MMM", CultureInfo.InvariantCulture).ToUpperInvariant(), labelSize, WidgetTheme.Soft));

        var time = Dot(now.ToString("HH:mm", CultureInfo.InvariantCulture), timeSize, WidgetTheme.Text, default, FontWeights.Medium);
        var row = new DockPanel();
        DockPanel.SetDock(time, WpfDock.Right);
        row.Children.Add(time);
        row.Children.Add(left);
        return row;
    }

    // A dot weather glyph, the temperature and a red condition pill; null when there is no weather yet.
    private FrameworkElement? WeatherRow(double dot, double tempSize, double pill)
    {
        if (_weather?.Current is not { } r || _weather.Place is null) return null;
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new DotMatrix
        {
            Text = WeatherRules.Glyph(r.Kind, r.IsDay).ToString(), Dot = dot, Gap = dot * 0.4, Fill = WidgetTheme.Text,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0),
        });
        row.Children.Add(Dot($"{r.Temp}°C", tempSize, WidgetTheme.Text, new Thickness(0, 0, 12, 0), FontWeights.Medium));
        var pillBox = Pill(Condition(r.Kind), red: true);
        pillBox.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(pillBox);
        return row;
    }

    // UP NEXT + the event title, with a countdown pill (red when soon); a quiet line when nothing is planned.
    private FrameworkElement EventRow(double titleSize)
    {
        if (NextEvent() is not { } ev)
            // The long connect-prompt stays in plain text; it is too wide to read as dots.
            return _calendar?.Status == CalendarStatus.SignedIn
                ? Dot("NOTHING PLANNED", 15, WidgetTheme.Dim)
                : WidgetTheme.Label("CONNECT GOOGLE CALENDAR IN SETTINGS");
        var stack = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(Dot("UP NEXT", 15, WidgetTheme.Dim));
        var pill = Pill(ev.When, ev.Soon);
        pill.Margin = new Thickness(8, 0, 0, 0);
        head.Children.Add(pill);
        stack.Children.Add(head);
        var title = Dot(ev.Title, titleSize, WidgetTheme.Text, new Thickness(0, 5, 0, 0), FontWeights.SemiBold);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        stack.Children.Add(title);
        return stack;
    }

    private (string Title, string When, bool Soon)? NextEvent()
    {
        if (_calendar?.Status != CalendarStatus.SignedIn) return null;
        var events = CalendarFeed.Upcoming(_calendar.Events, DateTimeOffset.Now, 1);
        if (events.Count == 0) return null;
        var (when, soon) = CalendarFeed.Countdown(events[0], DateTimeOffset.Now, TimeZoneInfo.Local);
        return (events[0].Title, when, soon);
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

    // Dot-matrix text (DotGothic16) — the Nothing lock-strip look (user 2026-12-05).
    private static TextBlock Dot(string text, double size, Brush fill, Thickness margin = default, FontWeight? weight = null) => new()
    {
        Text = text, FontFamily = TileChrome.Dot, FontSize = size, Foreground = fill, Margin = margin,
        FontWeight = weight ?? FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center,
    };

    // A rounded pill like the Nothing lock strip: filled red with white text, or a quiet grey chip.
    private static FrameworkElement Pill(string text, bool red) => new Border
    {
        Background = red ? TileChrome.Red : WidgetTheme.Unlit,
        CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 2, 9, 3), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = text, FontFamily = TileChrome.Dot, FontSize = 14, FontWeight = FontWeights.SemiBold,
            Foreground = red ? Brushes.White : WidgetTheme.Text,
        },
    };

    public void Dispose()
    {
        _minute.Dispose();
        if (_weather is not null) _weather.Changed -= Fill;
        if (_calendar is not null) _calendar.Changed -= Fill;
    }
}
