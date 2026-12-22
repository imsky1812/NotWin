using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NotWin.Core.Widgets;
using NotWin.Notch;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// System meters (Plan 13, redesigned 2026-12-22; 2×1 / 2×2). 2×1: CPU, RAM and network as three columns, the number in
/// dots over a bar. 2×2: CPU large over its last minute as a dot history, then RAM, DOWN and UP. A value turns red above
/// 90%, nothing else is red. Samples every 2 s, only while on the desktop and not paused. Adapter names are never shown.
/// </summary>
public sealed class SystemMetersWidget : IDesktopWidget
{
    private readonly MeterSampler _sampler;
    private (int Cpu, int Ram, double Down, double Up) _last;
    private Border? _host;
    private WidgetSize _size;
    private bool _paused, _disposed;

    public SystemMetersWidget(Func<MeterSampler> makeSampler)
    {
        _sampler = makeSampler();
        _sampler.Sampled += (cpu, ram, down, up) =>
        {
            _last = (cpu, ram, down, up);
            Fill();
        };
    }

    public WidgetKind Kind => WidgetKind.SystemMeters;

    internal bool Sampling => _sampler.Running;

    internal void SampleNow() => _sampler.Sample();

    public FrameworkElement Build(WidgetSize size)
    {
        _size = size;
        _host = new Border();
        Fill();
        if (!_paused && !_disposed) _sampler.Start();
        return _host;
    }

    private void Fill()
    {
        if (_host is null) return;
        var (cpu, ram, down, up) = _last;
        var f = Face.Card(_size);
        if (_size.H == 1)
        {
            Column(f, 20, "CPU", N(cpu), cpu, MeterMath.Hot(cpu));
            Column(f, 107, "RAM", N(ram), ram, MeterMath.Hot(ram));
            var rate = MeterMath.FormatRate(down + up).Split(' ');
            Column(f, 193, "NET", rate[0], RatePercent(down + up), false, percentSign: false);
            f.Label(rate[1], 264, 33, null, At.End, 10.5);
        }
        else
        {
            var ink = MeterMath.Hot(cpu) ? WidgetTheme.RedText : WidgetTheme.Text;
            f.Dots(Percent(cpu), 20, 22, 5.2, 1.7, ink);
            f.Label("CPU", 264, 34, WidgetTheme.Text, At.End, 12);
            f.Label("Last min", 264, 52, null, At.End);
            const double dot = 5.4, gap = 3.2;
            f.Put(new DotChartView
            {
                ColumnCount = MeterSampler.HistoryLength, Rows = 8, Dot = dot, Gap = gap, ColumnGap = (244 - dot) / (MeterSampler.HistoryLength - 1) - dot,
                On = MeterMath.Hot(cpu) ? TileChrome.Red : WidgetTheme.Text, Off = WidgetTheme.Unlit,
                Columns = [.. _sampler.CpuHistory.Select(v => MeterMath.Lit(v, 8))],
            }, 20, 109);
            Small(f, 20, "RAM", Percent(ram), ram, MeterMath.Hot(ram));
            Small(f, 106, "DOWN", Short(down), RatePercent(down), false);
            Small(f, 192, "UP", Short(up), RatePercent(up), false);
        }
        _host.Child = f;
    }

    // 2×1: the name, the number in dots, its bar.
    private static void Column(Face f, double x, string name, string value, int percent, bool hot, bool percentSign = true)
    {
        var ink = hot ? WidgetTheme.RedText : WidgetTheme.Text;
        f.Label(name, x, 33);
        var room = percentSign ? 60.0 : 71;
        var number = f.Dots(value, x, 50, 3.2, 1.1, ink, max: room);
        if (percentSign)
        {
            var sign = f.Label("%", x + Math.Min(room, Face.DotsWidth(value, 3.2, 1.1)) + 5, 79, ink);
            // The dots snap to whole pixels, so on a 100% display "100" is wider than asked: follow its real width.
            number.SizeChanged += (_, e) => Canvas.SetLeft(sign, x + e.NewSize.Width + 5);
        }
        Meter(f, x, 106, 8, percent, 5.8, 3.6, hot);
    }

    private static void Small(Face f, double x, string name, string value, int percent, bool hot)
    {
        f.Label(name, x, 212);
        f.Text(value, x, 235, 17, null, hot ? WidgetTheme.RedText : null, font: TileChrome.Mono);
        Meter(f, x, 254, 7, percent, 5.4, 4.8, hot);
    }

    private static void Meter(Face f, double x, double y, int count, int percent, double dot, double gap, bool hot)
    {
        var on = hot ? TileChrome.Red : WidgetTheme.Text;
        f.Put(new DotBar { Count = count, Dot = dot, Gap = gap, On = on, Accent = on, Off = WidgetTheme.Unlit, Lit = MeterMath.Lit(percent, count) }, x, y - dot / 2);
    }

    // "332K", "1.2M".
    private static string Short(double bytesPerSec)
    {
        var parts = MeterMath.FormatRate(bytesPerSec).Split(' ');
        return parts[0] + parts[1][0];
    }

    private static string N(int v) => v.ToString(CultureInfo.InvariantCulture);

    private static string Percent(int v) => v.ToString(CultureInfo.InvariantCulture) + "%";

    // Network bars on a log scale: 1 KB/s lights the first dot, 100 MB/s the whole bar.
    private static int RatePercent(double bytesPerSec) =>
        bytesPerSec < 1024 ? 0 : (int)Math.Clamp(Math.Log10(bytesPerSec / 1024) / 5 * 100, 1, 100);

    public void SetPaused(bool paused)
    {
        _paused = paused;
        if (paused) _sampler.Stop();
        else if (!_disposed) _sampler.Start();
    }

    public void Dispose()
    {
        _disposed = true;
        _sampler.Dispose();
    }
}
