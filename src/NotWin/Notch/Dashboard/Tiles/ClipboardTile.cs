using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Clips;
using NotWin.Core.Clips;
using NotWin.Core.Notch;
using NotWin.Widgets;

namespace NotWin.Notch.Dashboard.Tiles;

/// <summary>
/// Clipboard tile (redesigned 2026-12-23): 1×1 the count in dots; 2×1 the last copy large; 2×2 the last three, each with
/// what it is (text, a colour, a picture). Clicking an item copies it again. The 1×1, or the line with the title and the
/// count, opens the whole list over the grid (✕ per row, CLEAR) until "‹ Clipboard". The text is never logged.
/// </summary>
public sealed class ClipboardTile : ITileView
{
    private const double RowHeight = 43, ListWidth = 690;
    private readonly ClipboardService _clips;
    private readonly Func<IDashboardHost> _host;
    private TileSize _size;
    private Border? _tile;
    private StackPanel? _list;
    private bool _open;

    public ClipboardTile(ClipboardService clips, Func<IDashboardHost> host)
    {
        _clips = clips;
        _host = host;
        _clips.Changed += OnChanged;
    }

    public TileKind Kind => TileKind.Clipboard;

    public FrameworkElement Build(TileSize size)
    {
        _size = size;
        _tile = DashChrome.Card(Draw());
        return _tile;
    }

    private void OnChanged()
    {
        if (!_open) return;
        if (_tile is not null) _tile.Child = Draw();
        if (_list is not null) FillList();
    }

    private Face Draw()
    {
        var f = Face.Tile(_size);
        var items = _clips.History.Items;
        var count = Math.Min(items.Count, 99).ToString(CultureInfo.InvariantCulture);
        switch (_size)
        {
            case TileSize.One:
                f.Dots(count, 14, 15, 3.4, 1.1, items.Count == 0 ? DashChrome.Dim : null);
                f.Label("Clips", 14, 69, size: 10);
                f.Icon("clip", 57, 57, 15, DashChrome.Dim);
                f.Hit(0, 0, 84, 84, Expand).ToolTip = "Show all";
                break;
            case TileSize.Wide:
                f.Label(items.Count == 0 ? "Clipboard" : "Last copied", 14, 25, size: 10);
                if (items.Count > 1) f.Label($"+{items.Count - 1}", 164, 25, DashChrome.Text, At.End, 10);
                if (items.Count == 0) { f.Text("Nothing copied yet", 14, 50, 14, null, DashChrome.Dim); break; }
                Hero(f, items[0]);
                f.Hit(0, 32, 178, 52, () => _clips.Copy(items[0])).ToolTip = "Copy again";
                f.Hit(0, 0, 178, 32, Expand).ToolTip = "Show all";
                break;
            default:
                f.Text("Clipboard", 14, 29, 15, FontWeights.Medium);
                f.Dots(count, 164, 15, 2.2, 0.8, items.Count == 0 ? DashChrome.Dim : null, At.End);
                if (items.Count == 0) { f.Rule(14, 43.75, 150, 5, 1.5); f.Text("Nothing copied yet", 14, 69, 12.5, null, DashChrome.Dim); break; }
                for (var i = 0; i < Math.Min(3, items.Count); i++) f.Put(Row(items[i], 150, null), 14, 43 + i * RowHeight);
                f.Hit(0, 0, 178, 42, Expand).ToolTip = "Show all";
                break;
        }
        return f;
    }

    private void Hero(Face f, ClipItem item)
    {
        if (!item.IsImage && item.Files is null && ClipFace.Color(item.Text) is null)
        {
            f.Lines(ClipFace.OneLine(item.Text), 14, 48, 152, 2, 14, 18);
            return;
        }
        Mark(f, item, 14, 37, 32);
        f.Text(Says(item), 56, 58, 13, null, max: 108, font: DashChrome.Mono);
    }

    private static string Says(ClipItem item) => item.IsImage ? $"{item.Width} × {item.Height}"
        : item.Files is { } files ? System.IO.Path.GetFileName(files[0].TrimEnd('\\')) + (files.Count > 1 ? $" + {files.Count - 1}" : "") : ClipFace.OneLine(item.Text);

    // What it is: the picture itself (user request 2026-11-19), the colour itself, or "Aa".
    private void Mark(Face f, ClipItem item, double x, double y, double size)
    {
        var r = size * 0.27;
        if (item.IsImage)
        {
            var thumb = _clips.Thumbnail(item.ImageId!);
            f.Box(x, y, size, size, r, thumb is null ? DashChrome.Disc : new ImageBrush(thumb) { Stretch = Stretch.UniformToFill });
        }
        else if (item.Files is null && ClipFace.Color(item.Text) is { } c)
        {
            var box = f.Box(x, y, size, size, r, DashChrome.Frozen(c.R, c.G, c.B));
            box.BorderBrush = DashChrome.Edge; // a colour like the tile's own still shows
            box.BorderThickness = new Thickness(1);
        }
        else if (item.Files is not null)
        {
            f.Box(x, y, size, size, r, DashChrome.Disc);
            f.Icon("files", x + size / 4, y + size / 4, size / 2);
        }
        else
        {
            f.Box(x, y, size, size, r, DashChrome.Disc);
            f.Text("Aa", x + size / 2, y + size * 0.65, 10.5, FontWeights.Medium, at: At.Middle);
        }
    }

    // One copy: a dotted rule above, what it is, the text or the picture's size; a click copies it again.
    private Face Row(ClipItem item, double width, Action? remove)
    {
        var f = Face.Strip(width, RowHeight).Clickable();
        var hover = f.Box(-5, 4, width + 10, 36, 10, Brushes.Transparent);
        f.MouseEnter += (_, _) => Theme.Shade.Change(hover, Border.BackgroundProperty, true, () => hover.Background = DashChrome.DiscHover);
        f.MouseLeave += (_, _) => Theme.Shade.Change(hover, Border.BackgroundProperty, false, () => hover.Background = Brushes.Transparent);
        f.MouseLeftButtonUp += (_, e) => { e.Handled = true; _clips.Copy(item); };
        f.Rule(0, 0.75, width, 5, 1.5);
        Mark(f, item, 0, 9, 26);
        var plain = !item.IsImage && ClipFace.Color(item.Text) is null;
        f.Text(Says(item), 35, 26, plain ? 12.5 : 11.5, plain ? FontWeights.Medium : null, max: width - 35 - (remove is null ? 0 : 30), font: plain ? null : DashChrome.Mono);
        if (remove is not null)
        {
            f.Text("✕", width - 8, 26, 10, null, DashChrome.Dim, At.End);
            f.Hit(width - 28, 4, 28, 36, remove).ToolTip = "Remove";
        }
        return f;
    }

    private void Expand()
    {
        var root = new DockPanel();
        var back = new Theme.PlateRow { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        back.Children.Add(DashChrome.Body("‹  Clipboard", 15, FontWeights.Medium));
        back.MouseLeftButtonUp += (_, e) => { e.Handled = true; _list = null; _host().CloseOverlay(); };
        System.Windows.Automation.AutomationProperties.SetName(back, "Back");
        var clear = DashChrome.Label("Clear");
        clear.Cursor = Cursors.Hand;
        clear.Background = Brushes.Transparent;
        clear.MouseLeftButtonUp += (_, e) => { e.Handled = true; _clips.Clear(); };
        var head = new DockPanel { Margin = new Thickness(4, 0, 4, 8) };
        DockPanel.SetDock(clear, System.Windows.Controls.Dock.Right);
        head.Children.Add(clear);
        head.Children.Add(back);
        DockPanel.SetDock(head, System.Windows.Controls.Dock.Top);
        root.Children.Add(head);
        _list = new StackPanel { Margin = new Thickness(8, 0, 8, 0) };
        var scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        if (Application.Current?.TryFindResource("ScrollBar.Thin") is Style thin) scroll.Resources[typeof(ScrollBar)] = thin;
        root.Children.Add(new Border
        {
            Background = DashChrome.CardFill, BorderBrush = DashChrome.Edge, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(22), Padding = new Thickness(8, 6, 6, 6), Child = scroll,
        });
        FillList();
        _host().ShowOverlay(root);
    }

    private void FillList()
    {
        if (_list is null) return;
        _list.Children.Clear();
        var items = _clips.History.Items;
        if (items.Count == 0)
        {
            var none = DashChrome.Body("Nothing copied yet", 12.5, FontWeights.Normal, DashChrome.Dim);
            none.Margin = new Thickness(0, 12, 0, 0);
            _list.Children.Add(none);
        }
        for (var i = 0; i < items.Count; i++)
        {
            var index = i;
            _list.Children.Add(Row(items[i], ListWidth, () => _clips.Remove(index)));
        }
    }

    public void Opened()
    {
        _open = true;
        if (_tile is not null) _tile.Child = Draw();
    }

    public void Closed()
    {
        _open = false;
        _list = null;
    }

    public void Dispose() => _clips.Changed -= OnChanged;
}
