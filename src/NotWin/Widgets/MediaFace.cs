using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Core.Notch;
using NotWin.Media;
using NotWin.Notch;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// The parts of a "cover as background" media face, shared by the desktop <see cref="MediaWidget"/> and the notch's media
/// tile so the two read as one design: cover, scrim, titles, the draggable waveform of dots (its shape is decoration),
/// the progress ring and the controls. Text and icons are white in both themes: they sit on the picture. Titles are
/// never logged.
/// </summary>
internal sealed class MediaFace
{
    private static readonly Brush Placeholder = TileChrome.Frozen(0x22, 0x22, 0x22);
    private static readonly Brush OnArt = Brushes.White;
    private static readonly Brush OnArtDim = TileChrome.Frozen(0xE0, 0xE0, 0xE0);
    private static readonly Brush OnArtFaint = TileChrome.FrozenArgb(0x66, 0xFF, 0xFF, 0xFF); // the part not played yet
    private static readonly Brush OnButton = TileChrome.Frozen(0x10, 0x10, 0x10);
    private static readonly Brush Backing = TileChrome.FrozenArgb(0x8C, 0, 0, 0);
    private readonly Face _f;
    private readonly double _radius;
    private readonly MediaSessionService _media;
    private readonly MediaSnapshot _m;
    private readonly bool _has;
    // Updated in place each second, so the equalizer animation is never rebuilt.
    private DotBar? _bar;
    private DotRingView? _ring;
    private TextBlock? _elapsed;

    /// <summary>Draws the cover over the whole face, its corners at <paramref name="radius"/>.</summary>
    public MediaFace(Face f, MediaSessionService media, double radius)
    {
        (_f, _media, _radius, _m) = (f, media, radius, media.Current);
        _has = _m.Title is not null || _m.SourceAppId is not null;
        f.Box(0, 0, f.Width, f.Height, radius, _m.Art is null ? Placeholder : new ImageBrush(_m.Art) { Stretch = Stretch.UniformToFill });
    }

    private bool Timed => _has && _m.Duration > TimeSpan.Zero;

    private static TimeSpan Now(MediaSnapshot m) => MediaProgress.Position(m.Position, m.Duration, m.PositionAt, m.Playing, DateTimeOffset.Now);

    /// <summary>
    /// Once a second while playing: only the progress dots and the time move on; the rest of the face (and the running
    /// equalizer animation) stays as it is.
    /// </summary>
    public void Tick()
    {
        var m = _media.Current;
        if (!m.Playing || m.Duration <= TimeSpan.Zero) return;
        var now = Now(m);
        if (_bar is not null) _bar.Lit = MediaProgress.Dots(now, m.Duration, _bar.Count);
        if (_ring is not null) _ring.Lit = MediaProgress.Dots(now, m.Duration, _ring.Count);
        if (_elapsed is not null) _elapsed.Text = MediaProgress.Clock(now);
    }

    /// <summary>The bouncing "now playing" bars; nothing while paused.</summary>
    public void Playing(double x, double y, double height)
    {
        if (_m.Playing) _f.Put(MediaArtDecor.EqGlyph(OnArt, height), x, y);
    }

    /// <summary>Darkens the cover from y down, so the text on it can be read over any picture.</summary>
    public void Scrim(double y)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
            GradientStops = { new(Color.FromArgb(0, 0, 0, 0), y / _f.Height), new(Color.FromArgb(0xC7, 0, 0, 0), (y + 0.55 * (_f.Height - y)) / _f.Height), new(Color.FromArgb(0xE6, 0, 0, 0), 1) },
        };
        brush.Freeze();
        var scrim = _f.Box(0, 0, _f.Width, _f.Height, _radius, brush); // the cover's own shape: whole pixels leave no gap at its edge
        scrim.IsHitTestVisible = false;
    }

    public void Title(double x, double y, double size, double max) =>
        _f.Text(_has ? _m.Title ?? "" : "Nothing playing", x, y, size, FontWeights.Medium, _has ? OnArt : OnArtDim, max: max);

    public void Artist(double x, double y, double size, double max)
    {
        if (_has && !string.IsNullOrEmpty(_m.Artist)) _f.Text(_m.Artist, x, y, size, null, OnArtDim, max: max);
    }

    /// <summary>The time played and the song's length.</summary>
    public void Times(double x1, double x2, double y, double size)
    {
        if (!Timed) return;
        _elapsed = _f.Text(MediaProgress.Clock(Now(_m)), x1, y, size, null, OnArt, font: TileChrome.Mono);
        _f.Text(MediaProgress.Clock(_m.Duration), x2, y, size, null, OnArt, At.End, font: TileChrome.Mono);
    }

    public void Play(double cx, double cy, double r)
    {
        var play = _f.Play(cx, cy, r, _m.Playing, OnArt, OnButton);
        play.Cursor = Cursors.Hand;
        play.MouseLeftButtonUp += (_, e) => { e.Handled = true; _ = _media.PlayPauseAsync(); };
    }

    /// <summary>The play button inside a ring of dots that shows the progress, on a dark disc.</summary>
    public void Dial(double cx, double cy, double backing, double ring, int count, double dot, double play)
    {
        _f.Circle(cx, cy, backing, Backing);
        _ring = _f.Ring(cx, cy, ring, count, dot, _has ? MediaProgress.Dots(Now(_m), _m.Duration, count) : 0, OnArt, off: OnArtFaint);
        Play(cx, cy, play);
    }

    /// <summary>Previous, play and next; faint without a session.</summary>
    public void Controls((double X, double Y) prev, double size, (double X, double Y, double R) play, (double X, double Y) next)
    {
        var from = _f.Children.Count;
        Play(play.X, play.Y, play.R);
        _f.Icon("prev", prev.X, prev.Y, size, OnArt);
        _f.Icon("next", next.X, next.Y, size, OnArt);
        if (!_has) foreach (UIElement e in _f.Children.Cast<UIElement>().Skip(from)) e.Opacity = 0.4;
        _f.Hit(prev.X - 6, prev.Y - 7, size + 12, size + 14, () => _ = _media.PreviousAsync()).ToolTip = "Previous";
        _f.Hit(next.X - 6, next.Y - 7, size + 12, size + 14, () => _ = _media.NextAsync()).ToolTip = "Next";
    }

    /// <summary>The waveform, its middle at <paramref name="y"/>. <paramref name="seeking"/>: see <see cref="SeekBar"/>.</summary>
    public void Wave(double x, double y, double width, int count, double dot, double gap, Action<bool> seeking)
    {
        _bar = new DotBar
        {
            Count = count, Dot = dot, Gap = gap, Wave = 2, HeadScale = 2.1, On = OnArt, Off = OnArtFaint, Accent = TileChrome.Accent,
            Lit = _has ? MediaProgress.Dots(Now(_m), _m.Duration, count) : 0, Width = width, Spread = true,
        };
        var tall = dot + 2 * 2 * (dot + gap);
        if (!Timed) _f.Put(_bar, x, y - tall / 2);
        else _f.Put(SeekBar.Wrap(_bar, count, _m.Duration, _media.SeekAsync, seeking), x, y - tall / 2 - 5); // the wrap adds 5 px above and below
    }
}
