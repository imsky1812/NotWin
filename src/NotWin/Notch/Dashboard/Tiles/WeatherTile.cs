using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NotWin.Core.Forecast;
using NotWin.Core.Notch;
using NotWin.Forecast;
using NotWin.Widgets;

namespace NotWin.Notch.Dashboard.Tiles;

/// <summary>
/// Weather tile (redesigned 2026-12-23 like the desktop <see cref="WeatherWidget"/>): the condition and the temperature in
/// dots; 2×1 and 2×2 add five days as columns of dots on one shared scale, now in red; the 2×2 also the city and the
/// condition in words. No city yet: "SET A CITY" (click opens Settings). A report older than an hour (offline) is dimmed
/// and says "UPDATED HH:MM".
/// </summary>
public sealed class WeatherTile : ITileView
{
    private readonly WeatherService _weather;
    private readonly Action _openSettings;
    private TileSize _size;
    private Border? _tile;

    public WeatherTile(WeatherService weather, Action openSettings)
    {
        _weather = weather;
        _openSettings = openSettings;
        _weather.Changed += Fill;
    }

    public TileKind Kind => TileKind.Weather;

    public FrameworkElement Build(TileSize size)
    {
        _size = size;
        _tile = DashChrome.Card(Draw());
        return _tile;
    }

    private void Fill()
    {
        if (_tile is not null) _tile.Child = Draw();
    }

    private Face Draw()
    {
        var f = Face.Tile(_size);
        var place = _weather.Place;
        var r = _weather.Current;
        if (place is null || r is null)
        {
            f.Label(place is null ? "Set a city" : "No data yet", f.Width / 2, f.Height / 2 + 3.5, at: At.Middle, size: 10);
            if (place is null) f.Hit(0, 0, f.Width, f.Height, _openSettings).ToolTip = "Set a city";
            return f;
        }
        var stale = WeatherRules.IsStale(r, DateTimeOffset.Now);
        var glyph = WeatherRules.Glyph(r.Kind, r.IsDay).ToString();
        var temp = r.Temp.ToString(CultureInfo.InvariantCulture) + "°";
        var updated = "Updated " + r.FetchedAt.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
        var days = r.Days.Take(5).ToList();
        switch (_size)
        {
            case TileSize.One:
                f.Dots(glyph, 42, 13, 2.7, 0.9, at: At.Middle);
                f.Dots(temp, 42, 46, 3, 1, at: At.Middle, max: 60);
                break;
            case TileSize.Wide:
                f.Dots(glyph, 14, stale ? 10 : 14, 2.5, 0.9);
                f.Dots(temp, 14, stale ? 37 : 46, 2.8, 1, max: 60);
                if (stale) f.Label(updated, 14, 76, size: 8.5);
                for (var i = 0; i < days.Count; i++)
                {
                    var x = 95 + i * 17;
                    var ink = i == 0 ? DashChrome.Text : DashChrome.Dim;
                    f.Label(Day(days[i])[..1], x, 21, ink, At.Middle, 9);
                    WeatherWidget.Range(f, r, days, i, x, 30, 4, 2.6);
                    f.Label(N(days[i].High), x, 73, ink, At.Middle, days.Exists(d => d.High <= -10) ? 7.5 : 9); // "-10" beside "-11"
                }
                break;
            default:
                f.Text(place.Name, 14, 28, 13.5, FontWeights.Medium, max: 72);
                f.Label(stale ? updated : WeatherWidget.Condition(r.Kind), 164, 27, null, At.End, 9);
                f.Dots(temp, 14, 42, 4.8, 1.5, max: 90);
                f.Dots(glyph, 164, 50, 2.9, 1, at: At.End);
                for (var i = 0; i < days.Count; i++)
                {
                    var x = 25 + i * 32;
                    f.Label(Day(days[i]), x, 107, i == 0 ? DashChrome.Text : null, At.Middle, 9);
                    WeatherWidget.Range(f, r, days, i, x - 8, 118, 5.6, 2.9);
                    f.Label(N(days[i].High), x + Off(days[i].High), 126, DashChrome.Text, At.Middle, days[i].High <= -10 ? 8.5 : 9.5);
                    f.Label(N(days[i].Low), x + Off(days[i].Low), 160, null, At.Middle, days[i].Low <= -10 ? 8.5 : 9.5);
                }
                break;
        }
        f.Opacity = stale ? 0.5 : 1;
        return f;
    }

    private static string Day(WeatherDay d) => d.Date.ToString("ddd", CultureInfo.InvariantCulture);
    private static double Off(int v) => v <= -10 ? 6.5 : 5; // three characters start clear of the dots
    private static string N(int v) => v.ToString(CultureInfo.InvariantCulture);

    public void Opened() => Fill();
    public void Closed() { }
    public void Dispose() => _weather.Changed -= Fill;
}
