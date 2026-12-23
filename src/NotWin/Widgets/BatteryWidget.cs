using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NotWin.Core.Widgets;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// Battery widget (spec §6.5, redesigned 2026-12-22): 1×1 a ring of ticks around the device's icon, no number (user
/// 2026-12-14); 2×1 and 2×2 the level in dots over a field of 100 dots, one a percent, with the time left where Windows
/// knows it; the 2×2 also lists the other devices. With more devices than one, page dots (click one or scroll), pages
/// slide vertically, and a newly connected device is jumped to. Green while charging, red under 20 %; the tooltip shows
/// the exact %. A device that reports no level shows its name and icon only.
/// </summary>
public sealed class BatteryWidget : IDesktopWidget
{
    private readonly IBatterySource _devices;
    private readonly bool _ownsSource;
    private readonly BatteryPages _pages = new();
    private Grid? _host;
    private WidgetSize _size;
    private readonly Func<int?> _minutesLeft;
    private int _shown = -1;

    /// <param name="ownsSource">True: the widget disposes <paramref name="devices"/> with itself (Plan 5b).</param>
    /// <param name="minutesLeft">The laptop battery's time left in minutes, null when unknown.</param>
    public BatteryWidget(IBatterySource devices, bool ownsSource = false, Func<int?>? minutesLeft = null)
    {
        _minutesLeft = minutesLeft ?? BatteryTime.MinutesLeft;
        _devices = devices;
        _ownsSource = ownsSource;
        _devices.Changed += OnChanged;
        _pages.Update(devices.Devices);
    }

    public WidgetKind Kind => WidgetKind.Battery;

    public FrameworkElement Build(WidgetSize size)
    {
        _size = size;
        _shown = -1;
        _host = new Grid { Margin = new Thickness(-17.5), Background = Brushes.Transparent, ClipToBounds = true }; // the whole tile
        _host.MouseWheel += (_, e) => { e.Handled = true; _pages.Scroll(e.Delta < 0 ? 1 : -1); Fill(); };
        Fill();
        return _host;
    }

    private void OnChanged()
    {
        _pages.Update(_devices.Devices);
        Fill();
    }

    private void Fill()
    {
        if (_host is null) return;
        var list = _pages.Devices;
        var direction = _shown < 0 ? 0 : Math.Sign(_pages.Current - _shown);
        _shown = _pages.Current;
        _host.Children.Clear();
        if (list.Count == 0)
        {
            var none = WidgetTheme.Label("No battery");
            none.HorizontalAlignment = HorizontalAlignment.Center;
            none.VerticalAlignment = VerticalAlignment.Center;
            _host.Children.Add(none);
            return;
        }
        var page = Page(list[_pages.Current]);
        _host.Children.Add(page);
        if (direction != 0)
        {
            var shift = new TranslateTransform(0, direction * 60);
            page.RenderTransform = shift;
            shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimationUsingKeyFrames
            {
                KeyFrames = { new SplineDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320)), new KeySpline(0.2, 0.8, 0.2, 1)) },
            });
        }
    }

    private FrameworkElement Page(BatteryDevice d)
    {
        var f = Face.Bare(_size);
        var low = d.Percent is < 20;
        // Charging wins the colour (user 2026-12-12): green even under 20 %, since the level is recovering.
        var accent = d.Charging ? WidgetTheme.GreenText : low ? WidgetTheme.RedText : WidgetTheme.Text;
        var several = _pages.Devices.Count > 1;
        f.Background = Brushes.Transparent; // the tooltip answers anywhere on the tile
        f.ToolTip = d.Percent is { } p ? $"{d.Name} · {p}%" : d.Name;
        if (_size.W == 1)
        {
            var y = several ? 63.0 : 68.0;
            if (d.Percent is { } level) f.Ticks(68, y, 45, 55, 40, MeterMath.Lit(level, 40), 3.2, accent);
            f.Icon(d.Icon, 50, y - 19, 36, accent);
            if (several) Pager(f, 68, 128, At.Middle);
            return f;
        }
        var state = State(d, low);
        var stateInk = d.Charging || low ? accent : null;
        if (_size.H == 1)
        {
            f.Text(d.Name, 264, 35, 15, FontWeights.Medium, at: At.End, max: d.Percent is null ? 200 : 138);
            f.Label(state, 264, 53, stateInk, At.End);
            if (d.Percent is { } level)
            {
                var n = N(level);
                f.Dots(n, 20, 20, 5.4, 1.8, accent);
                f.Label("%", 20 + Face.DotsWidth(n, 5.4, 1.8) + 7, 67, accent, size: 15);
                Hundred(f, 20, 84, 25, 9.95, 5.2, level, accent);
            }
            else f.Icon(d.Icon, 20, 20, 40, accent);
            if (several) Pager(f, 142, 128, At.Middle);
            return f;
        }
        f.Icon(d.Icon, 236, 20, 28, accent);
        f.Label(state, 264, 86, stateInk, At.End);
        if (d.Percent is { } pct)
        {
            f.Dots(N(pct) + "%", 20, 22, 7.4, 2.4, accent, max: 172);
            Hundred(f, 20, 110, 20, 12.45, 7.4, pct, accent);
        }
        else f.Label("No level reported", 20, 140, size: 12);
        f.Text(d.Name, 20, 201, 17, FontWeights.Medium, max: several ? 150 : 244);
        if (!several) return f;
        Pager(f, 264, 196, At.End);
        // The other devices: icon and level; a click shows that one.
        var x = 20.0;
        foreach (var (other, index) in _pages.Devices.Select((o, k) => (o, k)).Where(o => o.k != _pages.Current).Take(3))
        {
            var ink = other.Charging ? WidgetTheme.GreenText : other.Percent is < 20 ? WidgetTheme.RedText : WidgetTheme.Text;
            f.Circle(x + 17, 243, 17, WidgetTheme.Hover);
            f.Icon(other.Icon, x + 8.5, 234.5, 17, ink);
            f.Text(other.Percent is { } v ? N(v) : "–", x + 42, 247.5, 14, null, ink, font: TileChrome.Mono);
            f.Hit(x, 226, 78, 34, () => { _pages.Go(index); Fill(); }).ToolTip = other.Percent is { } o ? $"{other.Name} · {o}%" : other.Name;
            x += 86;
        }
        return f;
    }

    private string State(BatteryDevice d, bool low)
    {
        if (d.Charging) return "CHARGING";
        if (d.IsLaptop && _minutesLeft() is { } minutes) return ScreenTimeLog.Format(minutes) + " LEFT";
        return low ? "CHARGE SOON" : d.IsLaptop ? "ON BATTERY" : "CONNECTED";
    }

    private static string N(int v) => v.ToString(CultureInfo.InvariantCulture);

    // One dot a percent, filled column by column from the bottom left.
    private static void Hundred(Face f, double x, double y, int columns, double pitch, double dot, int percent, Brush on)
    {
        var rows = 100 / columns;
        (double, double) At(int i) => (x + i / rows * pitch + dot / 2, y + (rows - 1 - i % rows) * pitch + dot / 2);
        percent = Math.Clamp(percent, 0, 100);
        f.Field(Enumerable.Range(percent, 100 - percent).Select(At), dot, WidgetTheme.Unlit);
        f.Field(Enumerable.Range(0, percent).Select(At), dot, on);
    }

    // A dot per device, the shown one lit; a click goes there.
    private void Pager(Face f, double x, double y, At at)
    {
        var count = _pages.Devices.Count;
        var left = at == At.End ? x - (count - 1) * 11 - 3 : x - (count - 1) * 5.5;
        for (var i = 0; i < count; i++)
        {
            var index = i;
            f.Dot(left + i * 11, y, 6, i == _pages.Current ? WidgetTheme.Text : WidgetTheme.Unlit);
            f.Hit(left + i * 11 - 5.5, y - 7, 11, 14, () => { _pages.Go(index); Fill(); }).ToolTip = _pages.Devices[index].Name;
        }
    }

    public void Dispose()
    {
        _devices.Changed -= OnChanged;
        if (_ownsSource && _devices is IDisposable owned) owned.Dispose();
    }
}
