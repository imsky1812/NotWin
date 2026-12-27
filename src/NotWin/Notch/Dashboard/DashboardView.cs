using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using NotWin.Core.Notch;

namespace NotWin.Notch.Dashboard;

/// <summary>
/// The open notch's content (mockup <c>.l-open</c>, <c>.ngrid</c>, <c>.nfoot</c>): tiles of 84 DIP cells with 10 DIP
/// gaps on 8 columns, packed densely; footer with ✎ Edit on the left and page dots on the right. An overlay (clipboard
/// list, notes editor) can replace the grid. Height = grid + 28 padding + 26 footer (mockup <c>fitN</c>).
/// Pages slide in from the side they come from (280 ms); in edit mode tiles can be dragged onto another tile (swap),
/// onto blank space (moves there and takes the size that fits) or onto a page dot (moves to that page).
/// </summary>
public sealed class DashboardView : IDisposable
{
    public const double Cell = 84, Gap = 10, Pad = 14, FooterHeight = 26;
    public const double Width = Pad * 2 + GridPacker.Columns * Cell + (GridPacker.Columns - 1) * Gap; // 770

    private readonly Func<TileKind, ITileView> _factory;
    private readonly Dictionary<TileKind, ITileView> _views = [];
    private static readonly KeySpline Ease = new(0.2, 0.8, 0.2, 1);
    private static readonly double GridWidth = GridPacker.Columns * Cell + (GridPacker.Columns - 1) * Gap;
    private Canvas _grid = new();
    private readonly Grid _viewport = new() { ClipToBounds = true, VerticalAlignment = VerticalAlignment.Top };
    private readonly Canvas _dragLayer = new() { IsHitTestVisible = false };
    private readonly List<(Rect Rect, int Index)> _rects = [];
    private readonly List<(FrameworkElement Hit, int Page)> _dotHits = [];
    private int _dragIndex = -1;
    private Point _dragFrom;
    private FrameworkElement? _dragEl;
    private Border? _ghost, _hint;
    private bool _dragging;
    private readonly Border _overlay = new() { Visibility = Visibility.Collapsed };
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _editLabel;
    private readonly FrameworkElement _editIcon;
    private readonly StackPanel _edit;
    private readonly TextBlock _hideLabel;
    private readonly Path _hideGlyph;
    private readonly StackPanel _hide;
    private bool _autoHide;
    private DashboardLayout _layout = DashboardLayout.Default;
    private int _page;
    private bool _editing, _open;
    private int _overlayRows;

    public DashboardView(Func<TileKind, ITileView> factory)
    {
        _factory = factory;
        _editIcon = DashChrome.Icon("pencil", 14, DashChrome.Dim);
        _editIcon.Margin = new Thickness(0, 0, 6, 0);
        _editLabel = new TextBlock
        {
            Text = "EDIT", FontFamily = DashChrome.Mono, FontSize = 11, Foreground = DashChrome.Dim, VerticalAlignment = VerticalAlignment.Center,
        };
        _edit = new Theme.PlateRow
        {
            Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Cursor = Cursors.Hand,
            Children = { _editIcon, _editLabel },
        };
        _edit.MouseLeftButtonUp += (_, e) => { e.Handled = true; EditToggled?.Invoke(); };

        // "Hide notch" toggle (user 2026-12-19): a caret + label beside Edit. Caret up = HIDE (turn auto-hide on),
        // caret down = SHOW (back to always-on). The controller owns the state; SetAutoHide keeps the look in step.
        _hideGlyph = new Path { StrokeThickness = 1.6, Stroke = DashChrome.Dim, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        _hideLabel = new TextBlock { FontFamily = DashChrome.Mono, FontSize = 11, Foreground = DashChrome.Dim, VerticalAlignment = VerticalAlignment.Center };
        _hide = new Theme.PlateRow
        {
            Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Cursor = Cursors.Hand,
            Margin = new Thickness(16, 0, 0, 0), Children = { _hideGlyph, _hideLabel },
        };
        _hide.MouseLeftButtonUp += (_, e) => { e.Handled = true; HideToggled?.Invoke(); };
        SetAutoHide(false);

        var footer = new DockPanel { Margin = new Thickness(4, 10, 4, 0), Height = FooterHeight - 10, LastChildFill = false };
        // Settings: a small gear in the corner (user 2026-12-27; a right-click on the notch opened it before).
        var gear = new Theme.PlateRow
        {
            Background = Brushes.Transparent, Cursor = Cursors.Hand, Width = 24, Margin = new Thickness(8, 0, -4, 0),
            Children = { Theme.Look.Icon("gear", 16, DashChrome.Dim, line: 1.8) },
        };
        System.Windows.Automation.AutomationProperties.SetName(gear, "NotWin settings");
        gear.MouseLeftButtonUp += (_, e) => { e.Handled = true; SettingsClicked?.Invoke(); };
        DockPanel.SetDock(gear, System.Windows.Controls.Dock.Right);
        footer.Children.Add(gear);
        DockPanel.SetDock(_dots, System.Windows.Controls.Dock.Right);
        footer.Children.Add(_dots);
        footer.Children.Add(_edit);
        footer.Children.Add(_hide);

        // Pages: a two-finger sideways swipe (Swipe), the dots. The vertical wheel no longer pages (user 2026-11-19).
        _viewport.Children.Add(_grid);
        var content = new Grid { Children = { _viewport, _overlay, _dragLayer } };
        var root = new DockPanel { Margin = new Thickness(Pad, Pad, Pad, 0), Background = Brushes.Transparent };
        DockPanel.SetDock(footer, System.Windows.Controls.Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(content);
        // A drag is a nicety: any failure in it ends the drag and is logged, never the shell (live crash 2026-11-19).
        root.MouseMove += (_, e) => Guarded(() => DragMove(e));
        root.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (_dragging) { e.Handled = true; Guarded(() => Drop(e.GetPosition(_viewport))); }
            EndDrag();
        };
        root.LostMouseCapture += (_, _) => { if (_dragging) EndDrag(); };
        Root = root;
        CaptureForDrag = () => Root.CaptureMouse();
    }

    public FrameworkElement Root { get; }

    public event Action<int>? PageRequested;
    public event Action? EditToggled;

    /// <summary>The gear in the corner was clicked.</summary>
    public event Action? SettingsClicked;

    /// <summary>The "hide notch" button was clicked (toggles auto-hide).</summary>
    public event Action? HideToggled;

    /// <summary>Reflects the current auto-hide setting on the footer button: caret up + HIDE when off, caret down + SHOW when on.</summary>
    public void SetAutoHide(bool on)
    {
        _autoHide = on;
        _hideGlyph.Data = Geometry.Parse(on ? "M 0 0 L 5 5 L 10 0" : "M 0 5 L 5 0 L 10 5");
        _hideLabel.Text = on ? "SHOW" : "HIDE";
        System.Windows.Automation.AutomationProperties.SetName(_hide, on ? "Keep the notch in view" : "Hide the notch by itself");
    }

    /// <summary>Edit mode: tile <c>a</c> was dropped on tile <c>b</c>.</summary>
    public event Action<int, int>? SwapRequested;

    /// <summary>Edit mode: the tile was dropped on blank space.</summary>
    public event Action<int>? MoveToSpaceRequested;

    /// <summary>Edit mode: the tile was dropped on another page's dot.</summary>
    public event Action<int, int>? MoveToPageRequested;

    /// <summary>A sideways two-finger swipe (or tilt wheel): +1 next page, -1 previous.</summary>
    public void Swipe(int direction)
    {
        if (OverlayOpen || _dragging || _layout.Pages.Count < 2) return;
        var next = Math.Clamp(_page + Math.Sign(direction), 0, _layout.Pages.Count - 1);
        if (next != _page) PageRequested?.Invoke(next);
    }

    public int Page => _page;
    public DashboardLayout Layout => _layout;
    public bool OverlayOpen => _overlay.Visibility == Visibility.Visible;

    /// <summary>Pill height for the current content (grid or overlay).</summary>
    public double Height
    {
        get
        {
            var rows = OverlayOpen ? _overlayRows : Math.Max(1, GridPacker.Rows(Sizes()));
            return Pad + rows * Cell + (rows - 1) * Gap + FooterHeight + Pad;
        }
    }

    /// <summary>
    /// The cached view for <paramref name="kind"/>. A tile that fails to construct becomes a placeholder: one broken tile
    /// (e.g. bad cached data) must never take the shell down on hover (final review #5).
    /// </summary>
    public ITileView View(TileKind kind)
    {
        if (_views.TryGetValue(kind, out var v)) return v;
        try { v = _factory(kind); }
        catch (Exception e)
        {
            Log.Error($"notch tile {kind} failed to start", e);
            v = new PlaceholderTile(kind);
        }
        _views[kind] = v;
        return v;
    }

    private FrameworkElement BuildSafe(TileSpec spec)
    {
        try { return View(spec.Kind).Build(spec.Size); }
        catch (Exception e)
        {
            Log.Error($"notch tile {spec.Kind} failed to draw", e);
            return new PlaceholderTile(spec.Kind).Build(spec.Size);
        }
    }

    private void Safe(TileKind kind, Action<ITileView> act)
    {
        try { act(View(kind)); }
        catch (Exception e) { Log.Error($"notch tile {kind} failed", e); }
    }

    public int PageOf(TileKind kind)
    {
        for (var p = 0; p < _layout.Pages.Count; p++)
            if (_layout.Pages[p].Any(t => t.Kind == kind)) return p;
        return -1;
    }

    /// <summary>Lays out <paramref name="page"/>. Tiles leaving the screen get Closed, tiles arriving get Opened.</summary>
    public void Show(DashboardLayout layout, int page, bool editing)
    {
        var before = Visible().ToHashSet();
        var oldPage = _page;
        _layout = layout;
        _page = Math.Clamp(page, 0, layout.Pages.Count - 1);
        _editing = editing;
        EndDrag();
        // Nothing changed since the last build (same tiles and sizes, page, edit mode and theme): keep the built page.
        // Tiles keep themselves current through their own events and Opened() (Plan 13 follow-up: "optimise the tiles").
        var key = RenderKey();
        if (key != _renderedKey || _grid is null)
        {
            _renderedKey = key;
            Render(_open && _page != oldPage ? Math.Sign(_page - oldPage) : 0);
        }
        if (_open) Switch(before, Visible().ToHashSet());
    }

    private string? _renderedKey;

    private string RenderKey() =>
        string.Join("|", _layout.Pages.Select(p => string.Join(",", p.Select(t => $"{t.Kind}:{t.Size}"))))
        + $"#{_page}#{_editing}#{NotWin.Theme.ShellTheme.Light}";

    /// <summary>The notch opened or closed: starts/stops the visible tiles.</summary>
    public void SetOpen(bool open)
    {
        if (open == _open) return;
        _open = open;
        foreach (var k in Visible()) Safe(k, v => { if (open) v.Opened(); else v.Closed(); });
        if (!open) CloseOverlay();
        // Opening: the tiles fade up in a quick stagger (18 ms apart, at most 8 steps), while the notch grows.
        if (open && _grid is not null)
            for (var i = 0; i < _grid.Children.Count; i++)
                if (_grid.Children[i] is UIElement tile) NotWin.Theme.Motion.PopIn(tile, 0.94, 8, NotWin.Theme.Motion.Stagger(i));
    }

    /// <summary>Replaces the grid with <paramref name="content"/> (<paramref name="rows"/> cells tall) until <see cref="CloseOverlay"/>.</summary>
    public void ShowOverlay(FrameworkElement content, int rows = 2)
    {
        _overlayRows = rows;
        _overlay.Child = content;
        _overlay.Height = rows * Cell + (rows - 1) * Gap;
        _overlay.Visibility = Visibility.Visible;
        _viewport.Visibility = Visibility.Hidden;
        OverlayChanged?.Invoke();
    }

    public void CloseOverlay()
    {
        if (!OverlayOpen) return;
        _overlay.Child = null;
        _overlay.Visibility = Visibility.Collapsed;
        _viewport.Visibility = Visibility.Visible;
        OverlayChanged?.Invoke();
    }

    /// <summary>The overlay opened or closed (the pill height changes).</summary>
    public event Action? OverlayChanged;

    /// <summary>Raised after every render with each tile's element and its index on the page (edit mode decorates them).</summary>
    public event Action<FrameworkElement, int>? TilePlaced;

    private IEnumerable<TileKind> Visible() =>
        _layout.Pages.Count == 0 ? [] : _layout.Pages[Math.Clamp(_page, 0, _layout.Pages.Count - 1)].Select(t => t.Kind);

    private void Switch(HashSet<TileKind> before, HashSet<TileKind> after)
    {
        foreach (var k in before.Except(after)) Safe(k, v => v.Closed());
        foreach (var k in after.Except(before)) Safe(k, v => v.Opened());
    }

    private void Render(int direction = 0)
    {
        var old = _grid;
        _grid = new Canvas();
        _rects.Clear();
        var tiles = _layout.Pages[_page];
        var sizes = Sizes();
        var placed = GridPacker.Pack(sizes);
        var rows = 0;
        for (var i = 0; i < sizes.Count; i++)
        {
            var (w, h) = TileRules.Cells(sizes[i]);
            FrameworkElement el;
            if (i < tiles.Count)
            {
                el = BuildSafe(tiles[i]);
                if (_editing) el = Decorate(el, i, tiles[i]);
                else NotWin.Theme.Motion.Hover(el); // lifts a little under the pointer, dips when pressed
                _rects.Add((new Rect(placed[i].Col * (Cell + Gap), placed[i].Row * (Cell + Gap), w * Cell + (w - 1) * Gap, h * Cell + (h - 1) * Gap), i));
            }
            else el = AddTile();
            el.Width = w * Cell + (w - 1) * Gap;
            el.Height = h * Cell + (h - 1) * Gap;
            Canvas.SetLeft(el, placed[i].Col * (Cell + Gap));
            Canvas.SetTop(el, placed[i].Row * (Cell + Gap));
            _grid.Children.Add(el);
            if (i < tiles.Count) TilePlaced?.Invoke(el, i);
            rows = Math.Max(rows, placed[i].Row + h);
        }
        rows = Math.Max(1, rows);
        _grid.Width = GridWidth;
        _grid.Height = rows * Cell + (rows - 1) * Gap;
        _viewport.Children.Add(_grid);
        if (direction == 0) _viewport.Children.Remove(old);
        else Slide(old, _grid, direction);
        RenderFooter();
    }

    // The old page leaves towards one side while the new one arrives from the other (220 ms ease; quicker in Plan 13).
    private void Slide(Canvas old, Canvas fresh, int direction)
    {
        var shift = GridWidth + Gap * 2;
        var outT = new TranslateTransform();
        var inT = new TranslateTransform(direction * shift, 0);
        old.RenderTransform = outT;
        fresh.RenderTransform = inT;
        old.IsHitTestVisible = false;
        DoubleAnimationUsingKeyFrames Move(double to) => new()
        {
            KeyFrames = { new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220)), Ease) },
        };
        var leave = Move(-direction * shift);
        leave.Completed += (_, _) => _viewport.Children.Remove(old);
        outT.BeginAnimation(TranslateTransform.XProperty, leave);
        inT.BeginAnimation(TranslateTransform.XProperty, Move(0));
        old.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(160)));
        fresh.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { BeginTime = TimeSpan.FromMilliseconds(30) });
    }

    // ---- edit-mode drag ----

    /// <summary>Captures the mouse for a drag (replaceable so tests can simulate WPF's synchronous MouseMove on capture).</summary>
    public Func<bool> CaptureForDrag { get; set; }

    public bool IsDragging => _dragging;

    private void Guarded(Action act)
    {
        try { act(); }
        catch (Exception ex)
        {
            Log.Error("notch tile drag failed", ex);
            try { EndDrag(); } catch { }
        }
    }

    private void BeginPress(FrameworkElement el, int index, MouseButtonEventArgs e) => PressAt(el, index, e.GetPosition(_viewport));

    private void DragMove(MouseEventArgs e) => DragTo(e.GetPosition(_viewport), e.LeftButton == MouseButtonState.Pressed);

    /// <summary>Edit mode: the left button went down on tile <paramref name="index"/> at <paramref name="p"/> (viewport DIPs).</summary>
    public void PressAt(FrameworkElement el, int index, Point p)
    {
        _dragIndex = index;
        _dragEl = el;
        _dragFrom = p;
    }

    /// <summary>Edit mode: the pointer moved to <paramref name="p"/> (viewport DIPs) with the button held or not.</summary>
    public void DragTo(Point p, bool pressed)
    {
        if (_dragIndex < 0 || _dragEl is null) return;
        if (!pressed) { EndDrag(); return; }
        if (!_dragging)
        {
            if ((p - _dragFrom).Length < 6) return;
            // Everything the move code touches exists BEFORE the capture: CaptureMouse() raises MouseMove synchronously
            // and re-enters here (live crash 2026-11-19).
            _ghost = new Border
            {
                Width = _dragEl.ActualWidth, Height = _dragEl.ActualHeight, Opacity = 0.85, CornerRadius = new CornerRadius(22),
                Background = new VisualBrush(_dragEl) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top },
            };
            _hint = new Border
            {
                BorderBrush = DashChrome.Text, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(22), Visibility = Visibility.Collapsed,
            };
            _dragLayer.Children.Add(_hint);
            _dragLayer.Children.Add(_ghost);
            _dragEl.Opacity = 0.25;
            _dragging = true;
            CaptureForDrag();
            if (!_dragging || _ghost is null || _dragEl is null) return; // the capture's re-entrant move may have ended it
        }
        if (_ghost is null) return;
        var origin = new Point(Canvas.GetLeft(_dragEl), Canvas.GetTop(_dragEl));
        Canvas.SetLeft(_ghost, origin.X + p.X - _dragFrom.X);
        Canvas.SetTop(_ghost, origin.Y + p.Y - _dragFrom.Y);
        ShowHint(TargetAt(p));
    }

    private enum DropKind { None, Swap, Space, Page }

    // What is under the pointer: another tile (swap), another page's dot (move there), blank grid space (move + fit).
    private (DropKind Kind, int Value) TargetAt(Point p)
    {
        foreach (var (hit, page) in _dotHits)
        {
            if (page == _page || !hit.IsVisible) continue;
            // The dots are in the footer, not under the viewport: TransformToVisual (TransformToAncestor throws here).
            var box = hit.TransformToVisual(_viewport).TransformBounds(new Rect(hit.RenderSize));
            box.Inflate(8, 8);
            if (box.Contains(p)) return (DropKind.Page, page);
        }
        foreach (var (rect, index) in _rects)
            if (index != _dragIndex && rect.Contains(p)) return (DropKind.Swap, index);
        var area = new Rect(0, 0, GridWidth, DashboardLayout.MaxRows * (Cell + Gap));
        return area.Contains(p) ? (DropKind.Space, 0) : (DropKind.None, 0);
    }

    private void ShowHint((DropKind Kind, int Value) target)
    {
        if (_hint is null) return;
        if (target.Kind != DropKind.Swap) { _hint.Visibility = Visibility.Collapsed; return; }
        var rect = _rects.First(r => r.Index == target.Value).Rect;
        Canvas.SetLeft(_hint, rect.X);
        Canvas.SetTop(_hint, rect.Y);
        _hint.Width = rect.Width;
        _hint.Height = rect.Height;
        _hint.Visibility = Visibility.Visible;
    }

    private void Drop(Point p)
    {
        var index = _dragIndex;
        var target = TargetAt(p);
        EndDrag();
        switch (target.Kind)
        {
            case DropKind.Swap: SwapRequested?.Invoke(index, target.Value); break;
            case DropKind.Space: MoveToSpaceRequested?.Invoke(index); break;
            case DropKind.Page: MoveToPageRequested?.Invoke(index, target.Value); break;
        }
    }

    private void EndDrag()
    {
        var wasDragging = _dragging;
        _dragging = false;
        _dragIndex = -1;
        if (_dragEl is not null) _dragEl.Opacity = 1;
        _dragEl = null;
        _dragLayer.Children.Clear();
        _ghost = _hint = null;
        if (wasDragging && Root.IsMouseCaptured) Root.ReleaseMouseCapture();
    }

    /// <summary>Edit mode: the size chip on tile <c>index</c> was clicked (cycle its size).</summary>
    public event Action<int>? SizeChipClicked;

    /// <summary>Edit mode: ✕ on tile <c>index</c> was clicked.</summary>
    public event Action<int>? RemoveClicked;

    /// <summary>Edit mode: "＋ Add" was clicked.</summary>
    public event Action? AddClicked;

    // Edit mode (mockup .nediting .t, .nchip, .nx): dashed outline, size chip at the bottom right, red ✕ at the top
    // right; the tile itself ignores clicks while editing.
    private FrameworkElement Decorate(FrameworkElement tile, int index, TileSpec spec)
    {
        tile.IsHitTestVisible = false;
        // A press on the tile body starts a drag (after 6 DIP of movement); chip and ✕ still take plain clicks.
        var radius = tile is System.Windows.Controls.Border { CornerRadius.TopLeft: > 0 } b ? b.CornerRadius.TopLeft : 22; // round tiles stay round
        var outline = new Rectangle
        {
            Stroke = DashChrome.Dim, StrokeThickness = 1.5, StrokeDashArray = [3, 2], RadiusX = radius, RadiusY = radius,
            IsHitTestVisible = false,
        };
        var (cw, ch) = TileRules.Cells(spec.Size);
        var chip = new Border
        {
            Background = DashChrome.Text, CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 3, 8, 3),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(8), Cursor = Cursors.Hand,
            Child = new TextBlock { Text = $"{cw}×{ch} ▸", FontFamily = DashChrome.Mono, FontSize = 11, Foreground = DashChrome.Dark },
        };
        chip.MouseLeftButtonUp += (_, e) => { e.Handled = true; SizeChipClicked?.Invoke(index); };
        System.Windows.Automation.AutomationProperties.SetName(chip, "Change size");
        var x = new Border
        {
            ToolTip = "Remove", Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = DashChrome.Red,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(8), Cursor = Cursors.Hand,
            Child = new TextBlock
            {
                Text = "✕", FontSize = 10, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        x.MouseLeftButtonUp += (_, e) => { e.Handled = true; RemoveClicked?.Invoke(index); };
        var root = new Grid { Background = Brushes.Transparent, Cursor = Cursors.SizeAll, Children = { tile, outline, chip, x } };
        root.PreviewMouseLeftButtonDown += (_, e) => BeginPress(root, index, e);
        return root;
    }

    // "＋ ADD" (mockup .add): a dashed, transparent 1x1 that brings back the first removed tile.
    private FrameworkElement AddTile()
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(new TextBlock
        {
            Text = "＋", FontSize = 18, Foreground = DashChrome.Dim, HorizontalAlignment = HorizontalAlignment.Center,
        });
        var label = DashChrome.Label("Add");
        label.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(label);
        var outline = new Rectangle
        {
            Stroke = DashChrome.Dim, StrokeThickness = 1.5, StrokeDashArray = [3, 2],
            RadiusX = 22, RadiusY = 22, IsHitTestVisible = false,
        };
        var root = new Theme.PlateGrid { Background = Brushes.Transparent, Cursor = Cursors.Hand, Children = { outline, stack } };
        root.MouseLeftButtonUp += (_, e) => { e.Handled = true; AddClicked?.Invoke(); };
        return root;
    }

    // The page's tile sizes, plus a 1x1 "＋ Add" in edit mode when something was removed and it still fits.
    private List<TileSize> Sizes()
    {
        var tiles = _layout.Pages[_page];
        var sizes = tiles.Select(t => t.Size).ToList();
        if (_editing && _layout.CanAddBack(_page)) sizes.Add(TileSize.One); // only when a click would bring one back
        return sizes;
    }

    private void RenderFooter()
    {
        _editLabel.Text = _editing ? "DONE" : "EDIT";
        System.Windows.Automation.AutomationProperties.SetName(_edit, _editing ? "Done" : "Edit the tiles");
        _editLabel.Foreground = _editing ? DashChrome.Text : DashChrome.Dim;
        _dots.Children.Clear();
        _dotHits.Clear();
        for (var p = 0; p < _layout.Pages.Count; p++)
        {
            var page = p;
            var dot = new Ellipse
            {
                Width = p == _page ? 7 : 5, Height = p == _page ? 7 : 5, // red = where you are now
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Fill = p == _page ? DashChrome.Accent : DashChrome.Unlit,
            };
            // A wider transparent hit area: such small dots are hard to click.
            var hit = new Border { Background = Brushes.Transparent, Width = 14, Height = 16, Cursor = Cursors.Hand, Child = dot };
            System.Windows.Automation.AutomationProperties.SetName(hit, $"Page {p + 1}{(p == _page ? ", this one" : "")}");
            hit.MouseLeftButtonUp += (_, e) => { e.Handled = true; PageRequested?.Invoke(page); };
            _dots.Children.Add(hit);
            _dotHits.Add((hit, page));
        }
    }

    public void Dispose()
    {
        foreach (var v in _views.Values) v.Dispose();
        _views.Clear();
    }
}
