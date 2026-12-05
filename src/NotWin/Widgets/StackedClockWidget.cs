using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using NotWin.Core.Widgets;
using NotWin.Notch;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>Stacked clock (Plan 13, 1×2 tall pill / 1×1 circle): hours above minutes in large dots. Ticks once a minute.</summary>
public sealed class StackedClockWidget : IDesktopWidget
{
    private readonly Func<DateTime> _now;
    private readonly MinuteTicker _minute;
    private DotMatrix? _hours, _minutes;
    private FrameworkElement? _colon;
    private bool _paused;

    public StackedClockWidget(Func<DateTime> now)
    {
        _now = now;
        _minute = new MinuteTicker(Tick);
    }

    public WidgetKind Kind => WidgetKind.StackedClock;

    public FrameworkElement Build(WidgetSize size)
    {
        var (dot, gap, space) = size.H == 2 ? (6.5, 2.3, 18.0) : (3.6, 1.3, 8.0);
        _hours = new DotMatrix { Dot = dot, Gap = gap, Fill = WidgetTheme.Text, HorizontalAlignment = HorizontalAlignment.Center };
        _minutes = new DotMatrix { Dot = dot, Gap = gap, Fill = WidgetTheme.Text, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, space / 2, 0, 0) };
        _colon = Colon(dot, space);
        Tick();
        if (!_paused) { _minute.Start(); StartBlink(); }
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _hours, _colon, _minutes } };
    }

    // Two stacked red dots between hours and minutes — the digital-clock colon, in Nothing red; it blinks once a second.
    private static FrameworkElement Colon(double dot, double space)
    {
        var d = dot * 1.15;
        Ellipse Pip(double left) => new()
        {
            Width = d, Height = d, Fill = TileChrome.Red, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(left, 0, 0, 0),
        };
        // Two dots side by side (user 2026-12-05: rotated 90° from the earlier vertical colon).
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, space / 2, 0, 0),
            Children = { Pip(0), Pip(d * 1.6) },
        };
    }

    // A hard 1 Hz blink on the render thread (discrete frames = on/off, no fade), so it never touches the UI thread.
    private void StartBlink()
    {
        if (_colon is null) return;
        var blink = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = new Duration(TimeSpan.FromSeconds(1)) };
        blink.KeyFrames.Add(new DiscreteDoubleKeyFrame(1.0, KeyTime.FromPercent(0)));
        blink.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.0, KeyTime.FromPercent(0.5)));
        _colon.BeginAnimation(UIElement.OpacityProperty, blink);
    }

    private void StopBlink() => _colon?.BeginAnimation(UIElement.OpacityProperty, null);

    public void SetPaused(bool paused)
    {
        _paused = paused;
        if (paused) { _minute.Stop(); StopBlink(); }
        else
        {
            Tick();
            _minute.Start();
            StartBlink();
        }
    }

    private void Tick()
    {
        var now = _now();
        if (_hours is not null) _hours.Text = now.ToString("HH", CultureInfo.InvariantCulture);
        if (_minutes is not null) _minutes.Text = now.ToString("mm", CultureInfo.InvariantCulture);
    }

    public void Dispose() => _minute.Dispose();
}
