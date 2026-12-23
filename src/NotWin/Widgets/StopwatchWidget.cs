using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core.Widgets;
using NotWin.Notch;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// Stopwatch (Plan 13, 1×1 circle / 2×1 pill): 60 dots around the edge lit for the seconds of the current minute
/// (redesigned 2026-12-22), the newest red, and the time in dots ("MM:SS", "H:MM" past an hour). A click starts / pauses; a double-click while paused resets. In memory
/// only. Redraws on each whole elapsed second, only while running and not paused.
/// </summary>
public sealed class StopwatchWidget : IDesktopWidget
{
    private readonly StopwatchModel _model;
    private readonly DispatcherTimer _timer = new();
    private DotRingView? _ring;
    private DotTrackView? _track;
    private DotMatrix? _time;
    private TextBlock? _state, _hint;
    private PlayMark? _mark;
    private bool _paused, _wasRunning;

    public StopwatchWidget(Func<TimeSpan> clock)
    {
        _model = new StopwatchModel(clock);
        _timer.Tick += (_, _) => { Update(); Schedule(); };
    }

    public WidgetKind Kind => WidgetKind.Stopwatch;

    internal bool Running => _model.Running;
    internal TimeSpan Elapsed => _model.Elapsed;
    internal bool Ticking => _timer.IsEnabled;

    public FrameworkElement Build(WidgetSize size)
    {
        (_ring, _track, _state, _hint) = (null, null, null, null);
        var f = Face.Round(size).Clickable();
        if (size.W == 1)
        {
            _ring = f.Ring(68, 68, 57, 60, 3, 0, head: TileChrome.Accent);
            _time = f.Dots("", 68, 58, 2.7, 1.1, at: At.Middle);
            _mark = f.Play(68, 102, 11, _model.Running, Brushes.Transparent, WidgetTheme.Dim);
        }
        else
        {
            _track = f.Track(11, 11, 262, 114, 57, 60, 3.4);
            _state = f.Label("", 40, 46);
            _time = f.Dots("", 40, 57, 4.2, 1.5);
            _hint = f.Label("", 40, 111, size: 10);
            _mark = f.Play(224, 68, 24, _model.Running);
        }
        f.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (e.ClickCount == 2) DoubleClick();
            else Click();
        };
        Update();
        Restart();
        return f;
    }

    /// <summary>Start / pause.</summary>
    internal void Click()
    {
        _wasRunning = _model.Running;
        if (_model.Running) _model.Pause();
        else _model.Start();
        Update();
        Restart();
    }

    /// <summary>The second click of a double-click: on a stopwatch that was paused it undoes the start and resets.</summary>
    internal void DoubleClick()
    {
        if (!_wasRunning)
        {
            _model.Pause();
            _model.Reset();
        }
        Update();
        Restart();
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        if (!paused) Update();
        Restart();
    }

    private void Restart()
    {
        _timer.Stop();
        if (_model.Running && !_paused) Schedule();
    }

    private void Schedule()
    {
        _timer.Stop();
        _timer.Interval = _model.UntilNextSecond + TimeSpan.FromMilliseconds(10);
        _timer.Start();
    }

    private void Update()
    {
        var e = _model.Elapsed;
        var seconds = (int)e.TotalSeconds % 60;
        if (_ring is not null) _ring.Lit = seconds;
        _track?.Show(seconds);
        if (_time is not null) _time.Text = StopwatchModel.Format(e);
        if (_state is not null) _state.Text = _model.Running ? "RUNNING" : e == TimeSpan.Zero ? "TAP TO START" : "PAUSED";
        if (_hint is not null) _hint.Text = _model.Running || e == TimeSpan.Zero ? "" : "DOUBLE-CLICK RESETS";
        if (_mark is not null) _mark.Playing = _model.Running;
    }

    public void Dispose() => _timer.Stop();
}
