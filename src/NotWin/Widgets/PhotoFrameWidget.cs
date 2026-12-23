using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using NotWin.Core;
using NotWin.Core.Widgets;
using NotWin.Native;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// Photo frame (Plan 5b design §5.3, redesigned 2026-12-22): a slideshow of the user's own photos (copies made by
/// <see cref="PhotoStore"/>), edge to edge, or in a circle inside a dotted ring that shows how far the slideshow is. From
/// 2×2 a square frame shows page dots, the 3×3 also the day the photo was taken when the photo says. Empty: a dashed
/// outline, a dot camera and "ADD PHOTOS" that opens the file picker. With photos: every 60 s a 600 ms crossfade to the
/// next (only the current and next photo are decoded, at the widget's on-screen width); a click opens the manage popup
/// (thumbnails with ✕, ＋ to add more, 24 at most). Paused while a full-screen app is in front.
/// </summary>
public sealed class PhotoFrameWidget : IDesktopWidget
{
    private static Brush DashBrush => WidgetTheme.Dash;
    private readonly string _id;
    private readonly PhotoStore _store;
    private readonly Action<WidgetConfig> _save;
    private readonly DispatcherTimer _next = new() { Interval = TimeSpan.FromSeconds(60) };
    private WidgetConfig _config;
    private static readonly Brush Pill = TileChrome.FrozenArgb(0x99, 0, 0, 0), PillDim = TileChrome.Frozen(0xBD, 0xBD, 0xBD);
    private Grid? _host;
    private Border? _over; // the page dots, date and ring: drawn again when the photo changes
    private WidgetSize _size = new(2, 2);
    private Image? _front, _back;
    private int _index;
    private int _decodeWidth = 400;
    private bool _paused;
    private RectI _screen;
    private PhotoManagePopup? _popup;
    private bool _removed, _disposed, _importing;

    public PhotoFrameWidget(string id, WidgetConfig? config, PhotoStore store, Action<WidgetConfig> save)
    {
        _id = id;
        _store = store;
        _save = save;
        _config = config ?? new WidgetConfig();
        _next.Tick += (_, _) => Advance();
    }

    public WidgetKind Kind => WidgetKind.Photo;

    private IReadOnlyList<string> Photos => _config.Photos ?? [];
    private bool Circle => _config.Shape == "circle";

    public void Configure(WidgetConfig? config) => _config = config ?? new WidgetConfig();

    /// <summary>A circle frame draws its own round card (user, 2026-11-20), so no square card goes around it.</summary>
    public bool Bare => Circle;

    public FrameworkElement Build(WidgetSize size)
    {
        _size = size;
        _host = new Theme.PlateGrid { Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(Circle ? -1.5 : -17.5) }; // the whole tile
        System.Windows.Automation.AutomationProperties.SetName(_host, "Photos");
        _host.MouseLeftButtonUp += (_, e) => { e.Handled = true; PhotoManagePopup.Guard(OnClick); };
        Fill();
        if (!Circle) return _host;
        // The normal card (the theme's colour and edge), but round (frame sizes are always square).
        return new Border
        {
            Background = WidgetTheme.Card, BorderBrush = WidgetTheme.Edge, BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(size.PxW / 2.0), Child = _host,
        };
    }

    public void Placed(RectI screen, RectI monitor)
    {
        _screen = screen;
        var width = Math.Max(64, screen.Right - screen.Left);
        if (Math.Abs(width - _decodeWidth) > 8)
        {
            _decodeWidth = width;
            Fill();
        }
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        UpdateTimer();
    }

    public void Removed()
    {
        _removed = true;
        _store.Delete(_id);
    }

    private void Fill()
    {
        if (_host is null) return;
        _host.Children.Clear();
        _over = null;
        _front = _back = null;
        if (Photos.Count == 0)
        {
            _host.Children.Add(EmptyState());
            UpdateTimer();
            return;
        }
        _index = Math.Clamp(_index, 0, Photos.Count - 1);
        _back = new Image { Stretch = Stretch.UniformToFill, Opacity = 0 };
        _front = new Image { Stretch = Stretch.UniformToFill, Source = Load(Photos[_index]) };
        var photos = new Grid { Children = { _front, _back } };
        // In a circle the photo leaves room for the ring; a single photo has none and is larger.
        if (Circle) photos.Width = photos.Height = _size.PxW - 2 * (Photos.Count < 2 ? 10 : _size.W == 1 ? 17 : 24);
        photos.SizeChanged += (_, _) => photos.Clip = ClipFor(photos.ActualWidth, photos.ActualHeight);
        _host.Children.Add(photos);
        _over = new Border { IsHitTestVisible = false };
        _host.Children.Add(_over);
        DrawOver();
        UpdateTimer();
    }

    private Geometry ClipFor(double w, double h)
    {
        if (!Circle) return new RectangleGeometry(new Rect(0, 0, w, h), 26, 26);
        var d = Math.Min(w, h);
        return new EllipseGeometry(new Point(w / 2, h / 2), d / 2, d / 2);
    }

    private void DrawOver()
    {
        if (_over is null) return;
        var f = Face.Bare(_size);
        int n = Photos.Count, w = _size.PxW;
        if (Circle)
        {
            var c = w / 2.0;
            if (n > 1)
                f.Ring(c, c, c - (_size.W == 1 ? 9 : 12), _size.W == 1 ? 40 : 60, _size.W == 1 ? 2.4 : 3.4,
                    (int)Math.Round((_index + 1.0) / n * (_size.W == 1 ? 40 : 60)), head: TileChrome.Accent);
        }
        else if (_size.W >= 2)
        {
            if (_size.W >= 3)
            {
                if (_store.TakenOn(_id, Photos[_index]) is { } day)
                    f.Pill(day.ToString("d MMM yyyy", CultureInfo.InvariantCulture).ToUpperInvariant(), 18, w - 48, 30, 13, Pill, Brushes.White, At.Start, TileChrome.Mono);
                Pager(f, n, w - 18, w - 33, At.End);
            }
            else Pager(f, n, w / 2.0, w - 22, At.Middle);
        }
        _over.Child = f;
    }

    // A dot per photo on a dark pill, the shown one larger; "9/24" when they would not fit.
    private void Pager(Face f, int n, double x, double y, At at)
    {
        if (n < 2) return;
        if (n > 10)
        {
            f.Pill(string.Create(CultureInfo.InvariantCulture, $"{_index + 1}/{n}"), x, y - 11, 22, 11, Pill, Brushes.White, at, TileChrome.Mono);
            return;
        }
        var width = n * 12 + 10.0;
        var left = at == At.End ? x - width : x - width / 2;
        f.Box(left, y - 9, width, 18, 9, Pill);
        for (var i = 0; i < n; i++) f.Dot(left + 11 + i * 12, y, i == _index ? 6.8 : 4.8, i == _index ? Brushes.White : PillDim);
    }

    private FrameworkElement EmptyState()
    {
        Shape outline = Circle
            ? new Ellipse { Stroke = DashBrush, StrokeThickness = 1.5, StrokeDashArray = [4, 4] }
            : new Rectangle { Stroke = DashBrush, StrokeThickness = 1.5, StrokeDashArray = [4, 4], RadiusX = 14, RadiusY = 14 };
        var label = WidgetTheme.Label("Add photos");
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.Margin = new Thickness(0, 10, 0, 0);
        var center = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Children = { new DotArtView { Rows = DotArt.Rows("camera"), Dot = _size.W == 1 ? 3 : 5, Gap = _size.W == 1 ? 1.2 : 2, Fill = WidgetTheme.Text, HorizontalAlignment = HorizontalAlignment.Center }, label },
        };
        return new Grid { Margin = new Thickness(17.5), Children = { outline, center } };
    }

    /// <summary>
    /// The frame now shows this photo (its full path): the Lucent wallpaper takes its colours from it (Plan 13 follow-up).
    /// </summary>
    public event Action<string>? PhotoShown;

    private ImageSource? Load(string name)
    {
        try
        {
            var path = _store.PhotoPath(_id, name);
            if (path is null) return null;
            if (!File.Exists(path)) return null;
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(path);
            image.CacheOption = BitmapCacheOption.OnLoad; // no file lock, and the file can be deleted later
            image.DecodePixelWidth = _decodeWidth;
            image.EndInit();
            image.Freeze();
            PhotoShown?.Invoke(path);
            return image;
        }
        catch (Exception e)
        {
            Log.Info($"a frame photo could not be shown: {e.GetType().Name}"); // no paths in the log
            return null;
        }
    }

    private void UpdateTimer()
    {
        if (Photos.Count > 1 && !_paused && !_disposed && _host is not null) _next.Start();
        else _next.Stop();
    }

    // 600 ms crossfade: the next photo fades in on top, then becomes the front.
    private void Advance()
    {
        if (_front is null || _back is null || Photos.Count < 2) return;
        _index = PhotoList.Next(_index, Photos.Count);
        var back = _back;
        var front = _front;
        back.Source = Load(Photos[_index]);
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600));
        fade.Completed += (_, _) =>
        {
            front.Source = back.Source;
            back.BeginAnimation(UIElement.OpacityProperty, null);
            back.Opacity = 0;
            back.Source = null; // only the current photo stays decoded
        };
        back.BeginAnimation(UIElement.OpacityProperty, fade);
        DrawOver();
    }

    private void OnClick()
    {
        if (Photos.Count == 0) { _ = PickAndAddAsync(); return; }
        _popup?.CloseIfOpen();
        _popup = PhotoManagePopup.Show(_store, _id, Photos, _screen, remove: RemovePhoto, add: () => _ = PickAndAddAsync());
    }

    private async Task PickAndAddAsync()
    {
        if (_disposed) return; // the frame went while the picker was being opened
        try
        {
            var room = PhotoList.Max - Photos.Count;
            if (room <= 0) return;
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Multiselect = true, Title = "Add photos",
                Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp;*.heic;*.heif|All files|*.*",
            };
            if (dialog.ShowDialog() != true || dialog.FileNames.Length == 0) return;
            await AddFilesAsync(dialog.FileNames);
        }
        catch (Exception e) { Log.Info($"adding photos failed: {e.GetType().Name}"); }
    }

    /// <summary>Copies the files into this frame and shows them (the file picker's second half; public for tests).</summary>
    public async Task AddFilesAsync(IReadOnlyList<string> files)
    {
        var room = PhotoList.Max - Photos.Count;
        if (room <= 0 || _importing || _disposed) return;
        _importing = true;
        (IReadOnlyList<string> added, int skipped) result;
        try { result = await _store.ImportAsync(_id, files, room); }
        finally { _importing = false; }
        var (added, skipped) = result;
        if (_removed) { _store.Delete(_id); return; } // the frame went (✕) while copying: leave nothing behind
        if (_disposed) return;
        Log.Info($"photo frame: {added.Count} added, {skipped} skipped");
        if (added.Count == 0) return;
        _config = _config with { Photos = [.. Photos, .. added] };
        _save(_config);
        Fill();
        _popup?.Refresh(Photos);
    }

    private void RemovePhoto(string name)
    {
        _store.Remove(_id, name);
        _config = _config with { Photos = Photos.Where(p => p != name).ToList() };
        _save(_config);
        Fill();
        if (Photos.Count == 0) _popup?.CloseIfOpen();
        else _popup?.Refresh(Photos);
    }

    public void Dispose()
    {
        _disposed = true;
        _next.Stop();
        _popup?.CloseIfOpen();
    }
}

/// <summary>The photo frame's manage popup: a grid of thumbnails (✕ removes one) and a ＋ tile; closes on a click outside or Esc.</summary>
public sealed class PhotoManagePopup : Window
{
    private readonly PhotoStore _store;
    private readonly string _frameId;
    private readonly Action<string> _remove;
    private readonly Action _add;
    private readonly WrapPanel _grid = new() { MaxWidth = 4 * 84 };
    private readonly TextBlock _note = WidgetTheme.Label("");
    private bool _closed;

    private PhotoManagePopup(PhotoStore store, string frameId, Action<string> remove, Action add)
    {
        NotWin.Theme.Motion.Smooth(this); // quick pop in, quicker fade out (Plan 13 follow-up)
        _store = store;
        _frameId = frameId;
        _remove = remove;
        _add = add;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        NotWin.Theme.Plate.SetKeys(this, true); // Tab and Enter work in it
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        _note.Margin = new Thickness(6, 8, 0, 0);
        Content = new Border
        {
            Background = WidgetTheme.Popup, BorderBrush = WidgetTheme.Edge, BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(20), Padding = new Thickness(10),
            Child = new StackPanel { Children = { _grid, _note } },
        };
        Deactivated += (_, _) => CloseIfOpen();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) CloseIfOpen(); };
    }

    public static PhotoManagePopup Show(PhotoStore store, string frameId, IReadOnlyList<string> photos, RectI widget, Action<string> remove, Action add)
    {
        var popup = new PhotoManagePopup(store, frameId, remove, add) { Opacity = 0, Left = widget.Left, Top = widget.Top };
        popup.Refresh(photos);
        popup.Show();
        popup.UpdateLayout();
        var scale = VisualTreeHelper.GetDpi(popup).DpiScaleX;
        var w = (int)Math.Ceiling(popup.ActualWidth * scale);
        var h = (int)Math.Ceiling(popup.ActualHeight * scale);
        var gap = (int)Math.Round(10 * scale);
        // Right of the widget; on its left when there is no room.
        var (mon, _) = DockWindowNative.GetPrimaryMonitor();
        var left = widget.Right + gap + w <= mon.Right ? widget.Right + gap : Math.Max(mon.Left, widget.Left - gap - w);
        var top = Math.Clamp(widget.Top, mon.Top, Math.Max(mon.Top, mon.Bottom - h));
        DockWindowNative.PlaceTopmost(new WindowInteropHelper(popup).Handle, new RectI(left, top, left + w, top + h));
        popup.Opacity = 1;
        popup.Activate();
        return popup;
    }

    public void Refresh(IReadOnlyList<string> photos)
    {
        _grid.Children.Clear();
        foreach (var name in photos) _grid.Children.Add(Thumb(name));
        if (photos.Count < PhotoList.Max) _grid.Children.Add(AddTile());
        _note.Text = photos.Count >= PhotoList.Max ? $"{PhotoList.Max} MAX" : "";
        _note.Visibility = photos.Count >= PhotoList.Max ? Visibility.Visible : Visibility.Collapsed;
    }

    private FrameworkElement Thumb(string name)
    {
        ImageSource? source = null;
        try
        {
            var path = _store.ThumbPath(_frameId, name);
            if (path is not null && File.Exists(path))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(path);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 144;
                bmp.EndInit();
                bmp.Freeze();
                source = bmp;
            }
        }
        catch (Exception e) { Log.Info($"a frame thumbnail could not be shown: {e.GetType().Name}"); }
        var image = new Border
        {
            Width = 72, Height = 72, CornerRadius = new CornerRadius(10), ClipToBounds = true,
            Background = new ImageBrush(source) { Stretch = Stretch.UniformToFill },
        };
        var close = new Border
        {
            Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = WidgetTheme.Popup,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 3, 0),
            Cursor = Cursors.Hand,
            Child = new TextBlock { Text = "✕", FontSize = 11, Foreground = WidgetTheme.Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        close.MouseLeftButtonUp += (_, e) => { e.Handled = true; Guard(() => _remove(name)); };
        return new Grid { Margin = new Thickness(6), Children = { image, close } };
    }

    private FrameworkElement AddTile()
    {
        var tile = new Border
        {
            Width = 72, Height = 72, CornerRadius = new CornerRadius(10), Margin = new Thickness(6), Cursor = Cursors.Hand,
            BorderBrush = WidgetTheme.Dash, BorderThickness = new Thickness(1.5), Background = Brushes.Transparent,
            Child = new TextBlock { Text = "＋", FontSize = 26, Foreground = WidgetTheme.Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        tile.MouseLeftButtonUp += (_, e) => { e.Handled = true; RequestAdd(); };
        return tile;
    }

    /// <summary>
    /// The ＋ tile (user report 2026-11-21): the popup closes first and the file picker opens afterwards. Opened on top
    /// of the popup, the picker took the focus, the popup closed itself and pulled the picker down with it.
    /// </summary>
    public void RequestAdd()
    {
        // Gone at once (no fade): a fading popup would still pull the file picker down with it.
        if (!_closed)
        {
            _closed = true;
            Dispatcher.BeginInvoke(() => NotWin.Theme.Motion.CloseNow(this));
        }
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => Guard(_add));
    }

    internal static void Guard(Action a)
    {
        try { a(); }
        catch (Exception e) { Log.Info($"photo frame action failed: {e.GetType().Name}"); } // never crash the shell, no paths
    }

    public void CloseIfOpen()
    {
        if (_closed) return;
        _closed = true;
        Dispatcher.BeginInvoke(() => { try { Close(); } catch (InvalidOperationException) { } });
    }
}
