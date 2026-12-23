using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using NotWin.Core.Forecast;
using NotWin.Core.Widgets;
using NotWin.Notch;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// Sun compass (Plan 13, redesigned 2026-12-22; 1×1 / 2×2 circle): a compass ring whose lit part is the sky the sun
/// crosses today, with the sun itself in red where it is now. The 1×1 has a dot arrow at the sun's azimuth, dim while it
/// is down; the 2×2 the sun's height (or "BELOW HORIZON"), sunrise and sunset. The place is the weather setting's
/// coordinates; the city is never shown. Redraws every 5 minutes and when the weather place changes.
/// </summary>
public sealed class SunCompassWidget : IDesktopWidget
{
    private readonly Func<WeatherPlace?> _place;
    private readonly Action<Action> _unsubscribe;
    private readonly Func<DateTime> _utcNow;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(5) };
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private WidgetSize _size;
    private Border? _host;
    private bool _paused, _disposed;

    public SunCompassWidget(Func<WeatherPlace?> place, Action<Action> subscribe, Action<Action> unsubscribe, Func<DateTime> utcNow)
    {
        _place = place;
        _unsubscribe = unsubscribe;
        _utcNow = utcNow;
        _timer.Tick += (_, _) => Fill();
        subscribe(OnPlaceChanged);
    }

    public WidgetKind Kind => WidgetKind.SunCompass;

    internal double ArrowAngle { get; private set; }
    internal bool SunDown { get; private set; }
    internal bool Ticking => _timer.IsEnabled;

    public FrameworkElement Build(WidgetSize size)
    {
        _size = size;
        _host = new Border();
        Fill();
        if (!_paused && !_disposed) _timer.Start();
        return _host;
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        if (paused) _timer.Stop();
        else if (!_disposed)
        {
            Fill();
            _timer.Start();
        }
    }

    private void OnPlaceChanged()
    {
        if (_dispatcher.CheckAccess()) Fill();
        else _dispatcher.BeginInvoke(Fill);
    }

    private void Fill()
    {
        if (_host is null || _disposed) return;
        var big = _size.W == 2;
        if (_place() is not { } place)
        {
            var hint = WidgetTheme.Label("Set a city in Settings");
            hint.TextWrapping = TextWrapping.Wrap;
            hint.TextAlignment = TextAlignment.Center;
            hint.HorizontalAlignment = HorizontalAlignment.Center;
            hint.MaxWidth = big ? 180 : 90;
            _host.Child = hint;
            return;
        }
        var utc = DateTime.SpecifyKind(_utcNow(), DateTimeKind.Utc);
        var (azimuth, elevation) = SolarPosition.Position(utc, place.Lat, place.Lon);
        ArrowAngle = azimuth;
        SunDown = elevation < -0.833;
        var ink = SunDown ? WidgetTheme.Dim : WidgetTheme.Text;
        var times = SolarPosition.SunTimes(DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local)), place.Lat, place.Lon, TimeZoneInfo.Local);
        var f = Face.Round(_size);
        double c = big ? 142 : 68, r = c - (big ? 18 : 12), dot = big ? 3.6 : 2.6;
        var degrees = Enumerable.Range(0, big ? 72 : 40).Select(i => i * 360.0 / (big ? 72 : 40)).ToList();
        var lit = Crossed(utc, place, times, elevation);
        f.Field(degrees.Where(d => !lit(d)).Select(d => Face.Polar(c, c, r, d)), dot, WidgetTheme.Unlit);
        f.Field(degrees.Where(lit).Select(d => Face.Polar(c, c, r, d)), dot, WidgetTheme.Text);
        foreach (var (letter, at) in new[] { ("N", 0), ("E", 90), ("S", 180), ("W", 270) })
        {
            if (big && letter == "S") continue; // the times are there
            var p = Face.Polar(c, c, c - (big ? 42 : 25), at);
            f.Label(letter, p.X, p.Y + (big ? 4.9 : 3.7), letter == "N" ? WidgetTheme.AccentText : null, At.Middle, big ? 14 : 10.5);
        }
        var sun = Face.Polar(c, c, r, azimuth);
        f.Circle(sun.X, sun.Y, big ? 10 : 6.5, WidgetTheme.Popup);
        f.Circle(sun.X, sun.Y, big ? 7.5 : 5, SunDown ? WidgetTheme.Dim : TileChrome.Accent);
        if (big)
        {
            if (SunDown) f.Label("Below horizon", c, 128, ink, At.Middle, 13);
            else
            {
                f.Dots(Math.Round(elevation).ToString(CultureInfo.InvariantCulture) + "°", c + 4, 92, 6.4, 2.1, at: At.Middle);
                f.Label("Sun height", c, 172, at: At.Middle);
            }
            if (times is { } t)
            {
                f.Icon("up", 80, 188, 13, WidgetTheme.Dim).ToolTip = "Sunrise";
                f.Label(Hm(t.Rise), 97, 199, WidgetTheme.Text, size: 12);
                f.Icon("down", 146, 188, 13, WidgetTheme.Dim).ToolTip = "Sunset";
                f.Label(Hm(t.Set), 163, 199, WidgetTheme.Text, size: 12);
            }
        }
        else
        {
            var arrow = Enumerable.Range(-4, 9).Select(k => Face.Polar(c, c, k * 4.6, azimuth)).ToList();
            var tip = Face.Polar(c, c, 18.4, azimuth);
            foreach (var side in new[] { -42, 42 })
                for (var k = 1; k <= 3; k++) arrow.Add(Face.Polar(tip.X, tip.Y, 4.6 * k, azimuth + 180 + side));
            f.Field(arrow, 3.4, ink);
        }
        _host.Child = f;
    }

    // Which bearings the sun passes today: from where it rises, through its highest point, to where it sets.
    private static Func<double, bool> Crossed(DateTime utc, WeatherPlace place, (TimeOnly Rise, TimeOnly Set)? times, double elevation)
    {
        if (times is not { } t) return _ => elevation > 0; // the polar day or night
        var date = TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local).Date;
        DateTime Utc(DateTime local) => local - TimeZoneInfo.Local.GetUtcOffset(local);
        var (rise, set) = (Utc(date + t.Rise.ToTimeSpan()), Utc(date + t.Set.ToTimeSpan()));
        if (set < rise) set = set.AddDays(1);
        double Azimuth(DateTime at) => SolarPosition.Position(DateTime.SpecifyKind(at, DateTimeKind.Utc), place.Lat, place.Lon).Azimuth;
        var (a, noon, b) = (Azimuth(rise), Azimuth(rise + (set - rise) / 2), Azimuth(set));
        return d => SunArc.Contains(d, a, noon, b);
    }

    private static string Hm(TimeOnly t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);

    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
        _unsubscribe(OnPlaceChanged);
    }
}
