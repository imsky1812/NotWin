using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core.Widgets;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// Analogue clock (Plan 13, redesigned 2026-12-22; 1×1 / 2×2 circle), no numerals: long marks at 12 / 3 / 6 / 9, chunky
/// round hands, a thin red seconds hand; the 2×2 adds a dot for every minute and a date window. The light face is a light
/// card with ink, the dark face the theme's card. Ticks once a second; stops while paused.
/// </summary>
public sealed class AnalogClockWidget : IDesktopWidget
{
    private readonly Func<DateTime> _now;
    private readonly DispatcherTimer _second = new();
    private Hands? _hands;
    private TextBlock? _date;
    private bool _light = true, _paused, _disposed;

    public AnalogClockWidget(Func<DateTime> now)
    {
        _now = now;
        _second.Tick += (_, _) => { Redraw(); ScheduleSecond(); };
    }

    public WidgetKind Kind => WidgetKind.AnalogClock;
    public Surface Surface => _light ? Surface.Light : Surface.Dark;

    internal bool Ticking => _second.IsEnabled;

    public void Configure(WidgetConfig? config) => _light = WidgetChoices.Normalize(WidgetKind.AnalogClock, config?.Choice) != "dark";

    public FrameworkElement Build(WidgetSize size)
    {
        var f = Face.Round(size, Surface);
        var r = size.PxW / 2.0;
        var big = size.W > 1;
        Brush ink = WidgetCard.Ink(Surface), dim = WidgetCard.Dim(Surface);
        if (big) f.Field(Enumerable.Range(0, 60).Where(i => i % 5 != 0).Select(i => Face.Polar(r, r, r * 0.87, i * 6)), 2.6, dim);
        else f.Field(Enumerable.Range(0, 12).Where(i => i % 3 != 0).Select(i => Face.Polar(r, r, r * 0.84, i * 30)), 2.6, dim);
        for (var i = 0; i < 12; i++)
        {
            var major = i % 3 == 0;
            if (!big && !major) continue;
            var (a, b) = (Face.Polar(r, r, r * 0.9, i * 30), Face.Polar(r, r, r * (major ? 0.74 : 0.82), i * 30));
            f.Line(a.X, a.Y, b.X, b.Y, ink, r * (major ? 0.042 : 0.024));
        }
        _date = null;
        if (big)
        {
            f.Box(r + 46, r - 12, 36, 24, 12, _light ? DateOnLight : WidgetTheme.Unlit);
            _date = f.Text("", r + 64, r + 5, 14, FontWeights.Medium, ink, At.Middle, font: TileChrome.Mono);
        }
        _hands = f.Put(new Hands(r, ink), 0, 0);
        Redraw();
        Restart();
        return f;
    }

    private static readonly Brush DateOnLight = TileChrome.FrozenArgb(0x1F, 0x10, 0x10, 0x10);

    public void SetPaused(bool paused)
    {
        _paused = paused;
        Restart();
    }

    private void Restart()
    {
        _second.Stop();
        if (_paused || _disposed || _hands is null) return;
        Redraw();
        ScheduleSecond();
    }

    private void ScheduleSecond()
    {
        _second.Stop();
        _second.Interval = TimeSpan.FromMilliseconds(1000 - DateTime.Now.Millisecond + 20);
        _second.Start();
    }

    private void Redraw()
    {
        var now = _now();
        if (_hands is not null) _hands.Time = TimeOnly.FromDateTime(now);
        if (_date is not null) _date.Text = now.Day.ToString(CultureInfo.InvariantCulture);
    }

    public void Dispose()
    {
        _disposed = true;
        _second.Stop();
    }

    /// <summary>The three hands over the dial: the only part drawn again each second.</summary>
    private sealed class Hands : FrameworkElement
    {
        private readonly double _r;
        private readonly Brush _ink;
        private TimeOnly _time;

        public Hands(double r, Brush ink)
        {
            _r = r;
            _ink = ink;
            Width = Height = 2 * r;
        }

        public TimeOnly Time
        {
            set
            {
                if (_time == value) return;
                _time = value;
                InvalidateVisual();
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            var (h, m, s) = ClockHands.Angles(_time);
            Hand(dc, h, _r * 0.48, _r * 0.095, _ink);
            Hand(dc, m, _r * 0.7, _r * 0.07, _ink);
            Hand(dc, s, _r * 0.78, Math.Max(1.6, _r * 0.016), TileChrome.Accent);
            dc.DrawEllipse(TileChrome.Accent, null, new Point(_r, _r), _r * 0.055, _r * 0.055);
        }

        private void Hand(DrawingContext dc, double angle, double length, double width, Brush brush)
        {
            var (tail, tip) = (Face.Polar(_r, _r, -length * 0.16, angle), Face.Polar(_r, _r, length, angle));
            dc.DrawLine(new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(tail.X, tail.Y), new Point(tip.X, tip.Y));
        }
    }
}
