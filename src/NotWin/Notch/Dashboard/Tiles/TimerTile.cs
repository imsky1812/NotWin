using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NotWin.Core.Notch;
using NotWin.Timing;
using NotWin.Widgets;

namespace NotWin.Notch.Dashboard.Tiles;

/// <summary>
/// Timer tile (redesigned 2026-12-23 like the desktop <see cref="TimerWidget"/>): a track of dots around the edge empties
/// as the time runs, its end red. 1×1 the minutes left (seconds in the last minute), a click starts or pauses; 2×1 dot
/// mm:ss and play / pause; 2×2 adds − and +. Everything flashes red at zero. Updates only while the notch is open.
/// </summary>
public sealed class TimerTile : ITileView
{
    private readonly TimerService _timer;
    private TileSize _size;
    private Border? _card;
    private DotTrackView? _track;
    private DotMatrix? _dots;
    private TextBlock? _unit;
    private PlayMark? _mark;
    private bool _open;

    public TimerTile(TimerService timer)
    {
        _timer = timer;
        _timer.Changed += OnChanged;
    }

    public TileKind Kind => TileKind.Timer;

    public FrameworkElement Build(TileSize size)
    {
        _size = size;
        _card = DashChrome.Card(Draw());
        if (size == TileSize.One)
        {
            _card.Cursor = Cursors.Hand;
            _card.MouseLeftButtonUp += (_, e) => { e.Handled = true; _timer.Toggle(); };
        }
        Update();
        return _card;
    }

    private Face Draw()
    {
        var f = Face.Tile(_size);
        var text = Digits();
        (_unit, _mark) = (null, null);
        switch (_size)
        {
            case TileSize.One:
                _track = f.Track(8, 8, 68, 68, 14, 44, 2.2);
                _dots = f.Dots(text, 42, 23, 3.2, 1.1, at: At.Middle, max: 48);
                _unit = f.Label("", 42, 66, at: At.Middle, size: 9);
                break;
            case TileSize.Wide:
                _track = f.Track(8, 8, 162, 68, 14, 64, 2.3);
                f.Label("Timer", 22, 29, size: 10);
                _dots = f.Dots(text, 22, 40, 2.8, 1, max: 102);
                Play(f, 146, 42, 15);
                break;
            default:
                _track = f.Track(10, 10, 158, 158, 16, 76, 2.9);
                f.Label("Timer", 89, 44, at: At.Middle, size: 10);
                _dots = f.Dots(text, 89, 57, 3.8, 1.3, at: At.Middle, max: 134);
                f.Put(Step("−", _timer.Minus), 46 - 14, 127 - 14);
                f.Put(Step("+", _timer.Plus), 132 - 14, 127 - 14);
                Play(f, 89, 127, 17);
                break;
        }
        return f;
    }

    private void Play(Face f, double cx, double cy, double r)
    {
        _mark = f.Play(cx, cy, r, _timer.Running);
        _mark.Cursor = Cursors.Hand;
        _mark.MouseLeftButtonUp += (_, e) => { e.Handled = true; _timer.Toggle(); };
    }

    // The minus and plus as round chips (user 2026-11-27: polish; they were bare glyphs).
    private static Border Step(string glyph, Action act)
    {
        var chip = new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = DashChrome.Disc, Cursor = Cursors.Hand,
            Child = new TextBlock
            {
                Text = glyph, FontFamily = DashChrome.Font, FontSize = 16, Foreground = DashChrome.Text,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -2, 0, 0),
            },
        };
        System.Windows.Automation.AutomationProperties.SetName(chip, glyph == "+" ? "More time" : "Less time");
        chip.MouseEnter += (_, _) => chip.Background = DashChrome.DiscHover;
        chip.MouseLeave += (_, _) => chip.Background = DashChrome.Disc;
        chip.MouseLeftButtonUp += (_, e) => { e.Handled = true; act(); };
        return chip;
    }

    private string Digits()
    {
        if (_size != TileSize.One) return _timer.Text;
        var left = _timer.Remaining;
        return ((int)(left.TotalMinutes >= 1 ? left.TotalMinutes : Math.Ceiling(left.TotalSeconds))).ToString(CultureInfo.InvariantCulture);
    }

    private void OnChanged()
    {
        if (_open) Update();
    }

    private void Update()
    {
        if (_card is null) return;
        var text = Digits();
        if (_dots!.Text.Length != text.Length) _card.Child = Draw(); // longer or shorter digits are fitted again
        var flash = _timer.FlashOn ? DashChrome.Accent : null;
        _track!.Show((int)Math.Ceiling(_timer.Fraction * _track.Count - 1e-6), flash);
        _dots.Text = text;
        _dots.Fill = flash ?? DashChrome.Text;
        if (_unit is not null) _unit.Text = _timer.Remaining.TotalMinutes >= 1 ? "MIN" : "SEC";
        if (_mark is not null) _mark.Playing = _timer.Running;
    }

    public void Opened()
    {
        _open = true;
        Update();
    }

    public void Closed() => _open = false;

    public void Dispose() => _timer.Changed -= OnChanged;
}
