using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NotWin.Core.Notch;
using NotWin.Media;
using NotWin.Widgets;

namespace NotWin.Notch.Dashboard.Tiles;

/// <summary>
/// Media tile (redesigned 2026-12-23): the system's current media session, drawn with the desktop widget's
/// <see cref="MediaFace"/>. The cover fills the tile. 1×1 play / pause inside a progress ring; 2×1 title, a draggable
/// waveform and play / pause; 2×2 adds the artist, the times, previous and next. Progress ticks once a second only while
/// the notch is open and playing.
/// </summary>
public sealed class MediaTile : ITileView
{
    private readonly MediaSessionService _media;
    private readonly DispatcherTimer _progress = new() { Interval = TimeSpan.FromSeconds(1) };
    private TileSize _size = TileSize.Big;
    private Border? _host;
    private MediaFace? _face;
    private bool _open;
    private bool _seeking; // no redraw while the dots are being dragged

    public MediaTile(MediaSessionService media)
    {
        _media = media;
        _media.Changed += OnChanged;
        _progress.Tick += (_, _) => { if (!_seeking) _face?.Tick(); };
    }

    public TileKind Kind => TileKind.Media;

    public FrameworkElement Build(TileSize size)
    {
        _size = size;
        _host = new Border(); // no edge: the cover is the tile
        Fill();
        return _host;
    }

    private void OnChanged(MediaSnapshot _)
    {
        if (!_open) return;
        Fill();
        Arm();
    }

    private void Arm()
    {
        if (_open && _media.Current.Playing) _progress.Start();
        else _progress.Stop();
    }

    private void Fill()
    {
        if (_host is null || _seeking) return;
        var f = Face.Tile(_size);
        f.Margin = default;
        var face = _face = new MediaFace(f, _media, 22);
        switch (_size)
        {
            case TileSize.One:
                face.Dial(60, 60, 17.5, 15, 20, 1.8, 10.5);
                face.Playing(11, 11, 9);
                break;
            case TileSize.Wide:
                face.Scrim(2);
                face.Title(13, 45, 14, 114);
                face.Wave(13, 64, 104, 24, 2, 1.3, Seeking);
                face.Play(150, 56, 15);
                face.Playing(13, 12, 9);
                break;
            default:
                face.Scrim(52);
                face.Title(14, 102, 17, 150);
                face.Artist(14, 116, 11, 150);
                face.Wave(14, 131, 150, 33, 2.1, 1.3, Seeking);
                face.Times(14, 164, 162.5, 9.5);
                face.Controls((53, 152), 14, (89, 159, 12.5), (111, 152));
                face.Playing(14, 14, 9);
                break;
        }
        _host.Child = f;
    }

    private void Seeking(bool on)
    {
        _seeking = on;
        if (!on) Fill();
    }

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
