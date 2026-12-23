using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core.Files;
using NotWin.Files.Shell;

namespace NotWin.Files.Ui;

/// <summary>
/// The scrolling file area. Only tiles in view exist as elements, so a folder of ten thousand opens as fast as one of ten.
/// It owns selecting, the rubber band, dragging out and dropping in; what a command does is the view's business.
/// </summary>
internal sealed class FilePane : Grid
{
    public const double Rim = 6; // room for a selection outline at the edges
    private const double Ahead = 260; // drawn beyond the edges, so scrolling never shows a gap
    private readonly Canvas _canvas = new() { Background = Look.Clear, Focusable = false, VerticalAlignment = VerticalAlignment.Top, Margin = new(Rim, Rim, 0, 0) };
    private readonly Border _band = new() { Background = Look.Band, BorderBrush = Look.Dim, BorderThickness = new(1), CornerRadius = new(6), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly Dictionary<int, TileView> _live = []; // by place in the layout
    private readonly Dictionary<string, double> _aspects = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _edge;
    private IReadOnlyList<FileEntry> _entries = [];
    private FileLayout _layout = FileLayout.Build([], FileView.List, false, 600, default);
    private FolderLook _look = new(FileView.List, FileSort.Name, false);
    private bool _fullNames, _where;
    private DateTime _now;
    private int _generation;
    private Point? _bandFrom, _pressed;
    private Point _mouse;
    private int _collapseTo = -1;
    private HashSet<string>? _bandKeeps;
    private TileView? _aimed;
    private TextBox? _rename;

    public ScrollViewer Scroll { get; }
    public FileSelection Selection { get; set; } = new();
    public IReadOnlyList<FileEntry> Entries => _entries;
    public FileLayout Layout => _layout;

    /// <summary>Paths waiting to be moved (cut): drawn faint.</summary>
    public Func<string, bool> IsCut { get; set; } = _ => false;

    /// <summary>The folder a drop on empty space goes to; null: nowhere (the bin, search results).</summary>
    public Func<string?> Here { get; init; } = () => null;

    public event Action? SelectionChanged;
    public event Action<FileEntry>? Opened;
    public event Action<FileEntry>? OpenedInTab;
    public event Action<Point>? MenuWanted;
    public event Action<IReadOnlyList<string>, string, bool>? Dropped;
    public Func<bool> CanDrag { get; init; } = () => true;

    public FilePane()
    {
        Focusable = true;
        FocusVisualStyle = null;
        Background = Look.Clear;
        Scroll = Look.Scroller(_canvas);
        Scroll.ScrollChanged += (_, _) => Fill();
        Children.Add(Scroll);
        SizeChanged += (_, e) => { if (e.WidthChanged) Relayout(); else Fill(); };
        _canvas.Children.Add(_band);
        System.Windows.Controls.Panel.SetZIndex(_band, 5);
        AllowDrop = true;
        _edge = new() { Interval = TimeSpan.FromMilliseconds(20) };
        _edge.Tick += (_, _) => ScrollAtEdge();
        Unloaded += (_, _) => _edge.Stop();
    }

    private double Wide => Math.Max(200, ActualWidth - 16 - Rim); // the scroll bar's lane

    public void Show(IReadOnlyList<FileEntry> entries, FolderLook look, bool fullNames, bool where, DateTime now, double? scrollTo = null)
    {
        EndRename(false);
        (_entries, _look, _fullNames, _where, _now) = (entries, look, fullNames, where, now);
        Selection.Keep(entries);
        _generation++;
        Relayout();
        if (scrollTo is { } y) { Scroll.UpdateLayout(); Scroll.ScrollToVerticalOffset(y); }
        if (look.View == FileView.Gallery) LearnShapes(_generation);
    }

    private void Relayout()
    {
        _layout = FileLayout.Build(_entries, _look.View, _look.Sort == FileSort.Date, Wide, _now, e => _aspects.GetValueOrDefault(e.Path, 1.5));
        _canvas.Height = _layout.Height + 110; // the dock floats over the end
        foreach (var t in _live.Values) { t.Live = false; _canvas.Children.Remove(t); }
        _live.Clear();
        Fill();
    }

    private void Fill()
    {
        double top = Scroll.VerticalOffset, bottom = top + Math.Max(Scroll.ViewportHeight, ActualHeight);
        var want = new HashSet<int>();
        foreach (var (i, tile) in InView(top - Ahead, bottom + Ahead))
        {
            want.Add(i);
            if (_live.ContainsKey(i)) continue;
            var v = Tiles.Make(tile, tile.Index < 0 ? null : _entries[tile.Index], _now, _fullNames, _where);
            Canvas.SetLeft(v, tile.X); Canvas.SetTop(v, tile.Y);
            _live[i] = v;
            _canvas.Children.Add(v);
            Paint(v);
        }
        foreach (var i in _live.Keys.Where(i => !want.Contains(i)).ToList())
        {
            _live[i].Live = false;
            _canvas.Children.Remove(_live[i]);
            _live.Remove(i);
        }
    }

    private IEnumerable<(int, FileTile)> InView(double top, double bottom)
    {
        // The layout hands tiles over in order, so their places are found by walking on from the first.
        var at = 0;
        foreach (var t in _layout.In(0, top, double.MaxValue, bottom))
        {
            if (at == 0) at = PlaceOf(t);
            while (_layout.Tiles[at] != t) at++;
            yield return (at, t);
        }
    }

    private int PlaceOf(FileTile t)
    {
        int lo = 0, hi = _layout.Tiles.Count - 1;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (_layout.Tiles[mid].Y < t.Y - 0.01) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    private void Paint(TileView v)
    {
        if (v.Entry is not { } e) return;
        v.OnPick?.Invoke(Selection.Has(e.Path));
        v.Opacity = IsCut(e.Path) ? 0.45 : 1;
        System.Windows.Controls.Panel.SetZIndex(v, Selection.Has(e.Path) ? 1 : 0);
    }

    public void Repaint()
    {
        foreach (var v in _live.Values) Paint(v);
    }

    private void Changed()
    {
        Repaint();
        SelectionChanged?.Invoke();
    }

    // Photos keep their own shape in the gallery: read from each header, and laid out again a few times at most.
    private void LearnShapes(int generation)
    {
        var unknown = _entries.Where(e => e.IsPhoto && !_aspects.ContainsKey(e.Path)).ToList();
        if (unknown.Count == 0) return;
        _ = Task.Run(() =>
        {
            var found = new List<(string, double)>();
            var last = Environment.TickCount64;
            void Hand()
            {
                var batch = found;
                found = [];
                last = Environment.TickCount64;
                Dispatcher.BeginInvoke(() =>
                {
                    foreach (var (p, a) in batch) _aspects[p] = a;
                    if (generation == _generation && _rename is null) Relayout();
                });
            }
            foreach (var e in unknown)
            {
                if (generation != Volatile.Read(ref _generation)) return;
                found.Add((e.Path, Thumbs.Pixels(e) is var (w, h) && h > 0 ? (double)w / h : 1.5));
                if (Environment.TickCount64 - last > 400) Hand();
            }
            Hand();
        });
    }

    public void SelectAll() { Selection.Set(_entries.Select(e => e.Path)); Changed(); }
    public void SelectNone() { Selection.Clear(); Changed(); }

    /// <summary>Selects these and scrolls to the first.</summary>
    public void Select(IReadOnlyList<string> paths)
    {
        Selection.Set(paths.Where(p => FileSelection.IndexOf(_entries, p) >= 0));
        Changed();
        if (Selection.Focus is { } f) Reveal(FileSelection.IndexOf(_entries, f));
    }

    private void Reveal(int index)
    {
        if (_layout.Of(index) is not { } t) return;
        var view = Math.Max(Scroll.ViewportHeight, 100);
        if (t.Y < Scroll.VerticalOffset) Scroll.ScrollToVerticalOffset(t.Y - 8);
        else if (t.Bottom > Scroll.VerticalOffset + view - 90) Scroll.ScrollToVerticalOffset(t.Bottom - view + 96);
    }

    public void Go(Step step, bool shift)
    {
        if (_entries.Count == 0) return;
        var at = Selection.Focus is { } f ? FileSelection.IndexOf(_entries, f) : -1;
        Pick(at < 0 ? _layout.Tiles.First(t => t.Index >= 0).Index : _layout.Move(at, step), shift);
    }

    public void Go(int index, bool shift = false)
    {
        if (_entries.Count > 0) Pick(Math.Clamp(index, 0, _entries.Count - 1), shift);
    }

    /// <summary>A screenful up or down.</summary>
    public void Page(bool down, bool shift)
    {
        var at = Math.Max(0, Selection.Focus is { } f ? FileSelection.IndexOf(_entries, f) : 0);
        if (_layout.Of(at) is not { } from) return;
        var goal = from.Y + (down ? 1 : -1) * Math.Max(100, Scroll.ViewportHeight - 100);
        var best = _layout.Tiles.Where(t => t.Index >= 0).MinBy(t => Math.Abs(t.Y - goal) + Math.Abs(t.X - from.X) / 1000);
        Pick(best.Index, shift);
    }

    private void Pick(int index, bool shift)
    {
        Selection.Click(_entries, index, false, shift);
        Changed();
        Reveal(index);
    }

    /// <summary>Goes to the next name starting with what was typed.</summary>
    public void Type(string typed)
    {
        var from = Selection.Focus is { } f ? FileSelection.IndexOf(_entries, f) : -1;
        for (var n = typed.Length > 1 ? 0 : 1; n <= _entries.Count; n++)
        {
            var i = (Math.Max(from, 0) + (from < 0 ? n - 1 : n)) % Math.Max(1, _entries.Count);
            if (i < 0 || i >= _entries.Count || !_entries[i].Name.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase)) continue;
            Pick(i, false);
            return;
        }
    }

    // ---- mouse

    private int IndexAt(Point p) => _layout.At(p.X, p.Y)?.Index ?? -1;
    private static bool Ctrl => Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
    private static bool Shift => Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

    private bool InScrollBar(MouseEventArgs e) => e.GetPosition(this).X > ActualWidth - 14 && Scroll.ComputedVerticalScrollBarVisibility == Visibility.Visible;

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        if (InScrollBar(e) || _rename?.IsMouseOver == true) return;
        EndRename(true);
        Focus();
        var p = e.GetPosition(_canvas);
        var i = IndexAt(p);
        _collapseTo = -1;
        if (i < 0)
        {
            _bandKeeps = Ctrl || Shift ? [.. Selection.Of(_entries).Select(x => x.Path)] : [];
            if (!Ctrl && !Shift && Selection.Count > 0) SelectNone();
            _bandFrom = p;
            CaptureMouse();
            e.Handled = true;
            return;
        }
        if (e.ClickCount == 2 && !Ctrl && !Shift) { _pressed = null; Opened?.Invoke(_entries[i]); e.Handled = true; return; }
        // Already selected: a drag may follow, so the others are let go only when the button comes up.
        if (Selection.Has(_entries[i].Path) && !Ctrl && !Shift) _collapseTo = i;
        else { Selection.Click(_entries, i, Ctrl, Shift); Changed(); }
        _pressed = e.GetPosition(this);
        e.Handled = true;
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        _mouse = e.GetPosition(this);
        if (e.LeftButton != MouseButtonState.Pressed) { _pressed = null; return; }
        if (_bandFrom is not null) { Band(); _edge.Start(); return; }
        if (_pressed is not { } from || !CanDrag() || Selection.Count == 0) return;
        if (Math.Abs(_mouse.X - from.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(_mouse.Y - from.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _pressed = null;
        _collapseTo = -1;
        try { DragDrop.DoDragDrop(this, FileClipboard.Data([.. Selection.Of(_entries).Select(x => x.Path)], null), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); }
        catch (System.Runtime.InteropServices.COMException x) { Log.Error("files: drag failed", x); }
    }

    private void Band()
    {
        if (_bandFrom is not { } a) return;
        var b = TranslatePoint(_mouse, _canvas);
        var r = new Rect(a, b);
        r.Intersect(new Rect(0, 0, Math.Max(1, _canvas.ActualWidth), Math.Max(1, _canvas.ActualHeight)));
        if (r.IsEmpty) return;
        _band.Visibility = r.Width > 3 || r.Height > 3 ? Visibility.Visible : Visibility.Collapsed;
        Canvas.SetLeft(_band, r.X); Canvas.SetTop(_band, r.Y);
        _band.Width = r.Width; _band.Height = r.Height;
        if (_band.Visibility != Visibility.Visible) return;
        Selection.Set(_bandKeeps!.Union(_layout.In(r.Left, r.Top, r.Right, r.Bottom).Where(t => t.Index >= 0).Select(t => _entries[t.Index].Path)));
        Changed();
    }

    private void ScrollAtEdge()
    {
        if (_bandFrom is null) { _edge.Stop(); return; }
        var by = _mouse.Y < 24 ? _mouse.Y - 24 : _mouse.Y > ActualHeight - 24 ? _mouse.Y - ActualHeight + 24 : 0;
        if (by == 0) return;
        Scroll.ScrollToVerticalOffset(Scroll.VerticalOffset + by * 0.6);
        Band();
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        if (_collapseTo >= 0 && _collapseTo < _entries.Count && _pressed is not null) { Selection.Click(_entries, _collapseTo, false, false); Changed(); }
        _collapseTo = -1;
        _pressed = null;
        EndBand();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); EndBand(); }

    private void EndBand()
    {
        if (_bandFrom is null) return;
        _bandFrom = null;
        _band.Visibility = Visibility.Collapsed;
        _edge.Stop();
        ReleaseMouseCapture();
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        if (e.ChangedButton == MouseButton.Middle && IndexAt(e.GetPosition(_canvas)) is >= 0 and var i && _entries[i].IsFolder) { OpenedInTab?.Invoke(_entries[i]); e.Handled = true; }
    }

    protected override void OnPreviewMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseRightButtonDown(e);
        if (InScrollBar(e)) return;
        EndRename(true);
        Focus();
        var i = IndexAt(e.GetPosition(_canvas));
        if (i < 0) { if (Selection.Count > 0) SelectNone(); }
        else if (!Selection.Has(_entries[i].Path)) { Selection.Click(_entries, i, false, false); Changed(); }
        e.Handled = true;
    }

    protected override void OnPreviewMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseRightButtonUp(e);
        if (!InScrollBar(e)) { MenuWanted?.Invoke(e.GetPosition(this)); e.Handled = true; }
    }

    /// <summary>Where a menu opened by key goes: at the focused tile.</summary>
    public Point MenuPoint()
    {
        if (Selection.Focus is { } f && _layout.Of(FileSelection.IndexOf(_entries, f)) is { } t)
            return new(Math.Min(t.X + 60, ActualWidth - 20), Math.Clamp(t.Y + 30 - Scroll.VerticalOffset, 10, ActualHeight - 20));
        return new(40, 40);
    }

    // ---- dropping in

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        var (folder, tile) = Target(e);
        Aim(tile);
        e.Effects = folder is null ? DragDropEffects.None : FileClipboard.Effect(e, folder);
        e.Handled = true;
    }

    protected override void OnDragLeave(DragEventArgs e) { base.OnDragLeave(e); Aim(null); }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        var (folder, _) = Target(e);
        Aim(null);
        e.Handled = true;
        if (folder is null || FileClipboard.Paths(e.Data) is not { Count: > 0 } paths) { e.Effects = DragDropEffects.None; return; }
        var effect = FileClipboard.Effect(e, folder);
        // "Move" back to the source would make it delete the files a second time: we move them ourselves.
        e.Effects = effect == DragDropEffects.Move ? DragDropEffects.None : effect;
        if (effect != DragDropEffects.None) Dropped?.Invoke(paths, folder, effect == DragDropEffects.Move);
    }

    private (string? Folder, TileView? Tile) Target(DragEventArgs e)
    {
        if (Here() is null) return (null, null);
        var i = IndexAt(e.GetPosition(_canvas));
        if (i >= 0 && _entries[i].IsFolder && !(FileClipboard.Paths(e.Data)?.Contains(_entries[i].Path, StringComparer.OrdinalIgnoreCase) ?? false))
            return (_entries[i].Path, _live.Values.FirstOrDefault(v => v.Entry == _entries[i]));
        return (Here(), null);
    }

    private void Aim(TileView? tile)
    {
        if (_aimed == tile) return;
        _aimed?.OnAim?.Invoke(false);
        _aimed = tile;
        tile?.OnAim?.Invoke(true);
    }

    // ---- renaming in place

    private Action<string>? _renamed;

    public void Rename(FileEntry e, Action<string> done)
    {
        EndRename(false);
        var index = FileSelection.IndexOf(_entries, e.Path);
        Reveal(index);
        Scroll.UpdateLayout();
        Fill();
        if (_live.Values.FirstOrDefault(v => v.Entry == e) is not { } v) return;
        var box = Look.Field(14);
        box.Text = e.Name;
        box.Background = Look.Float;
        box.BorderBrush = Look.Text;
        box.BorderThickness = new(1.5);
        box.Padding = new(8, 0, 8, 0);
        box.Resources[typeof(System.Windows.Controls.Border)] = new Style(typeof(System.Windows.Controls.Border)) { Setters = { new Setter(Border.CornerRadiusProperty, new CornerRadius(10)) } };
        box.Width = v.NameAt.Width; box.Height = v.NameAt.Height;
        Canvas.SetLeft(box, Canvas.GetLeft(v) + v.NameAt.X); Canvas.SetTop(box, Canvas.GetTop(v) + v.NameAt.Y);
        System.Windows.Controls.Panel.SetZIndex(box, 10);
        _canvas.Children.Add(box);
        (_rename, _renamed) = (box, done);
        box.Focus();
        box.Select(0, e.IsFolder ? e.Name.Length : e.Title.Length);
        box.PreviewKeyDown += (_, k) =>
        {
            if (k.Key is not (Key.Enter or Key.Escape)) return;
            k.Handled = true;
            EndRename(k.Key == Key.Enter);
            Focus();
        };
        box.LostKeyboardFocus += (_, _) => EndRename(true);
    }

    public bool Renaming => _rename is not null;

    private void EndRename(bool keep)
    {
        if (_rename is not { } box) return;
        var done = _renamed;
        (_rename, _renamed) = (null, null);
        _canvas.Children.Remove(box);
        if (keep) done?.Invoke(box.Text.Trim());
    }
}

/// <summary>Files on the clipboard and in drags, in the form every Windows program understands.</summary>
internal static class FileClipboard
{
    private const string DropEffect = "Preferred DropEffect", ShellItems = "Shell IDList Array";

    // Files on a phone: in the drag under way, and on the clipboard for as long as it still holds them (told by its number).
    private static IReadOnlyList<string>? s_drag;
    private static (IReadOnlyList<string> Paths, bool Cut, uint Number)? s_copied;
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    private static IReadOnlyList<string>? PhoneOnClipboard => s_copied is { } p && p.Number == GetClipboardSequenceNumber() ? p.Paths : null;

    /// <param name="cut">Null: a drag.</param>
    public static DataObject Data(IReadOnlyList<string> paths, bool? cut)
    {
        var phone = paths.Any(Places.IsPhone);
        if (cut is null) s_drag = phone ? paths : null;
        // Windows' own form of files without a path. What is in it is known here, so it is not read back.
        if (phone) return new DataObject(ShellMenu.DataOf(paths));
        var d = new DataObject();
        var list = new System.Collections.Specialized.StringCollection();
        list.AddRange([.. paths]);
        d.SetFileDropList(list);
        if (cut is { } c) d.SetData(DropEffect, new System.IO.MemoryStream(BitConverter.GetBytes(c ? 2 : 5)));
        return d;
    }

    public static bool Put(IReadOnlyList<string> paths, bool cut)
    {
        try
        {
            var phone = paths.Any(Places.IsPhone);
            Clipboard.SetDataObject(Data(paths, cut), !phone);
            s_copied = phone ? (paths, cut, GetClipboardSequenceNumber()) : null;
            return true;
        }
        catch (System.Runtime.InteropServices.COMException) { return false; } // another program is holding it
    }

    public static bool Has
    {
        get
        {
            try { return PhoneOnClipboard is not null || Clipboard.ContainsFileDropList(); }
            catch (System.Runtime.InteropServices.COMException) { return false; }
        }
    }

    public static (IReadOnlyList<string> Paths, bool Cut)? Take()
    {
        try
        {
            if (PhoneOnClipboard is { } phone) return (phone, s_copied!.Value.Cut);
            if (Clipboard.GetDataObject() is not { } d || Paths(d) is not { Count: > 0 } paths) return null;
            var cut = d.GetData(DropEffect) is System.IO.MemoryStream s && s.ReadByte() is > 0 and var b && (b & 2) != 0;
            return (paths, cut);
        }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }

    public static void Clear()
    {
        try { Clipboard.Clear(); }
        catch (System.Runtime.InteropServices.COMException) { }
    }

    public static IReadOnlyList<string>? Paths(IDataObject d)
    {
        try { return d.GetData(DataFormats.FileDrop) as string[] ?? (d.GetDataPresent(ShellItems) ? s_drag : null); }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }

    /// <summary>As in Explorer: a move on the same drive, a copy to another one; Ctrl copies and Shift moves.</summary>
    public static DragDropEffects Effect(DragEventArgs e, string folder)
    {
        if (Paths(e.Data) is not { Count: > 0 } paths) return DragDropEffects.None;
        var ctrl = e.KeyStates.HasFlag(DragDropKeyStates.ControlKey);
        var shift = e.KeyStates.HasFlag(DragDropKeyStates.ShiftKey);
        var phone = Places.IsPhone(folder) || paths.Any(Places.IsPhone); // over a cable a move is a copy and a delete: only when asked for
        var same = !phone && string.Equals(System.IO.Path.GetPathRoot(paths[0]), System.IO.Path.GetPathRoot(folder), StringComparison.OrdinalIgnoreCase);
        var want = ctrl ? DragDropEffects.Copy : shift || same ? DragDropEffects.Move : DragDropEffects.Copy;
        if (!e.AllowedEffects.HasFlag(want)) want = DragDropEffects.Copy;
        if (!e.AllowedEffects.HasFlag(want)) return DragDropEffects.None;
        return Transfers.Refusal(paths, folder, want == DragDropEffects.Move, p => Places.IsPhone(p) || System.IO.Directory.Exists(p)) is null ? want : DragDropEffects.None;
    }
}
