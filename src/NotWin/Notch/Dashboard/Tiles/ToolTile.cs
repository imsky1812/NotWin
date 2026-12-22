using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NotWin.Core.Notch;
using NotWin.Widgets;

namespace NotWin.Notch.Dashboard.Tiles;

/// <summary>
/// A tool button (redesigned 2026-12-23): square, because it does something once (round tiles are switches). 1×1 the icon
/// over a mono label; 2×1 the icon in a round chip and the name. A click runs the tool.
/// </summary>
public sealed class ToolTile(TileKind kind, Action<TileKind> run) : ITileView
{
    public TileKind Kind => kind;

    public FrameworkElement Build(TileSize size)
    {
        var tile = Draw(kind, size);
        tile.Cursor = Cursors.Hand;
        tile.MouseLeftButtonUp += (_, e) => { e.Handled = true; run(kind); };
        return tile;
    }

    internal static Border Draw(TileKind kind, TileSize size)
    {
        var title = PlaceholderTile.Title(kind);
        var icon = PlaceholderTile.IconName(kind);
        var f = Face.Tile(size);
        if (size == TileSize.One)
        {
            f.Icon(icon, 12, 13, 24);
            f.Label(title, 12, 70, size: title.Length > 8 ? 9.5 : 10, max: 66);
        }
        else
        {
            f.Circle(42, 42, 24, DashChrome.Disc);
            f.Icon(icon, 31, 31, 22);
            f.Text(title, 80, 47, 15, FontWeights.Medium, max: 88);
        }
        return DashChrome.Card(f);
    }

    public void Opened() { }
    public void Closed() { }
    public void Dispose() { }
}
