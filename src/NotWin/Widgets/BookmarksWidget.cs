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
/// URL bookmarks folder (user 2026-12-05): like the app folder, but holding web shortcuts. The card shows the sites'
/// favicons, the folder's name and how many links it holds; a click opens a popup with each bookmark (favicon + name) —
/// click one to open it in the default browser, right-click → Remove, ＋ → an add form (name + URL). Favicons are fetched
/// online and cached (<see cref="FaviconCache"/>); sites with none show a letter tile. URLs are never logged.
/// </summary>
public sealed class BookmarksWidget : IDesktopWidget
{
    public const int PerRow = 4;
    private readonly FaviconCache _favicons;
    private readonly Action<WidgetConfig> _save;
    private readonly Action<string> _open;
    private WidgetConfig _config;
    private RectI _screen;
    private FolderPopup? _popup;
    private BookmarkEditor? _editor;

    public BookmarksWidget(WidgetConfig? config, FaviconCache favicons, Action<WidgetConfig> save, Action<string> open)
    {
        _favicons = favicons;
        _save = save;
        _open = open;
        _config = config ?? new WidgetConfig();
    }

    public WidgetKind Kind => WidgetKind.Bookmarks;
    public event Action? CardChanged;

    public void Configure(WidgetConfig? config) => _config = config ?? new WidgetConfig();
    public void Placed(RectI screen, RectI monitor) => _screen = screen;

    private IReadOnlyList<string> Links => _config.Links ?? [];
    private IReadOnlyList<Bookmark> Items => Bookmarks.Parse(Links);

    // "Peek + name" like the app folder, with the sites' names under their icons at 2×2.
    public FrameworkElement Build(WidgetSize size)
    {
        var items = Items;
        var name = string.IsNullOrWhiteSpace(_config.Title) ? "Links" : _config.Title.Trim();
        var f = PeekFace.Build(size, name, "Add links", items.Count, (i, r) => PeekFace.Chip(r, FaviconFace(items[i], r * 1.2)), i => items[i].Name);
        f.MouseLeftButtonUp += (_, e) => { e.Handled = true; FolderWidget.Guard(Open); };
        return f;
    }

    // A grid of the first letter (fallback) with the favicon image on top; the image is loaded asynchronously.
    private Grid FaviconFace(Bookmark bm, double icon)
    {
        var letter = new TextBlock
        {
            Text = Initial(bm.Name), FontFamily = TileChrome.Mono, FontSize = icon * 0.72, Foreground = WidgetTheme.Text,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var image = new Image { Width = icon, Height = icon, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        LoadFavicon(image, bm.Url);
        return new Grid { Children = { letter, image } };
    }

    private async void LoadFavicon(Image image, string url)
    {
        try
        {
            if (await _favicons.GetAsync(url) is not { } icon) return; // resumes on the UI thread (caller is UI)
            image.Source = icon;
            if (image.Parent is Grid face && face.Children[0] is TextBlock letter) letter.Visibility = Visibility.Collapsed; // icons are see-through
        }
        catch (Exception e) { Log.Info($"favicon apply failed: {e.GetType().Name}"); }
    }

    private static string Initial(string name) =>
        name.Length > 0 ? name[..1].ToUpperInvariant() : "?";

    private void Open()
    {
        _popup?.CloseIfOpen();
        var content = new StackPanel { Children = { PopupContent() } };
        _popup = FolderPopup.Show(content, _screen);
    }

    // Bookmark tiles (favicon + name), four per row, then the ＋ tile that opens the add form.
    private FrameworkElement PopupContent()
    {
        var tiles = new List<FrameworkElement>();
        foreach (var raw in Links)
            if (Bookmarks.TryParse(raw, out var bm)) tiles.Add(BookmarkTile(raw, bm));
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

    private FrameworkElement BookmarkTile(string raw, Bookmark bm)
    {
        var chip = new Border
        {
            Width = 48, Height = 48, CornerRadius = new CornerRadius(24), Background = WidgetTheme.Hover, ClipToBounds = true,
            Child = FaviconFace(bm, 30),
        };
        var name = new TextBlock
        {
            Text = bm.Name, FontFamily = TileChrome.Mono, FontSize = 10, Foreground = WidgetTheme.Soft,
            TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 64, Margin = new Thickness(0, 5, 0, 0),
        };
        var tile = new Border
        {
            Width = 72, Padding = new Thickness(4, 8, 4, 8), CornerRadius = new CornerRadius(14), Background = Brushes.Transparent, Cursor = Cursors.Hand,
            ToolTip = bm.Url,
            Child = new StackPanel { Children = { chip, name } },
        };
        tile.MouseEnter += (_, _) => tile.Background = WidgetTheme.Hover;
        tile.MouseLeave += (_, _) => tile.Background = Brushes.Transparent;
        tile.MouseLeftButtonUp += (_, e) => { e.Handled = true; FolderWidget.Guard(() => Launch(bm.Url)); };
        tile.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            FolderWidget.Guard(() =>
            {
                if (DockWindowNative.GetCursorPos() is not { } c) return;
                var (mon, _) = DockWindowNative.GetPrimaryMonitor();
                new DockPopup([new PopupRow("Remove bookmark", () => FolderWidget.Guard(() => Remove(raw)))]).ShowAbove(0, c.X, c.Y - 4, mon);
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
        tile.MouseLeftButtonUp += (_, e) => { e.Handled = true; FolderWidget.Guard(AddBookmark); };
        return tile;
    }

    private void Launch(string url)
    {
        _popup?.CloseIfOpen();
        FolderWidget.Guard(() => _open(url));
    }

    private void Remove(string raw)
    {
        _config = _config with { Links = Bookmarks.Remove(Links, raw) };
        _save(_config);
        CardChanged?.Invoke();
        if (_popup is not null) { _popup.CloseIfOpen(); Open(); } // reopen so the popup reflects the removal
    }

    private void AddBookmark()
    {
        _popup?.CloseIfOpen();
        _editor?.CloseIfOpen();
        _editor = BookmarkEditor.Show(_screen, (name, url) =>
        {
            _config = _config with { Links = Bookmarks.Add(Links, name, url) };
            _save(_config);
            CardChanged?.Invoke();
        });
    }

    public void Dispose()
    {
        _popup?.CloseIfOpen();
        _editor?.CloseIfOpen();
    }
}

/// <summary>The add-bookmark form: a name and a URL, then Add. Invalid URLs flag the field red; a valid one is saved.</summary>
public sealed class BookmarkEditor : WidgetPopupWindow
{
    private readonly Action<string, string> _pick;
    private readonly TextBox _name;
    private readonly TextBox _url;
    private readonly Border _urlBox;

    private BookmarkEditor(Action<string, string> pick)
    {
        _pick = pick;
        _name = Field("Name");
        _url = Field("example.com");
        _url.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Commit(); } };
        _name.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _url.Focus(); } };
        _urlBox = Rounded(_url);

        var add = new Border
        {
            Background = TileChrome.Text, CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 7, 14, 7),
            Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0),
            Child = new TextBlock { Text = "Add", FontFamily = TileChrome.Font, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = TileChrome.Dark },
        };
        add.MouseLeftButtonUp += (_, e) => { e.Handled = true; Commit(); };

        Content = new Border
        {
            Background = WidgetTheme.Popup, BorderBrush = WidgetTheme.Edge, BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(20), Padding = new Thickness(16), Width = 300,
            Child = new StackPanel
            {
                Children =
                {
                    Caption("NAME"), Rounded(_name),
                    Caption("URL", top: 12), _urlBox,
                    add,
                },
            },
        };
    }

    public static BookmarkEditor Show(RectI anchor, Action<string, string> pick)
    {
        var editor = new BookmarkEditor(pick);
        editor.ShowNear(anchor);
        editor._url.Focus();
        return editor;
    }

    private void Commit()
    {
        if (Bookmarks.Normalize(_url.Text) is not { } url)
        {
            _urlBox.BorderBrush = TileChrome.Red; // not a usable URL: flag and wait
            _urlBox.BorderThickness = new Thickness(1.5);
            return;
        }
        FolderWidget.Guard(() => _pick(_name.Text, url));
        CloseIfOpen();
    }

    private static TextBox Field(string hint) => new()
    {
        FontFamily = TileChrome.Font, FontSize = 14, Foreground = WidgetTheme.Text, CaretBrush = WidgetTheme.Text,
        Background = WidgetTheme.Hover, BorderThickness = new Thickness(0), Padding = new Thickness(12, 8, 12, 8), ToolTip = hint,
    };

    private static Border Rounded(UIElement child) =>
        new() { CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = child };

    private static TextBlock Caption(string text, double top = 0)
    {
        var t = WidgetTheme.Label(text);
        t.Margin = new Thickness(4, top, 0, 6);
        return t;
    }
}
