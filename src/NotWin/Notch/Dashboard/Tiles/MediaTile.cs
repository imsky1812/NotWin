using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core.Notch;
using NotWin.Media;
using NotWin.Widgets;
using WpfDock = System.Windows.Controls.Dock;

namespace NotWin.Notch.Dashboard.Tiles;

/// <summary>
/// Media tile (album-cover-as-background redesign, 2026-12-05): the system's current media session, styled to match the
/// desktop <see cref="MediaWidget"/>. The cover fills the tile; a red equalizer glyph marks "now playing", and the app
/// name, clock, title, artist, a draggable dot-bar and the transport float over a bottom scrim. 1×1 art with play/pause;
/// 2×1 art with title + play; 2×2 the full overlay. Progress ticks once a second only while the notch is open and
/// playing. Nothing playing shows the flat placeholder with the same overlay. Titles are never logged.
/// </summary>
public sealed class MediaTile : ITileView
{
    private static Brush Placeholder => DashChrome.Chip; // flat, no gradient; follows the theme
    private static readonly Brush OnArt = TileChrome.Frozen(0xF4, 0xF4, 0xF4);
    private static readonly Brush OnArtDim = TileChrome.FrozenArgb(0xCC, 0xFF, 0xFF, 0xFF);
    private static readonly Brush OnArtFaint = TileChrome.FrozenArgb(0x3A, 0xFF, 0xFF, 0xFF);
    private const double ArtRadius = 21; // the tile's inner corner radius (DashChrome.Tile: outer 22 − 1 px edge)
    private readonly MediaSessionService _media;
    private readonly Func<string?, string> _appName;
    private readonly DispatcherTimer _progress;
    private TileSize _size = TileSize.Big;
    private Border? _host;
    private DotBar? _bar;       // updated in place each second so the equalizer animation is never rebuilt
    private TextBlock? _clock;  // the "0:45 / 3:20" readout, advanced alongside the dots
    private bool _open;
    private bool _seeking; // no redraw while the dots are being dragged

    public MediaTile(MediaSessionService media, Func<string?, string> appName)
    {
        _media = media;
        _appName = appName;
        _media.Changed += OnChanged;
        _progress = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _progress.Tick += (_, _) => TickProgress();
    }

    public TileKind Kind => TileKind.Media;

    public FrameworkElement Build(TileSize size)
    {
        _size = size;
        _host = DashChrome.Tile(new Grid());
        _host.Padding = new Thickness(0); // art bleeds to the tile edge (the tile clips to its rounded corners)
        Fill();
        return _host;
    }

    private void OnChanged(MediaSnapshot _)
    {
        if (!_open) return;
        Fill();
        Arm();
    }

    // Once a second while the Big tile is open and playing: advance only the progress dots and the clock readout, so the
    // rest of the face (and the running equalizer animation) is left untouched. DotBar.Lit is an AffectsRender property.
    private void TickProgress()
    {
        if (_host is null || _seeking || _bar is null) return;
        var m = _media.Current;
        if (!m.Playing || m.Duration <= TimeSpan.Zero) return;
        var now = MediaProgress.Position(m.Position, m.Duration, m.PositionAt, m.Playing, DateTimeOffset.Now);
        _bar.Lit = MediaProgress.Dots(now, m.Duration, _bar.Count);
        if (_clock is not null) _clock.Text = $"{MediaProgress.Clock(now)} / {MediaProgress.Clock(m.Duration)}";
    }

    private void Arm()
    {
        var run = _open && _size == TileSize.Big && _media.Current.Playing;
        if (run && !_progress.IsEnabled) _progress.Start();
        else if (!run) _progress.Stop();
    }

    private void Fill()
    {
        if (_host is null || _seeking) return;
        var m = _media.Current;
        var has = m.Title is not null || m.SourceAppId is not null;
        _host.Child = _size switch
        {
            TileSize.One => One(m),
            TileSize.Wide => Wide(m, has),
            _ => Big(m, has),
        };
    }

    private FrameworkElement One(MediaSnapshot m)
    {
        var grid = new Grid { Children = { new Border { Background = ArtBrush(m), CornerRadius = new CornerRadius(21) } } };
        if (m.Playing)
        {
            var eq = MediaArtDecor.EqGlyph(DashChrome.Red, 11);
            eq.HorizontalAlignment = HorizontalAlignment.Left;
            eq.VerticalAlignment = VerticalAlignment.Top;
            eq.Margin = new Thickness(9, 9, 0, 0);
            grid.Children.Add(eq);
        }
        var play = Play(m, 28);
        play.HorizontalAlignment = HorizontalAlignment.Right;
        play.VerticalAlignment = VerticalAlignment.Bottom;
        play.Margin = new Thickness(8);
        grid.Children.Add(play);
        return grid;
    }

    private FrameworkElement Wide(MediaSnapshot m, bool has)
    {
        var content = new Grid { Margin = new Thickness(12) };
        if (m.Playing)
        {
            var eq = MediaArtDecor.EqGlyph(DashChrome.Red, 11);
            eq.HorizontalAlignment = HorizontalAlignment.Left;
            eq.VerticalAlignment = VerticalAlignment.Top;
            content.Children.Add(eq);
        }
        var row = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom };
        var play = Play(m, 30);
        play.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(play, WpfDock.Right);
        row.Children.Add(play);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = DashChrome.Body(has ? m.Title ?? "" : "Nothing playing", 12, FontWeights.SemiBold, has ? OnArt : OnArtDim);
        title.TextWrapping = TextWrapping.Wrap;
        title.MaxHeight = 32;
        text.Children.Add(title);
        if (has && !string.IsNullOrEmpty(m.Artist)) text.Children.Add(TileChrome.Label(m.Artist, OnArtDim));
        row.Children.Add(text);
        content.Children.Add(row);
        return new Grid
        {
            Children =
            {
                new Border { Background = ArtBrush(m), CornerRadius = new CornerRadius(ArtRadius) },
                MediaArtDecor.BottomScrim(radius: ArtRadius),
                content,
            },
        };
    }

    private FrameworkElement Big(MediaSnapshot m, bool has)
    {
        _clock = null; // reassigned below only when this track has a duration
        var panel = new DockPanel { Margin = new Thickness(12) };

        var top = new DockPanel();
        var eqMeta = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (m.Playing)
        {
            var eq = MediaArtDecor.EqGlyph(DashChrome.Red, 11);
            eq.Margin = new Thickness(0, 0, 7, 0);
            eqMeta.Children.Add(eq);
        }
        eqMeta.Children.Add(TileChrome.Label(has ? _appName(m.SourceAppId) : "Media", OnArtDim));
        top.Children.Add(eqMeta);
        var now = MediaProgress.Position(m.Position, m.Duration, m.PositionAt, m.Playing, DateTimeOffset.Now);
        if (has && m.Duration > TimeSpan.Zero)
        {
            var clock = TileChrome.Label($"{MediaProgress.Clock(now)} / {MediaProgress.Clock(m.Duration)}", OnArtDim);
            clock.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(clock, WpfDock.Right);
            top.Children.Insert(0, clock);
            _clock = clock;
        }
        DockPanel.SetDock(top, WpfDock.Top);
        panel.Children.Add(top);

        var controls = new DockPanel { Margin = new Thickness(0, 8, 0, 0), Opacity = has ? 1 : 0.4 };
        var prev = Button("prev", () => _media.PreviousAsync());
        DockPanel.SetDock(prev, WpfDock.Left);
        var next = Button("next", () => _media.NextAsync());
        DockPanel.SetDock(next, WpfDock.Right);
        controls.Children.Add(prev);
        controls.Children.Add(next);
        var play = Play(m, 34);
        play.HorizontalAlignment = HorizontalAlignment.Center;
        controls.Children.Add(play);
        DockPanel.SetDock(controls, WpfDock.Bottom);
        panel.Children.Add(controls);

        var bar = new DotBar
        {
            Count = 20, Dot = 4, Gap = 3, On = OnArt, Off = OnArtFaint, Accent = DashChrome.Red,
            Lit = has ? MediaProgress.Dots(now, m.Duration, 20) : 0, VerticalAlignment = VerticalAlignment.Bottom,
            HorizontalAlignment = HorizontalAlignment.Stretch, Spread = true,
        };
        _bar = bar;
        var seekable = has ? SeekBar.Wrap(bar, 20, m.Duration, _media.SeekAsync, on => { _seeking = on; if (!on) Fill(); }) : bar;
        if (seekable is Border strip) strip.Margin = new Thickness(0, 0, 0, 3);
        DockPanel.SetDock(seekable, WpfDock.Bottom);
        panel.Children.Add(seekable);

        var title = DashChrome.Body(has ? m.Title ?? "" : "Nothing playing", 14, FontWeights.SemiBold, has ? OnArt : OnArtDim);
        title.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(title, WpfDock.Top);
        panel.Children.Add(title);
        if (has && !string.IsNullOrEmpty(m.Artist))
        {
            var artist = DashChrome.Body(m.Artist, 11, FontWeights.Normal, OnArtDim);
            DockPanel.SetDock(artist, WpfDock.Top);
            panel.Children.Add(artist);
        }

        return new Grid
        {
            Children =
            {
                new Border { Background = ArtBrush(m), CornerRadius = new CornerRadius(ArtRadius) },
                MediaArtDecor.BottomScrim(0.8, ArtRadius),
                panel,
            },
        };
    }

    private Border Play(MediaSnapshot m, double size)
    {
        var b = DashChrome.PlayButton(m.Playing, size);
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; _ = _media.PlayPauseAsync(); };
        return b;
    }

    private static FrameworkElement Button(string icon, Func<Task<bool>> act)
    {
        var holder = new Border { Background = Brushes.Transparent, Padding = new Thickness(4), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
        holder.Child = DashChrome.Icon(icon, 16, OnArt);
        holder.MouseLeftButtonUp += (_, e) => { e.Handled = true; _ = act(); };
        return holder;
    }

    private static Brush ArtBrush(MediaSnapshot m) =>
        m.Art is null ? Placeholder : new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill };

    public void Opened()
    {
        _open = true;
        Fill();
        Arm();
    }

    public void Closed()
    {
        _open = false;
        _progress.Stop();
    }

    public void Dispose()
    {
        _progress.Stop();
        _media.Changed -= OnChanged;
    }
}
