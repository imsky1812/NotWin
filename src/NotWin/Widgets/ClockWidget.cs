using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using NotWin.Core;
using NotWin.Core.Widgets;
using NotWin.Native;
using NotWin.Notch;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// Clock widget (redesigned 2026-12-22): no card — big dot-matrix HH:MM with a red colon, the date, and a strip of dots
/// that fills as the hour passes, drawn on the wallpaper; dark ink on light wallpapers, light ink on dark ones (the
/// wallpaper under the clock is sampled when the clock moves or the wallpaper changes). Ticks once a minute.
/// </summary>
public sealed class ClockWidget : IDesktopWidget
{
    private static readonly Brush Dark = TileChrome.Frozen(0x14, 0x14, 0x14), Light = TileChrome.Text;
    private static readonly Brush SoftOnDark = TileChrome.Frozen(0xBB, 0xBB, 0xBB), SoftOnLight = TileChrome.Frozen(0x33, 0x33, 0x33);
    private static readonly Brush OffOnDark = TileChrome.FrozenArgb(0x4D, 0xF0, 0xF0, 0xF0), OffOnLight = TileChrome.FrozenArgb(0x4D, 0x10, 0x10, 0x10);
    private readonly Func<DateTime> _now;
    private readonly MinuteTicker _minute;
    private Border? _host;
    private WidgetSize _size;
    private bool _darkInk;
    private RectI _screen, _monitor;

    public ClockWidget(Func<DateTime>? now = null)
    {
        _now = now ?? (() => DateTime.Now);
        _minute = new MinuteTicker(Tick);
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
    }

    public WidgetKind Kind => WidgetKind.Clock;
    public bool Bare => true;

    public FrameworkElement Build(WidgetSize size)
    {
        _size = size;
        _host = new Border();
        Tick();
        return _host;
    }

    public void Placed(RectI screen, RectI monitor)
    {
        _screen = screen;
        _monitor = monitor;
        Sample();
    }

    private void OnPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.Desktop) Application.Current?.Dispatcher.BeginInvoke(Sample);
    }

    private void Sample()
    {
        var lum = WallpaperSampler.MeanLuminance(WallpaperNative.Current(), _screen, _monitor);
        _darkInk = lum is { } l && ClockInk.For(l);
        Draw();
    }

    private void Tick()
    {
        Draw();
        if (!_minute.Running) _minute.Start();
    }

    private void Draw()
    {
        if (_host is null) return;
        var now = _now();
        var (ink, soft) = _darkInk ? (Dark, SoftOnLight) : (Light, SoftOnDark);
        string F(string format) => now.ToString(format, CultureInfo.InvariantCulture);
        var time = F("HH:mm");
        var day = now.Day.ToString(CultureInfo.InvariantCulture);
        var f = Face.Bare(_size);
        switch (_size.W)
        {
            case 4:
                f.Text(F("dddd"), 0, 34, 34, FontWeights.Medium, ink);
                f.Label($"{day} {F("MMM")}", 578, 32, ink, At.End, 17);
                f.Dots(time, 0, 72, 18, 5.2, ink);
                Hour(f, now, 266, 578, 60, 5, ink);
                break;
            case 2:
                f.Label($"{F("ddd")} {day} {F("MMM")}", 0, 17, ink, size: 13);
                f.Dots(time, 0, 32, 8.2, 3.1, ink); // fits its tile after snapping to pixels at every display scale
                Hour(f, now, 126, 282, 40, 3.2, ink);
                break;
            default:
                f.Dots(time, 0, 10, 10, 3.2, ink);
                f.Label(F("ddd"), 352, 22, ink, size: 13);
                f.Text(day, 350, 71, 50, FontWeights.Medium, ink);
                f.Label(F("MMM"), 352, 97, soft, size: 13);
                Hour(f, now, 124, 432, 60, 3.4, ink);
                break;
        }
        _host.Child = f;
    }

    // The hour so far, one dot a minute (or a minute and a half on the narrow clock), the current one red.
    private void Hour(Face f, DateTime now, double y, double width, int count, double dot, Brush ink) =>
        f.Bar(0, y, width, count, Math.Max(1, (int)Math.Round(count * now.Minute / 60.0)), dot, ink, _darkInk ? OffOnLight : OffOnDark, TileChrome.Accent);

    public void Dispose()
    {
        _minute.Stop();
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
    }
}
