using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core;
using NotWin.Core.Launcher;
using NotWin.Core.Switcher;
using NotWin.Dock;
using NotWin.Native;
using NotWin.Theme;

namespace NotWin.Switcher;

/// <summary>
/// Alt+Tab. The windows lie in the order they were used; a quick tap goes straight to the last one without drawing
/// anything, as Windows does. DWM draws the live pictures square and above our content, so a see-through second window
/// on top rounds their corners. Titles are never logged. UI thread.
/// </summary>
internal sealed class WindowSwitcher : IDisposable
{
    private readonly Func<IReadOnlyList<AppWindow>> _windows;
    private readonly Func<AppWindow, string> _name;
    private readonly SwitcherKeys _keys;
    private readonly AppIconCache _icons = new();
    private readonly WindowOrder _order = new();
    private readonly ForegroundChangeHook _front;
    private readonly DispatcherTimer _show = new() { Interval = TimeSpan.FromMilliseconds(110) }, _watch = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly List<(DwmThumbnail Picture, RectI At, RectI? Part)> _live = [];
    private List<SwitchItem> _items = [];
    private int _at;
    private bool _open, _stays;
    private Window? _window, _corners;
    private SwitcherView? _view;
    private ImageSource? _behind;

    public WindowSwitcher(Func<IReadOnlyList<AppWindow>> windows, Func<AppWindow, string> name, SwitcherKeys keys)
    {
        (_windows, _name, _keys) = (windows, name, keys);
        _order.Used(WindowListNative.GetForegroundRoot());
        _front = new ForegroundChangeHook(_ => _order.Used(WindowListNative.GetForegroundRoot()));
        _show.Tick += (_, _) => { _show.Stop(); if (_open) Safe(Show); };
        // Alt let go where no hook sees it (the lock screen): never stay open over everything.
        _watch.Tick += (_, _) => { if (_open && !_stays && !KeyboardHookNative.IsPhysicallyDown(0x12)) Leave(); };
    }

    public void On(SwitchVerdict v)
    {
        if (!_open)
        {
            if (v.Do is not (SwitchDo.Next or SwitchDo.Previous)) return;
            _items = Read();
            (_open, _stays, _at) = (true, v.Stays, 0);
            _show.Start();
            _watch.Start();
        }
        switch (v.Do)
        {
            case SwitchDo.Next or SwitchDo.Right: Go(1); break;
            case SwitchDo.Previous or SwitchDo.Left: Go(-1); break;
            case SwitchDo.Down: Go(2); break;
            case SwitchDo.Up: Go(-2); break;
            case SwitchDo.Pick: if (v.Number <= _items.Count) Take(v.Number - 1); else Leave(); break;
            case SwitchDo.Close: Close(_at); break;
            case SwitchDo.Take: Take(_at); break;
            case SwitchDo.Leave: Leave(); break;
        }
    }

    /// <summary>A window opened or closed.</summary>
    public void WindowsChanged()
    {
        if (!_open) return;
        var picked = _items.ElementAtOrDefault(_at)?.Handle;
        var now = _windows().Select(w => w.Handle).Concat(Own().Select(o => o.Handle)).ToHashSet();
        if (_items.RemoveAll(i => !now.Contains(i.Handle)) == 0) return;
        var at = _items.FindIndex(i => i.Handle == picked);
        _at = at >= 0 ? at : Math.Clamp(_at, 0, Math.Max(0, _items.Count - 1));
        Draw();
    }

    private List<SwitchItem> Read()
    {
        // Those never seen in front yet follow in the order they lie on the screen.
        var lie = WindowListNative.EnumerateAppWindows(0).Select((w, i) => (w.Handle, i)).ToDictionary(x => x.Handle, x => x.i);
        var all = _windows().Select(w => new SwitchItem(w.Handle, _name(w), w.Title, _icons.TryGet(w.AppId, w.ExePath, 96)))
            .Concat(Own()).OrderBy(w => lie.GetValueOrDefault(w.Handle, int.MaxValue)).ToList();
        return [.. _order.Sort(all, w => w.Handle)];
    }

    // NotWin's own windows with a taskbar button (Settings): the tracker leaves them out.
    private static IEnumerable<SwitchItem> Own() => Application.Current?.Windows.OfType<Window>().Where(w => w.ShowInTaskbar && w.IsVisible)
        .Select(w => new SwitchItem(new WindowInteropHelper(w).Handle, "NotWin", w.Title, null)) ?? [];

    private void Go(int by)
    {
        if (_items.Count == 0) return;
        _at = WindowOrder.Step(_at, by, _items.Count);
        Draw();
    }

    private void Take(int index)
    {
        var item = _items.ElementAtOrDefault(index);
        End();
        if (item is null) return;
        if (!WindowListNative.Activate(item.Handle) && !ForegroundNative.Activate(item.Handle)) Log.Info("switcher: Windows refused to bring the window forward");
    }

    private void Close(int index)
    {
        if (_items.ElementAtOrDefault(index) is { } item) WindowListNative.RequestClose(item.Handle); // it may ask to save; it leaves the list once it is gone
    }

    private void Leave() => End();

    private void End()
    {
        _open = _stays = false;
        _keys.Shut();
        _show.Stop();
        _watch.Stop();
        CompositionTarget.Rendering -= Brighten;
        foreach (var l in _live) l.Picture.Dispose();
        _live.Clear();
        _corners?.Close();
        _window?.Close();
        (_corners, _window, _view, _behind) = (null, null, null, null);
    }

    private void Show()
    {
        var (screen, dpi) = DockWindowNative.GetPrimaryMonitor();
        _behind = Backdrop.Take();
        var view = _view = new SwitcherView { Width = (screen.Right - screen.Left) * 96.0 / dpi, Height = (screen.Bottom - screen.Top) * 96.0 / dpi };
        view.Take += Take;
        view.CloseOne += Close;
        view.Leave += Leave;
        view.MouseWheel += (_, e) => Go(e.Delta < 0 ? 1 : -1);
        _window = Cover(false, screen, null);
        _window.Background = _behind is null ? Look.Of(0xFF0B0B0B) : new ImageBrush(_behind);
        _window.Content = view;
        _window.Show();
        _corners = Cover(true, screen, _window);
        _corners.Show();
        _seen = Motion.On ? 0 : 1;
        view.Opacity = _corners.Opacity = _seen;
        Draw();
        if (_seen == 1) return;
        _since.Restart();
        CompositionTarget.Rendering += Brighten;
    }

    private readonly System.Diagnostics.Stopwatch _since = new();
    private double _seen = 1;

    // The panel, Windows' live pictures and their corners come up together, and fast: this is a key that must never feel late.
    private void Brighten(object? sender, EventArgs e)
    {
        _seen = Math.Min(1, _since.Elapsed.TotalMilliseconds / 90);
        if (_view is { } view) view.Opacity = _seen;
        if (_corners is { } corners) corners.Opacity = _seen;
        foreach (var l in _live) l.Picture.Place(l.At, l.Part, (byte)(255 * _seen));
        if (_seen >= 1) CompositionTarget.Rendering -= Brighten;
    }

    private static Window Cover(bool clear, RectI screen, Window? owner)
    {
        var w = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Left = -32000, Top = -32000, Width = 10, Height = 10,
            AllowsTransparency = clear, Background = clear ? Brushes.Transparent : Look.Of(0xFF0B0B0B), IsHitTestVisible = !clear, Title = "NotWin switcher", Owner = owner,
        };
        w.SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(w).Handle;
            DockWindowNative.AddExStyle(h, 0x08000000 | 0x80 | (clear ? 0x20 : 0)); // no-activate, tool window; clicks go through the corners
            DockWindowNative.PlaceTopmost(h, screen);
        };
        return w;
    }

    private void Draw()
    {
        if (_view is not { } view || _window is not { } window || _corners is not { } corners) return;
        foreach (var l in _live) l.Picture.Dispose();
        _live.Clear();
        var h = new WindowInteropHelper(window).Handle;
        view.Draw(_items, _at, w => Shape(h, w));
        window.UpdateLayout();
        var scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
        var cut = new List<(Rect Place, double Radius, bool Ring)>();
        foreach (var slot in view.Slots)
        {
            var to = slot.Place.TransformToAncestor(window);
            var place = to.TransformBounds(new Rect(0, 0, slot.Place.ActualWidth, slot.Place.ActualHeight));
            var zoom = place.Width / Math.Max(1, slot.Place.ActualWidth);
            if (DwmThumbnail.Register(h, slot.Handle) is { } live)
            {
                var (sw, sh) = live.SourceSize;
                if (sw > 200 && sh > 80) // smaller: a minimised window Windows kept no picture of; its icon stays
                {
                    var at = new RectI((int)Math.Round(place.Left * scale), (int)Math.Round(place.Top * scale), (int)Math.Round(place.Right * scale), (int)Math.Round(place.Bottom * scale));
                    RectI? part = slot.Fill ? Crop(sw, sh, place.Width / place.Height) : null;
                    live.Place(at, part, (byte)(255 * _seen));
                    _live.Add((live, at, part));
                }
                else live.Dispose();
            }
            cut.Add((place, slot.Radius * zoom, slot.Ring));
        }
        corners.Content = new Corners(cut, window.Background);
    }

    /// <summary>The part of a window that fills a place of this shape, from its top left: that is where a window is recognised.</summary>
    internal static RectI Crop(int w, int h, double shape) => w > h * shape ? new(0, 0, Math.Max(1, (int)(h * shape)), h) : new(0, 0, w, Math.Max(1, (int)(w / shape)));

    private static (int, int) Shape(nint owner, nint window)
    {
        using var t = DwmThumbnail.Register(owner, window);
        return t?.SourceSize is { W: > 200, H: > 80 } s ? s : (16, 10);
    }

    private static void Safe(Action a)
    {
        try { a(); } catch (Exception e) { Log.Error("switcher failed", e); }
    }

    public void Dispose()
    {
        End();
        _front.Dispose();
    }

    /// <summary>Covers the square corners of the pictures with what is behind the panel, and draws the ring.</summary>
    internal sealed class Corners(IReadOnlyList<(Rect Place, double Radius, bool Ring)> places, Brush behind) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            var all = new Rect(0, 0, ActualWidth, ActualHeight);
            var brush = behind;
            if (behind is ImageBrush i) brush = new ImageBrush(i.ImageSource) { ViewportUnits = BrushMappingMode.Absolute, Viewport = all };
            foreach (var (p, r, ring) in places)
            {
                var outer = p;
                outer.Inflate(1, 1);
                var cut = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(outer), new RectangleGeometry(p, r, r));
                dc.DrawGeometry(brush, null, cut);
                if (!ring) continue;
                var line = p;
                line.Inflate(6, 6);
                dc.DrawRoundedRectangle(null, new Pen(Look.White, 2.2), line, r + 6, r + 6);
            }
        }
    }
}
