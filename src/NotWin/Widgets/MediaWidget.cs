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
    private const double Radius = 26; // the card's corner
    private readonly MediaSessionService _media;
    private readonly DispatcherTimer _progress = new() { Interval = TimeSpan.FromSeconds(1) };
    private Border? _host;
    private MediaFace? _face;
    private WidgetSize _size;
    private bool _paused;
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

    private void TickProgress()
    {
        if (!_seeking) _face?.Tick();
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        if (!paused) TickProgress();
        Arm();
    }

    private void Arm()
    {
        if (_media.Current.Playing && _host is not null && !_paused) _progress.Start();
        else _progress.Stop();
    }

    private void Fill()
    {
        if (_host is null || _seeking) return;
        var f = Face.Bare(_size);
        var face = _face = new MediaFace(f, _media, Radius);
        if (_size.W == 1)
        {
            face.Dial(99, 99, 27, 23, 24, 2.6, 16);
            face.Playing(16, 16, 12);
        }
        else if (_size.H == 1)
        {
            face.Scrim(10);
            face.Title(18, 72, 19, 248);
            face.Artist(18, 90, 13, 140);
            face.Wave(18, 114, 134, 24, 3, 2, Seeking);
            face.Controls((166, 91), 18, (212, 100, 19), (242, 91));
            face.Playing(18, 18, 12);
        }
        else
        {
            face.Scrim(96);
            face.Title(20, 176, 25, 244);
            face.Artist(20, 197, 14, 244);
            face.Wave(20, 220, 244, 43, 3, 2, Seeking);
            face.Times(20, 264, 258, 12);
            face.Controls((84, 243), 20, (142, 253, 20), (180, 243));
            face.Playing(20, 20, 12);
        }
        _host.Child = f;
    }

    private void Seeking(bool on)
    {
        _seeking = on;
        if (!on) Fill();
    }

    public void Dispose()
    {
        _progress.Stop();
        _media.Changed -= OnChanged;
    }
}
