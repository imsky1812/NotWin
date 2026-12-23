using System.Globalization;
using System.Windows.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using NotWin.Core.GoogleCalendar;
using NotWin.Core.Widgets;
using NotWin.GoogleCalendar;
using NotWin.Native;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// "Up next" (Plan 6b, user 2026-11-21; redesigned 2026-12-22): only the user's own plans from Google Calendar (meetings,
/// things they added, trips and bookings Gmail put in the calendar), never holidays or birthdays. The wait for the next
/// plan as a large dot number (red when soon), its title and place; the 2×2 lists the two after it, the 4×2 shows the day
/// as a six-hour strip. A click opens the event in Google Calendar in the browser. Redraws every minute while visible.
/// Titles, places and links are never logged.
/// </summary>
public sealed class AgendaWidget : IDesktopWidget
{
    private readonly GoogleCalendarService? _calendar;
    private readonly DispatcherTimer _minute = new() { Interval = TimeSpan.FromMinutes(1) };
    private Border? _host;
    private WidgetSize _size;
    private bool _paused;

    public AgendaWidget(GoogleCalendarService? calendar)
    {
        _calendar = calendar;
        _minute.Tick += (_, _) => Fill();
        if (_calendar is not null) _calendar.Changed += Fill;
    }

    public WidgetKind Kind => WidgetKind.Agenda;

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
        _minute.Start();
        Fill();
        _calendar?.RefreshSoon();
    }

    private void Fill()
    {
        if (_host is null) return;
        try { _host.Child = Draw(); }
        catch (Exception e)
        {
            Log.Error("up next widget draw failed", e);
            _host.Child = Message("UP NEXT", "");
        }
    }

    private FrameworkElement Draw()
    {
        if (_calendar?.Status != CalendarStatus.SignedIn)
            return Message("UP NEXT", "CONNECT GOOGLE CALENDAR IN SETTINGS");
        var now = DateTimeOffset.Now;
        var zone = TimeZoneInfo.Local;
        var events = CalendarFeed.Upcoming(_calendar.Events, now, 24);
        if (events.Count == 0) return Message("UP NEXT", "NOTHING PLANNED");
        var hero = AgendaHero.For(events[0], now, zone);
        return _size switch
        {
            { H: 1 } => Wide(events[0], hero, zone),
            { W: >= 4 } => Day(events, hero, now, zone),
            _ => List(events, hero, now, zone),
        };
    }

    private static string Hm(DateTimeOffset t, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(t, zone).ToString("HH:mm", CultureInfo.InvariantCulture);
    private static string Time(CalEvent e, TimeZoneInfo zone) => e.AllDay ? "ALL DAY" : Hm(e.Start, zone);
    private static string WithPlace(string time, CalEvent e) => string.IsNullOrWhiteSpace(e.Location) ? time : $"{time} · {e.Location}";
    private static Brush Ink(AgendaHero hero) => hero.Soon ? WidgetTheme.AccentText : WidgetTheme.Text;

    // 2×1: the wait on the left, the plan on the right.
    private static FrameworkElement Wide(CalEvent e, AgendaHero hero, TimeZoneInfo zone)
    {
        var f = Face.Card(new WidgetSize(2, 1));
        var ink = Ink(hero);
        var under = hero.Unit.Length > 0 ? hero.Unit : hero.Head;
        var over = hero.Head != "IN" && hero.Unit.Length > 0;
        if (over) f.Label(hero.Head, 20, 28, ink, max: 100);
        f.Dots(hero.Digits, 20, over ? 38 : 28, over ? 5.2 : 6.2, over ? 1.7 : 2, ink, max: 94);
        f.Label(under, 20, 109, ink, size: under.Length > 9 ? 10 : 12, max: 104);
        var title = f.Lines(e.Title, 128, 47, 140, 2, 20, 23);
        var one = title.DesiredSize.Height < 30;
        if (one) f.Move(title, 9);
        f.Label(Time(e, zone), 128, one ? 80 : 92, WidgetTheme.Soft, size: 12);
        if (e.Location is { } place) f.Label(place, 128, one ? 97 : 109, size: 12, max: 140);
        Open(f, 0, 0, 284, 136, e);
        return f;
    }

    // 2×2: the next plan large, then the two after it.
    private static FrameworkElement List(IReadOnlyList<CalEvent> events, AgendaHero hero, DateTimeOffset now, TimeZoneInfo zone)
    {
        var f = Face.Card(new WidgetSize(2, 2));
        var e = events[0];
        var ink = Ink(hero);
        f.Label(hero.Head, 20, 34, ink, size: 12);
        f.Dots(hero.Digits, 20, 45, 6.4, 2.1, ink);
        if (hero.Unit.Length > 0) f.Label(hero.Unit, 20 + Face.DotsWidth(hero.Digits, 6.4, 2.1) + 9, 101, ink, size: 12);
        if (!string.IsNullOrWhiteSpace(e.Location)) f.Icon("pin", 246, 20, 17, WidgetTheme.Dim);
        f.Text(e.Title, 20, 134, 21, FontWeights.Medium, max: 244);
        f.Label(WithPlace(Time(e, zone), e), 20, 153, size: 12, max: 244);
        Open(f, 0, 0, 284, 164, e);
        f.Rule(20, 173, 243, 6.93, 2);
        if (events.Count == 1) f.Label("Nothing else planned", 20, 204);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        for (var i = 1; i < Math.Min(events.Count, 3); i++)
        {
            var next = events[i];
            var y = 200 + (i - 1) * 43;
            var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(next.Start, zone).DateTime);
            var other = day > today;
            f.Label(!other ? next.AllDay ? "TODAY" : Hm(next.Start, zone) : day.ToString(day < today.AddDays(7) ? "ddd" : "d MMM", CultureInfo.InvariantCulture),
                20, y, WidgetTheme.Soft, size: 12);
            f.Text(next.Title, 74, y, 14, FontWeights.Medium, max: 190);
            f.Label(other || next.AllDay ? WithPlace(Time(next, zone), next) : next.Location ?? "", 74, y + 16, max: 190);
            Open(f, 12, y - 18, 260, 40, next);
        }
        return f;
    }

    // 4×2: the next plan large on the left; on the right six hours of its day with every plan in place.
    private static FrameworkElement Day(IReadOnlyList<CalEvent> events, AgendaHero hero, DateTimeOffset now, TimeZoneInfo zone)
    {
        var f = Face.Card(new WidgetSize(4, 2));
        var e = events[0];
        var ink = Ink(hero);
        f.Label(hero.Head == "IN" ? "UP NEXT" : "UP NEXT · " + hero.Head, 22, 36, size: 12, max: 260);
        f.Dots(hero.Digits, 22, 56, 10, 3.2, ink, max: 250);
        if (hero.Unit.Length > 0) f.Label(hero.Unit, 22 + Face.DotsWidth(hero.Digits, 10, 3.2) + 14, 145, ink, size: 14);
        f.Text(e.Title, 22, 206, 26, FontWeights.Medium, max: 256);
        f.Label(e.AllDay ? "ALL DAY" : $"{Hm(e.Start, zone)}–{Hm(e.End, zone)}", 22, 230, WidgetTheme.Soft, size: 13);
        if (e.Location is { } place) f.Label(place, 22, 250, size: 13, max: 256);
        Open(f, 0, 0, 286, 284, e);

        const double hourHeight = 34.5, top = 40;
        var (day, hour) = DayStrip.Window(e, now, zone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        if (day != today) f.Label(day.ToString("ddd d MMM", CultureInfo.InvariantCulture), 560, 26, null, At.End);
        for (var i = 0; i < DayStrip.Hours; i++) f.Label($"{hour + i:00}:00", 296, top + i * hourHeight + 4);
        f.Field(Enumerable.Range(0, 34).Select(i => (338.0, top + i * 6.4)), 2, WidgetTheme.Unlit);
        foreach (var b in DayStrip.Blocks(events, day, hour, zone))
        {
            var hot = hero.Soon && ReferenceEquals(b.Event, e);
            var w = b.Lanes == 2 ? 105.0 : 214.0;
            var (x, y, h) = (346 + b.Lane * 109.0, top + b.From * hourHeight + 2, (b.To - b.From) * hourHeight - 3);
            f.Box(x, y, w, h, 10, hot ? TileChrome.Accent : WidgetTheme.Unlit);
            f.Text(b.Event.Title, x + 12, y + Math.Min(h / 2 + 4.8, 20), 13.5, FontWeights.Medium, hot ? Brushes.White : null, max: w - 20);
            if (h > 45) f.Label(WithPlace(Hm(b.Event.Start, zone), b.Event), x + 12, y + 38, hot ? Brushes.White : null, max: w - 20);
            Open(f, x, y, w, h, b.Event);
        }
        if (day == today)
        {
            var y = top + (TimeZoneInfo.ConvertTime(now, zone).TimeOfDay.TotalHours - hour) * hourHeight;
            f.Line(338, y, 560, y, TileChrome.Accent, 1.6).IsHitTestVisible = false;
            f.Dot(338, y, 8, TileChrome.Accent);
        }
        if (events.FirstOrDefault(x => x.AllDay && !ReferenceEquals(x, e) && DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(x.Start, zone).DateTime) <= day) is { } allDay)
            f.Label("ALL DAY · " + allDay.Title, 346, 264, max: 214);
        return f;
    }

    private FrameworkElement Message(string head, string text)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        if (text.Length > 0)
        {
            // A dot calendar so the empty / not-connected state looks intentional (user 2026-11-28 polish).
            stack.Children.Add(new DotArtView
            {
                Rows = DotArt.Rows("calendar"), Dot = _size.H == 1 ? 2.2 : 3, Gap = _size.H == 1 ? 1.2 : 1.6, Fill = WidgetTheme.Dim,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, _size.H == 1 ? 8 : 12),
            });
        }
        var label = WidgetTheme.Label(head);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(label);
        if (text.Length > 0)
        {
            var body = WidgetTheme.Body(text, _size.H == 1 ? 11 : 12, FontWeights.SemiBold);
            body.TextWrapping = TextWrapping.Wrap;
            body.TextAlignment = TextAlignment.Center;
            body.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(body);
        }
        return stack;
    }

    // A click on that part of the tile opens the event in Google Calendar (https Google Calendar links only), through
    // Explorer so the browser is not elevated.
    private static void Open(Face f, double x, double y, double w, double h, CalEvent e)
    {
        if (!CalendarFeed.IsSafeLink(e.Link)) return;
        var link = e.Link!;
        var hit = f.Hit(x, y, w, h, () =>
        {
            if (!UnelevatedShell.Open(link, null, (m, _) => Log.Info("up next: " + m))) Log.Info("up next: the event did not open");
        });
        System.Windows.Automation.AutomationProperties.SetName(hit, $"Open {e.Title}");
    }

    public void Dispose()
    {
        _minute.Stop();
        if (_calendar is not null) _calendar.Changed -= Fill;
    }
}
