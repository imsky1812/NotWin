using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using NotWin.Core.Forecast;
using NotWin.Core.Widgets;
using NotWin.Forecast;
using NotWin.Notch;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// Weather widget (spec §6.5, redesigned 2026-12-22), from the same <see cref="WeatherService"/> as the notch tile: the
/// condition and the temperature in dots; the 2×1 and 2×2 add five days as columns of dots on one shared scale, lit
/// between each day's low and high, with now in red. No city: a hint to set one in Settings. Offline (over an hour old):
/// dimmed with "UPDATED HH:MM".
/// </summary>
public sealed class WeatherWidget : IDesktopWidget
{
    private readonly WeatherService _weather;
    private Border? _host;
    private WidgetSize _size;

    public WeatherWidget(WeatherService weather)
    {
        _weather = weather;
        _weather.Changed += Fill;
    }

    public WidgetKind Kind => WidgetKind.Weather;

    public FrameworkElement Build(WidgetSize size)
    {
        _size = size;
        _host = new Border();
        Fill();
        return _host;
    }

    private static string Deg(int t) => t.ToString(CultureInfo.InvariantCulture) + "°";

    internal static string Condition(WeatherKind k) => k switch
    {
        WeatherKind.Clear => "Clear",
        WeatherKind.PartlyCloudy => "Partly cloudy",
        WeatherKind.Cloudy => "Overcast",
        WeatherKind.Fog => "Fog",
        WeatherKind.Drizzle => "Drizzle",
        WeatherKind.Rain => "Rain",
        WeatherKind.Snow => "Snow",
        _ => "Storm",
    };

    private void Fill()
    {
        if (_host is null) return;
        var place = _weather.Place;
        var r = _weather.Current;
        if (place is null || r is null)
        {
            var hint = WidgetTheme.Label(place is null ? "Set a city in Settings" : "No data yet");
            hint.HorizontalAlignment = HorizontalAlignment.Center;
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.TextWrapping = TextWrapping.Wrap;
            hint.TextAlignment = TextAlignment.Center;
            _host.Child = hint;
            return;
        }
        var stale = WeatherRules.IsStale(r, DateTimeOffset.Now);
        var glyph = WeatherRules.Glyph(r.Kind, r.IsDay).ToString();
        FrameworkElement content = _size switch
        {
            { W: 1 } => One(r, glyph),
            { H: 2 } => Big(place, r, glyph, stale),
            _ => Wide(r, glyph, stale),
        };
        content.Opacity = stale ? 0.5 : 1;
        _host.Child = content;
    }

    private static string Updated(WeatherReport r) => "Updated " + r.FetchedAt.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);

    private const int Rows = 8;

    // 1×1: just the condition and the temperature (user 2026-12-12: the high / low and city made it feel cramped).
    private static FrameworkElement One(WeatherReport r, string glyph)
    {
        var f = Face.Card(new WidgetSize(1, 1));
        f.Dots(glyph, 68, 20, 4.4, 1.5, at: At.Middle);
        f.Dots(Deg(r.Temp), 68, 76, 5, 1.7, max: 102, at: At.Middle);
        return f;
    }

    private static FrameworkElement Wide(WeatherReport r, string glyph, bool stale)
    {
        var f = Face.Card(new WidgetSize(2, 1));
        f.Dots(glyph, 20, stale ? 16 : 22, 4, 1.5);
        f.Dots(Deg(r.Temp), 20, stale ? 62 : 74, 4.8, 1.7, max: 104);
        if (stale) f.Label(Updated(r), 20, 123, size: 10);
        var days = r.Days.Take(5).ToList();
        for (var i = 0; i < days.Count; i++)
        {
            var x = 148 + i * 28;
            var ink = i == 0 ? WidgetTheme.Text : WidgetTheme.Dim;
            f.Label(days[i].Date.ToString("ddd", CultureInfo.InvariantCulture)[..1], x, 32, ink, At.Middle);
            Range(f, r, days, i, x, 47, 6.4);
            f.Label(N(days[i].High), x, 115, ink, At.Middle);
        }
        return f;
    }

    private static FrameworkElement Big(WeatherPlace p, WeatherReport r, string glyph, bool stale)
    {
        var f = Face.Card(new WidgetSize(2, 2));
        f.Text(p.Name, 20, 37, 17, FontWeights.Medium, max: 130);
        f.Label(stale ? Updated(r) : Condition(r.Kind), 264, 36, null, At.End, 12);
        f.Dots(Deg(r.Temp), 20, 60, 8.4, 2.6, max: 172);
        f.Dots(glyph, 264, 76, 5, 1.8, at: At.End);
        var days = r.Days.Take(5).ToList();
        for (var i = 0; i < days.Count; i++)
        {
            var x = 40 + i * 51;
            f.Label(days[i].Date.ToString("ddd", CultureInfo.InvariantCulture), x, 174, i == 0 ? WidgetTheme.Text : null, At.Middle);
            f.Dots(WeatherRules.Glyph(days[i].Kind, true).ToString(), x, 183, 2.4, 0.9, at: At.Middle);
            Range(f, r, days, i, x - 12, 217, 5.6);
            f.Label(N(days[i].High), x + 9, 228, WidgetTheme.Text, At.Middle);
            f.Label(N(days[i].Low), x + 9, 256, null, At.Middle);
        }
        return f;
    }

    private static string N(int v) => v.ToString(CultureInfo.InvariantCulture);

    // One day's column: lit from its high down to its low on the scale all five days share; today's has now in red.
    internal static void Range(Face f, WeatherReport r, List<WeatherDay> days, int i, double x, double y, double pitch, double dot = 4)
    {
        var (first, last) = WeatherScale.Rows([.. days.Select(d => (d.High, d.Low))], Rows)[i];
        (double, double) At(int k) => (x, y + k * pitch);
        f.Field(Enumerable.Range(0, Rows).Where(k => k < first || k > last).Select(At), dot, f.Inks.Unlit);
        f.Field(Enumerable.Range(first, last - first + 1).Select(At), dot, f.Inks.Text);
        if (i == 0) f.Field([At(WeatherScale.Row(r.Temp, days.Max(d => d.High), days.Min(d => d.Low), Rows))], dot * 1.75, TileChrome.Accent);
    }

    public void Dispose() => _weather.Changed -= Fill;
}
