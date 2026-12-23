using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NotWin.Core;
using NotWin.Core.Snap;
using NotWin.Native;
using NotWin.Shell;
using NotWin.Theme;

namespace NotWin.Snap;

/// <summary>
/// A window dragged to the notch: the layouts come down under it, the place under the pointer is shown on the screen,
/// and letting go puts the window there. Nothing runs while no window is dragged. UI thread.
/// </summary>
internal sealed class WindowSnapper : IDisposable
{
    private const double Under = 58, Space = 8; // below the screen's top, and around a placed window
    private readonly MouseEdgeHook _mouse;
    private readonly Func<bool> _on;
    private readonly Action<bool> _dragging;
    private readonly WindowDragHook _hook;
    private nint _window;
    private bool _known, _moving;
    private SnapReach? _reach;
    private SnapView? _view;
    private Window? _picker, _ghost;
    private RectI _place, _screen;
    private double _unit = 1;

    /// <param name="dragging">True while the picker is there: the notch must not open under the pointer.</param>
    public WindowSnapper(MouseEdgeHook mouse, Func<bool> on, Action<bool> dragging)
    {
        (_mouse, _on, _dragging) = (mouse, on, dragging);
        _hook = new(Start, End);
        Log.Info($"window drag hook installed={_hook.Installed}");
    }

    private void Start(nint window)
    {
        Close();
        if (!_on()) return;
        (_window, _known, _moving) = (window, false, false);
        (_screen, var dpi) = DockWindowNative.GetPrimaryMonitor();
        _unit = dpi / 96.0;
        _reach = new(_unit);
        _mouse.Moved += Moved;
    }

    private void Moved(PointI p)
    {
        if (_window == 0 || _reach is not { } reach) return;
        var was = reach.Open;
        if (!reach.Moved(p, (_screen.Left + _screen.Right) / 2, _screen.Top, _place)) { if (was) Hide(); return; }
        if (!_known) (_known, _moving) = (true, WindowSnapNative.IsMoving(_window, p));
        if (!_moving) { reach.End(); return; }
        if (!was) Show();
        if (_view is not { } view || !view.Point(new((p.X - _place.Left) / _unit, (p.Y - _place.Top) / _unit))) return;
        Ghost(view.Picked is { } z ? Target(z) : null);
    }
    private void Show()
    {
        Look.Light = Widgets.WidgetTheme.Light;
        _dragging(true);
        var view = _view = new SnapView(SnapLayouts.For((_screen.Right - _screen.Left) / _unit, (_screen.Bottom - _screen.Top) / _unit));
        view.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        var (w, h) = ((int)Math.Ceiling(view.DesiredSize.Width * _unit), (int)Math.Ceiling(view.DesiredSize.Height * _unit));
        var (left, top) = ((_screen.Left + _screen.Right - w) / 2, _screen.Top + (int)(Under * _unit));
        _place = new(left, top, left + w, top + h);
        _ghost = Cover("NotWin snap place", new Border { CornerRadius = new(14), Background = Look.Of(Look.Light ? 0x40101010u : 0x33FFFFFFu), BorderBrush = Theme.Accent.Fill, BorderThickness = new(2), Opacity = 0 }, null);
        _picker = Cover("NotWin snap layouts", view, _place);
        var slide = new TranslateTransform(0, -14);
        view.RenderTransform = slide;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        view.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
    }

    // Seen but never touched: the mouse stays with the dragged window.
    private static Window Cover(string title, UIElement content, RectI? at)
    {
        var w = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Left = -32000, Top = -32000, Width = 10, Height = 10,
            AllowsTransparency = true, Background = Brushes.Transparent, IsHitTestVisible = false, Title = title, Content = content,
        };
        w.SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(w).Handle;
            DockWindowNative.AddExStyle(h, 0x08000000 | 0x80 | 0x20); // no-activate, tool window, clicks go through
            if (at is { } r) DockWindowNative.PlaceTopmost(h, r);
        };
        w.Show();
        return w;
    }

    private RectI Target(SnapZone z) => SnapLayouts.Place(z, WindowSnapNative.WorkArea(new((_screen.Left + _screen.Right) / 2, (_screen.Top + _screen.Bottom) / 2)), (int)Math.Round(Space * _unit));

    private void Ghost(RectI? to)
    {
        if (_ghost is not { Content: Border card } ghost) return;
        if (to is { } r)
        {
            DockWindowNative.PlaceTopmost(new WindowInteropHelper(ghost).Handle, r);
            if (_picker is { } p) DockWindowNative.PlaceTopmost(new WindowInteropHelper(p).Handle, _place); // stays above it
        }
        card.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(to is null ? 0 : 1, TimeSpan.FromMilliseconds(110)));
    }

    private void End(nint window)
    {
        var to = window == _window && _view?.Picked is { } z ? Target(z) : (RectI?)null;
        // Esc ends the drag with the button still down: then nothing is placed.
        var held = DockWindowNative.AnyMouseButtonDown();
        Close();
        if (to is not { } place || held) return;
        // Off this thread: a program that hangs would hold the whole shell. A moment later, so its own end of the drag is done.
        _ = Task.Run(async () =>
        {
            await Task.Delay(30).ConfigureAwait(false);
            var done = WindowSnapNative.Place(window, place);
            Log.Info($"window snapped to {place.Right - place.Left}x{place.Bottom - place.Top}: {(done ? "ok" : "refused")}");
        });
    }

    private void Hide()
    {
        if (_picker is null) return;
        _picker.Close();
        _ghost?.Close();
        (_picker, _ghost, _view, _place) = (null, null, null, default);
        _dragging(false);
    }

    private void Close()
    {
        _mouse.Moved -= Moved;
        _window = 0;
        _reach = null;
        Hide();
    }

    public void Dispose()
    {
        _hook.Dispose();
        Close();
    }
}
