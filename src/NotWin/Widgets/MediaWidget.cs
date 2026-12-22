using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core.Notch;
using NotWin.Core.Widgets;
using NotWin.Media;
using NotWin.Notch;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// Media widget (cover as background 2026-12-05, redesigned 2026-12-22): the same system media session as the notch. The
/// cover fills the whole card, an equalizer glyph marks "now playing" top-left. 2×1 and 2×2: title, artist, a draggable
/// waveform of dots (its shape is decoration) and the controls over a scrim, so they stay legible over any cover; the 2×2
/// adds the times. 1×1: the play button inside a ring that shows the progress. Progress ticks once a second only while
/// playing. Nothing playing shows a flat placeholder with the same overlay. Titles never logged.
/// </summary>
public sealed class MediaWidget : IDesktopWidget
{
    private static readonly Brush Placeholder = TileChrome.Frozen(0x22, 0x22, 0x22);
    private static readonly Brush OnArt = Brushes.White; // text and icons over the cover, in both themes
    private static readonly Brush OnArtDim = TileChrome.Frozen(0xE0, 0xE0, 0xE0);
    private static readonly Brush OnArtFaint = TileChrome.FrozenArgb(0x66, 0xFF, 0xFF, 0xFF); // the part not played yet
    private static readonly Brush OnButton = TileChrome.Frozen(0x10, 0x10, 0x10);
    private static readonly Brush Backing = TileChrome.FrozenArgb(0x8C, 0, 0, 0);
    private const double Radius = 26; // the card's corner
    private readonly MediaSessionService _media;
    private readonly DispatcherTimer _progress = new() { Interval = TimeSpan.FromSeconds(1) };
    private Border? _host;
    // Updated in place each second, so the equalizer animation is never rebuilt.
    private DotBar? _progressBar;
    private DotRingView? _progressRing;
    private TextBlock? _elapsed;
    private WidgetSize _size;
    private bool _seeking; // no redraw while the dots are being dragged

    public MediaWidget(MediaSessionService media)
    {
        _media = media;
        _media.Changed += OnChanged;
        _progress.Tick += (_, _) => TickProgress();
    }

    public WidgetKind Kind => WidgetKind.Media;

    public FrameworkElement Build(WidgetSize size)
    {
        _size = size;
        _host = new Border { Margin = new Thickness(-17.5) }; // the whole tile: the cover runs to the card's corners
        Fill();
        Arm();
        return _host;
    }

    private void OnChanged(MediaSnapshot _)
    {
        Fill();
        Arm();
    }

    // Once a second while playing: advance only the progress dots, leaving the rest of the face (and the running
    // equalizer animation) untouched. DotBar.Lit is an AffectsRender property, so this repaints without a rebuild.
    private void TickProgress()
    {
        if (_host is null || _seeking) return;
        var m = _media.Current;
        if (!m.Playing || m.Duration <= TimeSpan.Zero) return;
        var now = MediaProgress.Position(m.Position, m.Duration, m.PositionAt, m.Playing, DateTimeOffset.Now);
        if (_progressBar is not null) _progressBar.Lit = MediaProgress.Dots(now, m.Duration, _progressBar.Count);
        if (_progressRing is not null) _progressRing.Lit = MediaProgress.Dots(now, m.Duration, _progressRing.Count);
        if (_elapsed is not null) _elapsed.Text = Clock(now);
    }

    private void Arm()
    {
        if (_media.Current.Playing && _host is not null) _progress.Start();
        else _progress.Stop();
    }

    private void Fill()
    {
        if (_host is null || _seeking) return;
        var m = _media.Current;
        var has = m.Title is not null || m.SourceAppId is not null;
        _progressBar = null;
        _progressRing = null;
        _elapsed = null;
        var now = MediaProgress.Position(m.Position, m.Duration, m.PositionAt, m.Playing, DateTimeOffset.Now);
        var f = Face.Bare(_size);
        f.Box(0, 0, _size.PxW, _size.PxH, Radius, m.Art is null ? Placeholder : new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill });
        if (_size.W == 1)
        {
            f.Circle(99, 99, 27, Backing);
            _progressRing = f.Ring(99, 99, 23, 24, 2.6, has ? MediaProgress.Dots(now, m.Duration, 24) : 0, OnArt, off: OnArtFaint);
            Play(f, m, 99, 99, 16);
            if (m.Playing) f.Put(MediaArtDecor.EqGlyph(OnArt, 12), 16, 16);
        }
        else if (_size.H == 1)
        {
            Scrim(f, 10);
            Titles(f, m, has, 18, 72, 19, 90, 13, 248, 140);
            Wave(f, m, has, now, 18, 114, 134, 24);
            Controls(f, m, has, (166, 91), 18, (212, 100, 19), (242, 91));
            if (m.Playing) f.Put(MediaArtDecor.EqGlyph(OnArt, 12), 18, 18);
        }
        else
        {
            Scrim(f, 96);
            Titles(f, m, has, 20, 176, 25, 197, 14, 244, 244);
            Wave(f, m, has, now, 20, 220, 244, 43);
            if (has && m.Duration > TimeSpan.Zero)
            {
                _elapsed = f.Text(Clock(now), 20, 258, 12, null, OnArt, font: TileChrome.Mono);
                f.Text(Clock(m.Duration), 264, 258, 12, null, OnArt, At.End, font: TileChrome.Mono);
            }
            Controls(f, m, has, (84, 243), 20, (142, 253, 20), (180, 243));
            if (m.Playing) f.Put(MediaArtDecor.EqGlyph(OnArt, 12), 20, 20);
        }
        _host.Child = f;
    }

    private static string Clock(TimeSpan t) => t.ToString(t >= TimeSpan.FromHours(1) ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);

    private void Play(Face f, MediaSnapshot m, double cx, double cy, double r)
    {
        var play = f.Play(cx, cy, r, m.Playing, OnArt, OnButton);
        play.Cursor = Cursors.Hand;
        play.MouseLeftButtonUp += (_, e) => { e.Handled = true; _ = _media.PlayPauseAsync(); };
    }

    private void Controls(Face f, MediaSnapshot m, bool has, (double X, double Y) prev, double size, (double X, double Y, double R) play, (double X, double Y) next)
    {
        var from = f.Children.Count;
        Play(f, m, play.X, play.Y, play.R);
        f.Icon("prev", prev.X, prev.Y, size, OnArt);
        f.Icon("next", next.X, next.Y, size, OnArt);
        if (!has) foreach (UIElement e in f.Children.Cast<UIElement>().Skip(from)) e.Opacity = 0.4;
        f.Hit(prev.X - 6, prev.Y - 7, size + 12, size + 14, () => _ = _media.PreviousAsync());
        f.Hit(next.X - 6, next.Y - 7, size + 12, size + 14, () => _ = _media.NextAsync());
    }

    private void Wave(Face f, MediaSnapshot m, bool has, TimeSpan now, double x, double y, double width, int count)
    {
        var dots = new DotBar
        {
            Count = count, Dot = 3, Gap = 2, Wave = 2, HeadScale = 2.1, On = OnArt, Off = OnArtFaint, Accent = TileChrome.Red,
            Lit = has ? MediaProgress.Dots(now, m.Duration, count) : 0, Width = width, Spread = true,
        };
        _progressBar = dots;
        var tall = 3 + 2 * 2 * 5.0;
        if (!has || m.Duration <= TimeSpan.Zero) { f.Put(dots, x, y - tall / 2); return; }
        f.Put(SeekBar.Wrap(dots, count, m.Duration, _media.SeekAsync, on =>
        {
            _seeking = on;
            if (!on) Fill();
        }), x, y - tall / 2 - 5); // the wrap adds 5 px above and below
    }

    private static void Titles(Face f, MediaSnapshot m, bool has, double x, double y, double size, double y2, double size2, double max, double max2)
    {
        f.Text(has ? m.Title ?? "" : "Nothing playing", x, y, size, FontWeights.Medium, has ? OnArt : OnArtDim, max: max);
        if (has && !string.IsNullOrEmpty(m.Artist)) f.Text(m.Artist, x, y2, size2, null, OnArtDim, max: max2);
    }

    // Darkens the cover from y down, so the text on it can be read over any picture.
    private static void Scrim(Face f, double y)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
            GradientStops = { new(Color.FromArgb(0, 0, 0, 0), 0), new(Color.FromArgb(0xC7, 0, 0, 0), 0.55), new(Color.FromArgb(0xE6, 0, 0, 0), 1) },
        };
        brush.Freeze();
        var scrim = f.Box(0, y, f.Width, f.Height - y, 0, brush);
        scrim.CornerRadius = new CornerRadius(y < Radius ? Radius - y : 0, y < Radius ? Radius - y : 0, Radius, Radius);
        scrim.IsHitTestVisible = false;
    }

    public void Dispose()
    {
        _progress.Stop();
        _media.Changed -= OnChanged;
    }
}
