using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using NotWin.Core;
using NotWin.Native;

namespace NotWin.Widgets;

/// <summary>
/// One desktop widget's window: a per-pixel-transparent child <see cref="HwndSource"/> of the desktop icon view (SHELLDLL_DefView),
/// so it sits on the desktop layer (spec §7) and never shows in Alt+Tab (spike D.4). A small surface per widget keeps
/// redraws cheap. When Explorer restarts, the desktop and with it this child window are destroyed: <see cref="Lost"/>
/// fires and <see cref="Attach"/> builds a fresh window on the new desktop.
/// </summary>
public sealed class WidgetHost : IDisposable
{
    private readonly FrameworkElement _content;
    private HwndSource? _source;
    private nint _host;
    private RectI _rect;
    private bool _disposed;

    public WidgetHost(FrameworkElement content) => _content = content;

    /// <summary>The widget's window was destroyed with the desktop (Explorer restart).</summary>
    public event Action? Lost;

    /// <summary>The monitor's DPI changed (WM_DPICHANGED_AFTERPARENT): sizes and positions must be recomputed.</summary>
    public event Action? DpiChanged;

    public nint Hwnd => _source?.Handle ?? 0;

    public FrameworkElement Content => _content;

    /// <summary>True while the window exists and is a child of <paramref name="host"/>.</summary>
    public bool IsAttachedTo(nint host) => _source is not null && DesktopAttach.IsAlive(Hwnd) && DesktopAttach.ParentOf(Hwnd) == host;

    /// <summary>
    /// Physical px the window reaches past the rectangle it is given, on each side (the hover lift's room). Set before
    /// <see cref="Attach"/>.
    /// </summary>
    public int Room { get; set; }

    private RectI Window(RectI r) => new(r.Left - Room, r.Top - Room, r.Right + Room, r.Bottom + Room);

    /// <summary>Creates the window under <paramref name="host"/> if needed and places it at <paramref name="screen"/> (physical px).</summary>
    public void Attach(nint host, RectI screen)
    {
        if (_disposed || host == 0) return;
        _rect = Window(screen);
        if (!IsAttachedTo(host))
        {
            Destroy();
            _host = host;
            Create();
        }
        DesktopAttach.Place(Hwnd, _host, _rect);
    }

    /// <summary>Moves / resizes (physical px) without changing the z-order.</summary>
    public void Place(RectI screen)
    {
        _rect = Window(screen);
        if (_source is not null && DesktopAttach.IsAlive(Hwnd)) DesktopAttach.Place(Hwnd, _host, _rect, raise: false);
    }

    /// <summary>Brings this widget above the other widgets (dragging in edit mode).</summary>
    public void Raise() { if (_source is not null) DesktopAttach.Place(Hwnd, _host, _rect, raise: true); }

    private void Create()
    {
        var r = DesktopAttach.ToHost(_host, _rect);
        var p = new HwndSourceParameters("NotWin.Widget", Math.Max(1, r.Right - r.Left), Math.Max(1, r.Bottom - r.Top))
        {
            ParentWindow = _host,
            PositionX = r.Left,
            PositionY = r.Top,
            WindowStyle = DesktopAttach.ChildStyle(DesktopAttach.WsVisible | DesktopAttach.WsClipSiblings),
            ExtendedWindowStyle = DesktopAttach.ChildExStyle(0),
            UsesPerPixelTransparency = true,
        };
        _source = new HwndSource(p) { RootVisual = _content };
        _source.CompositionTarget.BackgroundColor = Colors.Transparent;
        _source.AddHook(Hook);
        _source.Disposed += OnDisposed;
    }

    private nint Hook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == 0x02E3) Application.Current?.Dispatcher.BeginInvoke(() => DpiChanged?.Invoke());
        return 0;
    }

    private void OnDisposed(object? sender, EventArgs e)
    {
        if (!ReferenceEquals(sender, _source)) return;
        _source = null;
        if (!_disposed) Lost?.Invoke();
    }

    private void Destroy()
    {
        var s = _source;
        _source = null;
        if (s is null) return;
        s.Disposed -= OnDisposed;
        s.RootVisual = null;
        s.Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Destroy();
    }
}
