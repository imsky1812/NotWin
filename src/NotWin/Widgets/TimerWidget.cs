using System.Windows.Media;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NotWin.Core.Widgets;
using NotWin.Notch;
using NotWin.Notch.Dashboard;
using NotWin.Timing;

namespace NotWin.Widgets;

/// <summary>
/// Timer widget (redesigned 2026-12-22): the same <see cref="TimerService"/> as the notch (spec §6.6). A track of dots
/// around the tile empties as the time runs, its end red. 1×1 the minutes left (seconds in the last minute); 2×1 and 2×2
/// dot mm:ss and a start / pause button. A click anywhere starts or pauses; everything flashes red at zero.
/// </summary>
public sealed class TimerWidget : IDesktopWidget
{
    private readonly TimerService _timer;
    private WidgetSize _size;
    private Border? _host;
    private DotTrackView? _track;
    private DotMatrix? _dots;
    private TextBlock? _unit;
    private PlayMark? _mark;

    public TimerWidget(TimerService timer)
    {
        _timer = timer;
        _timer.Changed += Update;
    }

    public WidgetKind Kind => WidgetKind.Timer;

    public FrameworkElement Build(WidgetSize size)
    {
        _size = size;
        _host = new Border { Background = Brushes.Transparent, Cursor = Cursors.Hand };
        _host.MouseLeftButtonUp += (_, e) => { e.Handled = true; _timer.Toggle(); };
        Draw();
        Update();
        return _host;
    }

    private void Draw()
    {
        var f = Face.Card(_size).Clickable();
        var text = Digits();
        (_unit, _mark) = (null, null);
        if (_size.W == 1)
        {
            _track = f.Track(13, 13, 110, 110, 17, 60, 3.2);
            _dots = f.Dots(text, 68, 38, 5, 1.7, at: At.Middle, max: 78);
            _unit = f.Label("", 68, 104, at: At.Middle);
        }
        else if (_size.H == 1)
        {
            _track = f.Track(13, 13, 258, 110, 17, 80, 3.4);
            f.Label("Timer", 34, 46);
            _dots = f.Dots(text, 34, 58, 4.4, 1.5, max: 156);
            _mark = f.Play(228, 68, 24, _timer.Running);
        }
        else
        {
            _track = f.Track(18, 18, 248, 248, 24, 100, 4.4);
            f.Label("Timer", 142, 82, at: At.Middle);
            _dots = f.Dots(text, 142, 104, 6, 2, at: At.Middle, max: 210);
            _mark = f.Play(142, 204, 23, _timer.Running);
        }
        _host!.Child = f;
    }

    private string Digits()
    {
        if (_size.W > 1) return _timer.Text;
        var left = _timer.Remaining;
        return ((int)(left.TotalMinutes >= 1 ? left.TotalMinutes : Math.Ceiling(left.TotalSeconds))).ToString(CultureInfo.InvariantCulture);
    }

    private void Update()
    {
        if (_host is null) return;
        var text = Digits();
        if (_dots!.Text?.Length != text.Length) Draw(); // longer or shorter digits are fitted again
        var flash = _timer.FlashOn ? TileChrome.Accent : null;
        _track!.Show((int)Math.Ceiling(_timer.Fraction * _track.Count - 1e-6), flash);
        _dots.Text = text;
        _dots.Fill = flash ?? WidgetTheme.Text;
        if (_unit is not null) _unit.Text = _timer.Remaining.TotalMinutes >= 1 ? "MIN" : "SEC";
        if (_mark is not null) _mark.Playing = _timer.Running;
    }

    public void Dispose() => _timer.Changed -= Update;
}
