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
using WpfDock = System.Windows.Controls.Dock;

namespace NotWin.Widgets;

/// <summary>
/// Media widget (album-cover-as-background redesign, 2026-12-05, Kawsar Ahmed / Geex Arts direction): the same system
/// media session as the notch. The cover art fills the whole card; a red equalizer glyph marks "now playing" top-left,
/// and the title, artist, a draggable dot-bar and the transport controls float over a bottom scrim so they stay legible
/// over any cover. 1×1 is art with play/pause; 2×1 and 2×2 add the overlaid titles + bar + controls. Progress ticks
/// once a second only while playing. Nothing playing shows the flat placeholder with the same overlay. Titles never logged.
/// </summary>
public sealed class MediaWidget : IDesktopWidget
{
    private static readonly Brush Placeholder = MakePlaceholder();
    private static readonly Brush OnArt = TileChrome.Frozen(0xF4, 0xF4, 0xF4);          // text/icons over art (always light)
    private static readonly Brush OnArtDim = TileChrome.FrozenArgb(0xCC, 0xFF, 0xFF, 0xFF);
    private static readonly Brush OnArtFaint = TileChrome.FrozenArgb(0x3A, 0xFF, 0xFF, 0xFF); // unlit progress dots
    private const double ArtRadius = 24.5; // the card's inner corner radius (outer 26 − 1.5 px edge)
    private readonly MediaSessionService _media;
    private readonly DispatcherTimer _progress = new() { Interval = TimeSpan.FromSeconds(1) };
    private Border? _host;
    private DotBar? _progressBar; // updated in place each second so the equalizer animation is never rebuilt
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
        _host = new Border { Margin = new Thickness(-16), ClipToBounds = true }; // cancel the card's 16px padding so art bleeds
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
        if (_host is null || _seeking || _progressBar is null) return;
        var m = _media.Current;
        if (!m.Playing || m.Duration <= TimeSpan.Zero) return;
        var now = MediaProgress.Position(m.Position, m.Duration, m.PositionAt, m.Playing, DateTimeOffset.Now);
        _progressBar.Lit = MediaProgress.Dots(now, m.Duration, _progressBar.Count);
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
        _host.Child = _size switch
        {
            { W: 1 } => One(m),
            { H: 2 } => ArtFace(m, has, 24, 17),
            _ => ArtFace(m, has, 18, 15),
        };
    }

    private Border Play(MediaSnapshot m, double size = 36)
    {
        var b = TileChrome.PlayButton(m.Playing, size);
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; _ = _media.PlayPauseAsync(); };
        return b;
    }

    private FrameworkElement Controls(MediaSnapshot m, bool has)
    {
        var row = new DockPanel { Opacity = has ? 1 : 0.4 };
        var prev = Button("prev", () => _media.PreviousAsync());
        DockPanel.SetDock(prev, WpfDock.Left);
        var next = Button("next", () => _media.NextAsync());
        DockPanel.SetDock(next, WpfDock.Right);
        row.Children.Add(prev);
        row.Children.Add(next);
        var play = Play(m);
        play.HorizontalAlignment = HorizontalAlignment.Center;
        row.Children.Add(play);
        return row;
    }

    private static FrameworkElement Button(string icon, Func<Task<bool>> act)
    {
        var b = new Border { Background = Brushes.Transparent, Padding = new Thickness(4), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Child = TileChrome.Icon(icon, 18, OnArt) };
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; _ = act(); };
        return b;
    }

    private FrameworkElement Bar(MediaSnapshot m, bool has, int count)
    {
        var now = MediaProgress.Position(m.Position, m.Duration, m.PositionAt, m.Playing, DateTimeOffset.Now);
        var dots = new DotBar
        {
            Count = count, Dot = 4, Gap = 3, On = OnArt, Off = OnArtFaint, Accent = TileChrome.Red,
            Lit = has ? MediaProgress.Dots(now, m.Duration, count) : 0,
            HorizontalAlignment = HorizontalAlignment.Stretch, Spread = true,
        };
        _progressBar = dots;
        if (!has) return dots;
        return SeekBar.Wrap(dots, count, m.Duration, _media.SeekAsync, on =>
        {
            _seeking = on;
            if (!on) Fill();
        });
    }

    private static Brush ArtBrush(MediaSnapshot m) => m.Art is null ? Placeholder : new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill };

    // The whole-card art faces (2×1, 2×2): art fills, a scrim darkens the lower half, titles + bar + controls float on top.
    private FrameworkElement ArtFace(MediaSnapshot m, bool has, int barCount, double titleSize)
    {
        var content = new Grid { Margin = new Thickness(14) };
        if (m.Playing)
        {
            var eq = MediaArtDecor.EqGlyph(TileChrome.Red, 12);
            eq.HorizontalAlignment = HorizontalAlignment.Left;
            eq.VerticalAlignment = VerticalAlignment.Top;
            content.Children.Add(eq);
        }

        var bottom = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom };
        var controls = Controls(m, has);
        DockPanel.SetDock(controls, WpfDock.Bottom);
        bottom.Children.Add(controls);
        var bar = Bar(m, has, barCount);
        bar.Margin = bar is Border ? new Thickness(0, -5, 0, 7) : new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(bar, WpfDock.Bottom);
        bottom.Children.Add(bar);
        bottom.Children.Add(Titles(m, has, titleSize));
        content.Children.Add(bottom);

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

    private FrameworkElement One(MediaSnapshot m)
    {
        var play = Play(m);
        play.HorizontalAlignment = HorizontalAlignment.Right;
        play.VerticalAlignment = VerticalAlignment.Bottom;
        play.Margin = new Thickness(10);
        var children = new Grid { Children = { new Border { Background = ArtBrush(m), CornerRadius = new CornerRadius(24.5) } } };
        if (m.Playing)
        {
            var eq = MediaArtDecor.EqGlyph(TileChrome.Red, 12);
            eq.HorizontalAlignment = HorizontalAlignment.Left;
            eq.VerticalAlignment = VerticalAlignment.Top;
            eq.Margin = new Thickness(12, 12, 0, 0);
            children.Children.Add(eq);
        }
        children.Children.Add(play);
        return children;
    }

    private static FrameworkElement Titles(MediaSnapshot m, bool has, double titleSize)
    {
        var stack = new StackPanel();
        stack.Children.Add(TileChrome.Body(has ? m.Title ?? "" : "Nothing playing", titleSize, FontWeights.SemiBold, has ? OnArt : OnArtDim));
        if (has && !string.IsNullOrEmpty(m.Artist)) stack.Children.Add(TileChrome.Body(m.Artist, 12, FontWeights.Normal, OnArtDim));
        return stack;
    }

    private static Brush MakePlaceholder()
    {
        var b = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x22)); // flat, no gradient (Nothing design pass)
        b.Freeze();
        return b;
    }

    public void Dispose()
    {
        _progress.Stop();
        _media.Changed -= OnChanged;
    }
}
