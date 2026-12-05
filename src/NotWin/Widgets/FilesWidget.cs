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
/// Files folder (user 2026-12-05): like the app folder, but holding file and folder shortcuts. The card shows the items'
/// real Windows icons, the folder's name and how many it holds; a click opens a popup with each item (icon + name) —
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

    // "Peek + name" like the app folder: icon circles (1×1 shows three, 2×2 six; the last becomes "+N"), then the
    // folder's name and how many items it holds.
    public FrameworkElement Build(WidgetSize size)
    {
        var big = size.W >= 2;
        var items = Items;
        var (shown, more) = FolderFace.Slots(items.Count, big);
        var circle = big ? 64.0 : 28.0;
        var gap = big ? 12.0 : 4.0;
        System.Windows.Controls.Panel icons = big
            ? new WrapPanel { Orientation = Orientation.Horizontal, MaxWidth = 3 * (circle + gap) }
            : new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < shown; i++) icons.Children.Add(FileCircle(items[i], circle, gap));
        if (more > 0) icons.Children.Add(MoreCircle(more, circle, gap));
        if (items.Count == 0) icons.Children.Add(AddCircle(circle, gap));

        var name = new TextBlock
        {
            Text = Name(_config.Title), FontFamily = TileChrome.Mono, FontSize = big ? 15 : 11, Foreground = WidgetTheme.Text,
            TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 0, 0, 0),
        };
        var count = WidgetTheme.Label(CountLabel(items.Count));
        count.Margin = new Thickness(2, 2, 0, 0);
        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children = { name, count } };
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition());
        layout.Children.Add(icons);
        Grid.SetRow(label, 1);
        layout.Children.Add(label);
        var root = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand, Children = { layout } };
        root.MouseLeftButtonUp += (_, e) => { e.Handled = true; FolderWidget.Guard(Open); };
        return root;
    }

    private static string Name(string? title)
    {
        var t = title?.Trim();
        if (string.IsNullOrEmpty(t)) return "FILES";
        t = t.ToUpperInvariant();
        return t.Length > FolderFace.MaxName ? t[..FolderFace.MaxName] : t;
    }

    private static string CountLabel(int n) => n switch
    {
        0 => "ADD FILES",
        1 => "1 ITEM",
        _ => n.ToString(CultureInfo.InvariantCulture) + " ITEMS",
    };

    private ImageSource? Icon(string path, int px)
    {
        try { return _icons.Get(path, px); }
        catch (Exception e) { Log.Info($"files icon failed: {e.GetType().Name}"); return null; } // never a path in the log
    }

    private Border FileCircle(string path, double size, double gap) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = WidgetTheme.Hover,
        Margin = new Thickness(0, 0, gap, gap), ClipToBounds = true,
        Child = new Image
        {
            Source = Icon(path, (int)Math.Ceiling(size * 1.25)), Width = size * 0.62, Height = size * 0.62,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        },
    };

    private static Border MoreCircle(int more, double size, double gap) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = WidgetTheme.Text, Margin = new Thickness(0, 0, gap, gap),
        Child = new TextBlock
        {
            Text = "+" + more.ToString(CultureInfo.InvariantCulture), FontFamily = TileChrome.Mono,
            FontSize = size > 40 ? 16 : 11, Foreground = WidgetTheme.Popup, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        },
    };

    private static Border AddCircle(double size, double gap) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), BorderBrush = WidgetTheme.Dash, BorderThickness = new Thickness(1.5),
        Margin = new Thickness(0, 0, gap, gap),
        Child = new TextBlock { Text = "＋", FontSize = size > 40 ? 22 : 13, Foreground = WidgetTheme.Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
    };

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
