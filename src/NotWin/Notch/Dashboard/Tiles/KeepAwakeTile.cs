using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Core.Notch;
using NotWin.Power;
using NotWin.Widgets;

namespace NotWin.Notch.Dashboard.Tiles;

/// <summary>
/// Keep awake tile (redesigned 2026-12-23): round, because it is a switch, and red when on, like the desktop toggles
/// (user 2026-11-26). 2×1 a pill whose knob moves to the right when on. A click anywhere toggles.
/// </summary>
public sealed class KeepAwakeTile : ITileView
{
    private readonly KeepAwakeService _awake;
    private TileSize _size;
    private Border? _tile;

    public KeepAwakeTile(KeepAwakeService awake)
    {
        _awake = awake;
        _awake.Changed += Fill;
    }

    public TileKind Kind => TileKind.KeepAwake;

    public FrameworkElement Build(TileSize size)
    {
        _size = size;
        _tile = new Border { Cursor = Cursors.Hand, CornerRadius = new CornerRadius(42) };
        _tile.MouseLeftButtonUp += (_, e) => { e.Handled = true; _awake.Set(!_awake.On); };
        Fill();
        return _tile;
    }

    private void Fill()
    {
        if (_tile is null) return;
        _tile.Child = Draw(_size, _awake.On);
        System.Windows.Automation.AutomationProperties.SetName(_tile, "Keep awake " + (_awake.On ? "on" : "off"));
    }

    internal static Border Draw(TileSize size, bool on)
    {
        var f = Face.Tile(size);
        if (size == TileSize.One)
        {
            if (!on) f.Ring(42, 42, 35, 40, 1.8, 0);
            f.Icon("cup", 29, 29, 26, on ? Brushes.White : null);
            return DashChrome.Card(f, 42, on ? DashChrome.Accent : null);
        }
        var knob = on ? 136 : 42;
        f.Circle(knob, 42, 35, on ? DashChrome.Accent : DashChrome.Disc);
        f.Icon("cup", knob - 12, 30, 24, on ? Brushes.White : null);
        var x = on ? 24 : 90;
        f.Text("Awake", x, 41, 14.5, FontWeights.Medium);
        f.Label(on ? "On" : "Off", x, 56, on ? DashChrome.AccentText : null, size: 10);
        return DashChrome.Card(f, 42);
    }

    public void Opened() => Fill();
    public void Closed() { }
    public void Dispose() => _awake.Changed -= Fill;
}
