using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Core;
using NotWin.Core.Widgets;
using NotWin.Dock;
using NotWin.Native;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// Files folder (user 2026-12-05, redesigned 2026-12-22): like the app folder, but holding file and folder shortcuts. The
/// card shows a stack of pages (1×1) or the first four items with type and age (2×2), the name and how many; a click opens a popup with each item (icon + name) —
/// click one to open it (a file in its default app, a folder in Explorer), right-click → Remove, ＋ → "Add file…" /
/// "Add folder…" (native pickers). Icons come from the shell (<see cref="AppIconCache"/>). Paths are never logged.
/// </summary>
public sealed class FilesWidget : IDesktopWidget
{
    public const int PerRow = 4;
    private readonly AppIconCache _icons;
    private readonly Action<WidgetConfig> _save;
    private readonly Action<string> _open;
    private readonly Func<string?> _pickFile;
    private readonly Func<string?> _pickFolder;
    private WidgetConfig _config;
    private RectI _screen;
    private FolderPopup? _popup;

    /// <param name="pickFile">Shows a native file picker, returning the chosen path or null.</param>
    /// <param name="pickFolder">Shows a native folder picker, returning the chosen path or null.</param>
    public FilesWidget(WidgetConfig? config, AppIconCache icons, Action<WidgetConfig> save, Action<string> open,
        Func<string?> pickFile, Func<string?> pickFolder)
    {
        _icons = icons;
        _save = save;
        _open = open;
        _pickFile = pickFile;
        _pickFolder = pickFolder;
        _config = config ?? new WidgetConfig();
    }

    public WidgetKind Kind => WidgetKind.Files;
    public event Action? CardChanged;

    public void Configure(WidgetConfig? config) => _config = config ?? new WidgetConfig();
    public void Placed(RectI screen, RectI monitor) => _screen = screen;

    private IReadOnlyList<string> Items => Shortcuts.Parse(_config.Paths);

    // 1×1 a stack of pages with the first item's type; 2×2 the first four items with their type, name and age.
    public FrameworkElement Build(WidgetSize size)
    {
        var items = Items;
        var name = string.IsNullOrWhiteSpace(_config.Title) ? "Files" : _config.Title.Trim();
        var f = Face.Card(size).Clickable();
        f.MouseLeftButtonUp += (_, e) => { e.Handled = true; FolderWidget.Guard(Open); };
        if (items.Count == 0) return PeekFace.Empty(f, size.W >= 2, name, "Add files");
        if (size.W == 1)
        {
            if (items.Count > 2) Page(f, 56, 16, WidgetTheme.Unlit);
            if (items.Count > 1) Page(f, 43, 22, WidgetTheme.Dim);
            Page(f, 28, 28, WidgetTheme.Text);
            var tag = f.Text(FileFace.Tag(items[0]), 53, 78, 13, FontWeights.Bold, WidgetTheme.Popup, At.Middle, font: TileChrome.Mono);
            Describe(items[0], tag, null);
            var count = items.Count.ToString(CultureInfo.InvariantCulture);
            f.Label(name, 17, 119, WidgetTheme.Text, max: 78);
            f.Label(count, 119, 119, WidgetTheme.Text, At.End);
            return f;
        }
        PeekFace.Head(f, name, items.Count);
        for (var i = 0; i < Math.Min(4, items.Count); i++)
        {
            var y = 62 + i * 52.0;
            var first = i == 0;
            f.Box(20, y, 42, 42, 12, first ? WidgetTheme.Text : WidgetTheme.Hover);
            var tag = f.Text(FileFace.Tag(items[i]), 41, y + 25, 12, FontWeights.Bold, first ? WidgetTheme.Popup : null, At.Middle, font: TileChrome.Mono);
            f.Text(FileFace.Name(items[i]), 76, y + 18, 15, FontWeights.Medium, max: 188);
            Describe(items[i], tag, f.Label("", 76, y + 36));
        }
        return f;
    }

    private static void Page(Face f, double x, double y, Brush fill)
    {
        const double w = 50, h = 64;
        var g = Geometry.Parse(string.Create(CultureInfo.InvariantCulture, $"M 6 0 H {w - 14} L {w} 14 V {h - 6} Q {w} {h} {w - 6} {h} H 6 Q 0 {h} 0 {h - 6} V 6 Q 0 0 6 0 Z"));
        f.Put(new System.Windows.Shapes.Path { Data = g, Fill = WidgetTheme.Popup, Stroke = WidgetTheme.Popup, StrokeThickness = 5 }, x, y); // hides the page behind
        f.Put(new System.Windows.Shapes.Path { Data = g, Fill = fill }, x, y);
    }

    // Off the UI thread: a path on a sleeping drive or an unreachable share can take seconds to answer.
    private static void Describe(string path, TextBlock tag, TextBlock? when)
    {
        _ = Task.Run(() =>
        {
            try
            {
                var folder = Directory.Exists(path);
                if (!folder && !File.Exists(path)) { Set(when, "NOT FOUND"); return; }
                if (folder) Set(tag, "DIR");
                Set(when, FileFace.When(Directory.GetLastWriteTime(path), DateTime.Now));
            }
            catch (Exception e) { Log.Info($"file details failed: {e.GetType().Name}"); } // never a path in the log
        });
        static void Set(TextBlock? t, string text) => t?.Dispatcher.BeginInvoke(() => t.Text = text);
    }

    private ImageSource? Icon(string path, int px)
    {
        try { return _icons.Get(path, px); }
        catch (Exception e) { Log.Info($"files icon failed: {e.GetType().Name}"); return null; } // never a path in the log
    }

    private void Open()
    {
        _popup?.CloseIfOpen();
        var content = new StackPanel { Children = { PopupContent() } };
        _popup = FolderPopup.Show(content, _screen);
    }

    // Item tiles (icon + name), four per row, then the ＋ tile that opens the add menu.
    private FrameworkElement PopupContent()
    {
        var tiles = new List<FrameworkElement>();
        foreach (var path in Items) tiles.Add(FileTile(path));
        tiles.Add(AddTile());
        var rows = new StackPanel();
        for (var i = 0; i < tiles.Count; i += PerRow)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var t in tiles.Skip(i).Take(PerRow)) row.Children.Add(t);
            rows.Children.Add(row);
        }
        return rows;
    }

    private FrameworkElement FileTile(string path)
    {
        var chip = new Border
        {
            Width = 48, Height = 48, CornerRadius = new CornerRadius(14), Background = WidgetTheme.Hover, ClipToBounds = true,
            Child = new Image
            {
                Source = Icon(path, 40), Width = 30, Height = 30,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var name = new TextBlock
        {
            Text = Shortcuts.DisplayName(path), FontFamily = TileChrome.Mono, FontSize = 10, Foreground = WidgetTheme.Soft,
            TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 64, Margin = new Thickness(0, 5, 0, 0),
        };
        var tile = new Border
        {
            Width = 72, Padding = new Thickness(4, 8, 4, 8), CornerRadius = new CornerRadius(14), Background = Brushes.Transparent, Cursor = Cursors.Hand,
            ToolTip = path, Child = new StackPanel { Children = { chip, name } },
        };
        tile.MouseEnter += (_, _) => tile.Background = WidgetTheme.Hover;
        tile.MouseLeave += (_, _) => tile.Background = Brushes.Transparent;
        tile.MouseLeftButtonUp += (_, e) => { e.Handled = true; FolderWidget.Guard(() => Launch(path)); };
        tile.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            FolderWidget.Guard(() =>
            {
                if (DockWindowNative.GetCursorPos() is not { } c) return;
                var (mon, _) = DockWindowNative.GetPrimaryMonitor();
                new DockPopup([new PopupRow("Remove from folder", () => FolderWidget.Guard(() => Remove(path)))]).ShowAbove(0, c.X, c.Y - 4, mon);
            });
        };
        return tile;
    }

    private FrameworkElement AddTile()
    {
        var chip = new Border
        {
            Width = 48, Height = 48, CornerRadius = new CornerRadius(24), BorderBrush = WidgetTheme.Dash, BorderThickness = new Thickness(1.5),
            Child = new TextBlock { Text = "＋", FontSize = 22, Foreground = WidgetTheme.Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var caption = new TextBlock
        {
            Text = "ADD", FontFamily = TileChrome.Mono, FontSize = 10, Foreground = WidgetTheme.Dim,
            TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 5, 0, 0),
        };
        var tile = new Border
        {
            Width = 72, Padding = new Thickness(4, 8, 4, 8), CornerRadius = new CornerRadius(14), Background = Brushes.Transparent, Cursor = Cursors.Hand,
            Child = new StackPanel { Children = { chip, caption } },
        };
        tile.MouseLeftButtonUp += (_, e) => { e.Handled = true; FolderWidget.Guard(ShowAddMenu); };
        return tile;
    }

    // ＋ offers the two native pickers, at the cursor (like the right-click menu).
    private void ShowAddMenu()
    {
        if (DockWindowNative.GetCursorPos() is not { } c) return;
        var (mon, _) = DockWindowNative.GetPrimaryMonitor();
        new DockPopup(
        [
            new PopupRow("Add file…", () => FolderWidget.Guard(() => Pick(_pickFile))),
            new PopupRow("Add folder…", () => FolderWidget.Guard(() => Pick(_pickFolder))),
        ]).ShowAbove(0, c.X, c.Y - 4, mon);
    }

    private void Pick(Func<string?> pick)
    {
        _popup?.CloseIfOpen(); // the modal picker would drop the popup anyway; close it cleanly first
        var path = pick();
        if (string.IsNullOrWhiteSpace(path)) return;
        _config = _config with { Paths = Shortcuts.Add(_config.Paths, path) };
        _save(_config);
        CardChanged?.Invoke();
        Open(); // reopen so the new item shows
    }

    private void Launch(string path)
    {
        _popup?.CloseIfOpen();
        FolderWidget.Guard(() => _open(path));
    }

    private void Remove(string path)
    {
        _config = _config with { Paths = Shortcuts.Remove(_config.Paths, path) };
        _save(_config);
        CardChanged?.Invoke();
        if (_popup is not null) { _popup.CloseIfOpen(); Open(); } // reopen so the popup reflects the removal
    }

    public void Dispose() => _popup?.CloseIfOpen();
}
