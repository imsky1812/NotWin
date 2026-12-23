using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using NotWin.Core.GoogleCalendar;
using NotWin.Core.Widgets;
using NotWin.GoogleCalendar;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// Calendar widget (spec §6.5, redesigned 2026-12-22). 2×2 the month (serif header, S–S, today on a red circle, past days
/// quiet) with a dot under every day that has a Google Calendar event (Plan 6); 2×1 the big date, this week and the next
/// event (or "No events"); 1×1 the day, month and big date over the week in dots. Not signed in: plain dates, plus a
/// "connect" hint in edit mode only. Redraws at midnight, when the next event starts or ends, and when the events change;
/// asks for a refresh when it becomes visible.
/// </summary>
public sealed class CalendarWidget : IDesktopWidget
{
    private const string Hint = "CONNECT GOOGLE CALENDAR IN SETTINGS";
    private readonly DispatcherTimer _midnight = new();
    private readonly GoogleCalendarService? _calendar;
    private readonly Func<bool> _editing;
    private Border? _host;
    private WidgetSize _size;

    public CalendarWidget(GoogleCalendarService? calendar = null, Func<bool>? editing = null)
    {
        _calendar = calendar;
        _editing = editing ?? (() => false);
        _midnight.Tick += (_, _) => Fill();
        if (_calendar is not null) _calendar.Changed += Fill;
    }

    private bool SignedIn => _calendar?.Status == CalendarStatus.SignedIn;
    private bool ShowHint => _calendar is not null && !SignedIn && _editing();

    public WidgetKind Kind => WidgetKind.Calendar;

    // The month header's display serif (user 2026-12-13: Instrument Serif, the shared big-heading face). Falls back to Segoe UI.
    private static FontFamily Serif =>
        Application.Current?.TryFindResource("Font.Serif") as FontFamily ?? new FontFamily("Segoe UI");

    public FrameworkElement Build(WidgetSize size)
    {
        _size = size;
        _host = new Border();
        Fill();
        _calendar?.RefreshSoon();
        return _host;
    }

    public void SetPaused(bool paused)
    {
        if (!paused) _calendar?.RefreshSoon();
    }

    private void Fill()
    {
        if (_host is null) return;
        var now = DateTime.Now;
        var events = SignedIn ? _calendar!.Events : [];
        var next = CalendarFeed.NextEvent(events, DateTimeOffset.Now);
        try
        {
            _host.Child = _size switch
            {
                { W: 1 } => One(now),
                { H: 1 } => Wide(now, next, ShowHint),
                _ => Month(now, CalendarFeed.DaysWithEvents(events, TimeZoneInfo.Local), ShowHint),
            };
        }
        catch (Exception e)
        {
            Log.Error("calendar widget draw failed", e);
            _host.Child = One(now);
        }
        // The next redraw: midnight, or (2×1) when the shown event starts or ends, whichever comes first.
        var wait = now.Date.AddDays(1) - now;
        if (next is not null && _size is { H: 1, W: > 1 })
        {
            var at = next.Start > DateTimeOffset.Now ? next.Start : next.End;
            var untilEvent = at - DateTimeOffset.Now;
            if (untilEvent > TimeSpan.Zero && untilEvent < wait) wait = untilEvent;
        }
        _midnight.Stop();
        _midnight.Interval = wait + TimeSpan.FromSeconds(1);
        _midnight.Start();
    }

    private static string Up(DateTime t, string format) => t.ToString(format, CultureInfo.InvariantCulture).ToUpperInvariant();
    private static string N(int v) => v.ToString(CultureInfo.InvariantCulture);

    private static FrameworkElement One(DateTime now)
    {
        var f = Face.Card(new WidgetSize(1, 1));
        f.Label(Up(now, "ddd"), 17, 30, WidgetTheme.AccentText, size: 12);
        f.Label(Up(now, "MMM"), 119, 30, null, At.End, 12);
        f.Text(N(now.Day), 14, 100, 80, font: Serif);
        // The week in dots, Sunday first, today red.
        f.Field(Enumerable.Range(0, 7).Where(i => i != (int)now.DayOfWeek).Select(i => (19 + i * 16.4, 117.0)), 4.4, WidgetTheme.Unlit);
        f.Dot(19 + (int)now.DayOfWeek * 16.4, 117, 7, TileChrome.Accent);
        return f;
    }

    // 2×1: the date on the left; this week over the next event on the right.
    private static FrameworkElement Wide(DateTime now, CalEvent? next, bool hint)
    {
        var f = Face.Card(new WidgetSize(2, 1));
        f.Label(Up(now, "ddd"), 20, 31, WidgetTheme.AccentText, size: 12);
        f.Text(N(now.Day), 17, 103, 84, font: Serif);
        var sunday = now.Date.AddDays(-(int)now.DayOfWeek);
        for (var i = 0; i < 7; i++)
        {
            var (x, day) = (118 + i * 23.2, sunday.AddDays(i));
            var today = day == now.Date;
            if (today) f.Circle(x, 51, 10.5, TileChrome.Accent);
            f.Text("SMTWTFS"[i].ToString(), x, 32, 10.5, null, WidgetTheme.Dim, At.Middle, font: TileChrome.Mono);
            f.Text(N(day.Day), x, 55.2, 12, FontWeights.Medium, today ? Brushes.White : day < now.Date ? WidgetTheme.Dim : WidgetTheme.Text, At.Middle);
        }
        f.Line(108, 72, 266, 72, WidgetTheme.Unlit, 1);
        if (next is not null)
        {
            var when = CalendarFeed.WhenLabel(next, DateTimeOffset.Now, TimeZoneInfo.Local);
            if (when.StartsWith("TODAY ", StringComparison.Ordinal)) when = when["TODAY ".Length..];
            f.Text(next.Title, 108, 95, 14, FontWeights.Medium, max: 158);
            f.Label(next.Location is { } place ? $"{when} · {place}" : when, 108, 113, when == "NOW" ? WidgetTheme.AccentText : null, max: 158);
        }
        else if (hint)
        {
            var note = f.Label(Hint, 108, 92, size: 10);
            note.TextWrapping = TextWrapping.Wrap;
            note.Width = 158;
        }
        else
        {
            f.Text(now.ToString("MMMM yyyy", CultureInfo.InvariantCulture), 108, 95, 14, FontWeights.Medium, max: 158);
            f.Label("No events", 108, 113);
        }
        return f;
    }

    private static FrameworkElement Month(DateTime now, IReadOnlySet<DateOnly> busy, bool hint)
    {
        var f = Face.Card(new WidgetSize(2, 2));
        f.Text(now.ToString("MMMM", CultureInfo.InvariantCulture), 20, 46, 34, font: Serif);
        f.Label(N(now.Year), 264, 44, null, At.End, 12);
        for (var i = 0; i < 7; i++) f.Label("SMTWTFS"[i].ToString(), 34 + i * 36, 74, null, At.Middle);
        var today = DateOnly.FromDateTime(now);
        var cells = CalendarMonth.Build(now.Year, now.Month, today); // weeks start on Sunday
        var row = Math.Min(37, 148.0 / (cells.Count / 7 - 1)); // the weeks fill the tile whether there are five or six
        for (var i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            if (!cell.InMonth) continue;
            var date = new DateOnly(now.Year, now.Month, cell.Day);
            var (x, y) = (34.0 + i % 7 * 36, 100 + i / 7 * row);
            var ink = cell.IsToday ? Brushes.White : date < today ? WidgetTheme.Dim : WidgetTheme.Text;
            if (cell.IsToday) f.Circle(x, y, 15, TileChrome.Accent);
            f.Text(N(cell.Day), x, y + 4.5, 13, cell.IsToday ? FontWeights.Bold : FontWeights.Medium, ink, At.Middle);
            if (busy.Contains(date)) f.Dot(x, y + (cell.IsToday ? 10.5 : 12), 3.6, cell.IsToday ? Brushes.White : date < today ? WidgetTheme.Dim : TileChrome.Accent);
        }
        // Not signed in, edit mode only (spec §6.5): where to connect, over the bottom of the month.
        if (hint)
            f.Put(new Border { Background = WidgetTheme.Popup, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 4, 8, 4), Child = WidgetTheme.Label(Hint) }, 142, 250, At.Middle);
        return f;
    }

    public void Dispose()
    {
        _midnight.Stop();
        if (_calendar is not null) _calendar.Changed -= Fill;
    }
}
