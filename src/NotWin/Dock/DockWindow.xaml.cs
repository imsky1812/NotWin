using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using NotWin.Core;
using NotWin.Native;

namespace NotWin.Dock;

/// <summary>Where the dock sits on the primary monitor, in physical pixels.</summary>
/// <param name="Monitor">Primary monitor bounds (the edge trigger is its last pixel row).</param>
/// <param name="Pill">The visible pill.</param>
/// <param name="Window">The dock window: the pill plus the gap down to the screen bottom.</param>
/// <param name="Dpi">Primary monitor effective DPI.</param>
public readonly record struct DockPlacement(RectI Monitor, RectI Pill, RectI Window, uint Dpi);

/// <summary>
/// The floating glass pill. Borderless, per-pixel transparent, topmost, never activated, no taskbar button and
/// not in Alt+Tab. Shows/hides by sliding 74 DIP and fading over 240 ms with Ease.Standard; the HWND is hidden
/// when the dock is hidden, so an idle hidden dock costs nothing.
/// No DWM backdrop: on a per-pixel-alpha (layered) window the accent blur covers the whole window rectangle
/// (it ignores both the alpha and a window region), and DWMWA_SYSTEMBACKDROP_TYPE needs a non-layered window,
/// which would lose the anti-aliased pill and the slide. The pill is the plain Brush.Glass (#E6101010) instead.
/// </summary>
public partial class DockWindow : Window
{
    public const double PillHeight = 48;
    public const double BottomGap = 10;
    public const double SlideOffset = 74;
    public static readonly TimeSpan AnimationDuration = TimeSpan.FromMilliseconds(240);

    private readonly DockViewModel _vm;
    private nint _hwnd;
    private DockPlacement _placement;
    private int _animation;
    private bool _repositionQueued;
    private int? _reservedBottom;

    public DockWindow(DockViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        vm.PropertyChanged += OnViewModelChanged;
        vm.Items.CollectionChanged += (_, _) => OnItemsChanged();
        Pill.Width = ContentWidth;
        Pill.MouseEnter += (_, _) => HoverChanged?.Invoke(true);
        Pill.MouseLeave += (_, _) => HoverChanged?.Invoke(false);
        foreach (var b in new[] { StartButton, SearchButton, Arrow }) Theme.Motion.Press(b, (FrameworkElement)b.Child);
        SourceInitialized += OnSourceInitialized;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        Closed += (_, _) => SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
    }

    // Item slot 36 + 2x2 margin, pill padding 2x8 and border 2x1 (a fifth smaller than the mockup, user 2026-12-24).
    private const double SlotWidth = 40;
    private const double PillChrome = 18;
    // Divider (1 + 2x5 margin) and the tray (2x8 padding + four 16 px glyphs + four 8 px gaps + 38 px time).
    private const double DividerWidth = 11;
    private const double TrayWidth = 150;
    // Start + search slots (2 x 40); their divider is one more DividerWidth.
    private const double StartSearchWidth = 2 * SlotWidth;

    /// <summary>Pill width (DIP): the item slots (at least one wide), the divider and the fixed-width tray.</summary>
    public double ContentWidth => PillChrome + StartSearchWidth + DividerWidth + SlotWidth * Math.Max(_vm.Items.Count, 1) + DividerWidth + TrayWidth;

    /// <summary>A dock item was left-clicked / right-clicked; the element anchors the popup.</summary>
    public event Action<DockItemViewModel, FrameworkElement>? ItemClicked;
    public event Action<DockItemViewModel, FrameworkElement>? ItemContext;

    /// <summary>The tray (not the overflow chevron) was clicked / the overflow chevron was clicked.</summary>
    public event Action? TrayClicked;
    public event Action? OverflowClicked;

    /// <summary>The start button was right-clicked; the element anchors the menu.</summary>
    public event Action<FrameworkElement>? StartContext;

    /// <summary>The start button was left-clicked (opens the launcher).</summary>
    public event Action? StartClicked;

    /// <summary>The search button was left-clicked (opens the launcher).</summary>
    public event Action? SearchClicked;

    private void OnStartLeftUp(object sender, System.Windows.Input.MouseButtonEventArgs e) => StartClicked?.Invoke();

    private void OnSearchLeftUp(object sender, System.Windows.Input.MouseButtonEventArgs e) => SearchClicked?.Invoke();

    private void OnStartRightUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true; // the bar's own menu is for its empty places
        if (sender is FrameworkElement el) StartContext?.Invoke(el);
    }

    /// <summary>An empty place of the bar (or the tray) was right-clicked, at this point on the screen (physical px).</summary>
    public event Action<Point>? BarContext;

    private void OnBarRightUp(object sender, System.Windows.Input.MouseButtonEventArgs e) => BarContext?.Invoke(Pill.PointToScreen(e.GetPosition(Pill)));

    /// <summary>Another window of the app is wanted: middle click, or Shift+click; true: as administrator (Ctrl+Shift+click).</summary>
    public event Action<DockItemViewModel, bool>? ItemNewWindow;

    /// <summary>The wheel turned over an app's icon: +1 or -1 for every notch.</summary>
    public event Action<DockItemViewModel, int>? ItemWheel;

    private void OnItemMouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ChangedButton != System.Windows.Input.MouseButton.Middle || sender is not FrameworkElement { DataContext: DockItemViewModel item }) return;
        e.Handled = true;
        ItemNewWindow?.Invoke(item, false);
    }

    private int _wheel;

    private void OnItemWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DockItemViewModel item }) return;
        e.Handled = true;
        if (Steps(ref _wheel, e.Delta) is var steps and not 0) ItemWheel?.Invoke(item, steps);
    }

    /// <summary>A window asked for attention (its handle).</summary>
    public event Action<nint>? WindowFlashed;
    private uint _flashMessage;

    private void OnTrayUp(object sender, System.Windows.Input.MouseButtonEventArgs e) => TrayClicked?.Invoke();

    private void OnOverflowUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true; // the chevron is part of the tray: do not also open quick settings
        OverflowClicked?.Invoke();
    }

    /// <summary>The wheel turned over the tray: +1 or -1 for every notch.</summary>
    public event Action<int>? VolumeWheel;
    private int _trayWheel;

    private void OnTrayWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (Steps(ref _trayWheel, e.Delta) is var steps and not 0) VolumeWheel?.Invoke(steps);
    }

    // A touchpad sends many small turns: 120 of them are one notch.
    private static int Steps(ref int sum, int delta)
    {
        if (Math.Sign(delta) != Math.Sign(sum)) sum = 0;
        sum += delta;
        var steps = sum / 120;
        sum -= steps * 120;
        return steps;
    }

    /// <summary>The middle of the arrow on screen (physical px).</summary>
    public double ArrowCentre => Arrow.PointToScreen(new Point(Arrow.ActualWidth / 2, 0)).X;

    /// <summary>The arrow points down while its list is open.</summary>
    public void TurnArrow(bool open) => Theme.Motion.Turn(ArrowTurn, open ? 180 : 0);

    /// <summary>The Start or Search button stays lit while its window is open.</summary>
    public void ShowOpen(Launcher.LauncherSurface? open)
    {
        Light(StartButton, open == Launcher.LauncherSurface.Start);
        Light(SearchButton, open == Launcher.LauncherSurface.Search);
        static void Light(System.Windows.Controls.Border b, bool on)
        {
            if (on) b.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "Dock.Active");
            else b.ClearValue(System.Windows.Controls.Border.BackgroundProperty);
        }
    }

    // --- Drag to rearrange dock items ---
    // The press is captured on mouse-down so move events keep flowing; once the pointer passes the drag threshold the
    // pressed slot follows the cursor horizontally. On release a drag commits a new position (ItemReordered) instead of
    // launching, and the controller rebuilds the dock (which clears the transient transform).
    private DockItemViewModel? _pressItem;
    private FrameworkElement? _pressEl;
    private double _pressStartX;
    private bool _dragging;
    private int _dockReflowTarget = -1; // the slot the resting items are currently parted for (-1 = none)

    /// <summary>A dock item was dragged to a new slot; the int is the target index among the visible items. Only a
    /// pinned item actually moves (the controller ignores a drag of a running-only item).</summary>
    public event Action<DockItemViewModel, int>? ItemReordered;

    private void OnItemLeftDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DockItemViewModel item } el) return;
        _pressItem = item;
        _pressEl = el;
        _pressStartX = e.GetPosition(ItemsHost).X;
        _dragging = false;
        _dockReflowTarget = -1;
        el.CaptureMouse();
    }

    private void OnItemMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_pressItem is null || _pressEl is null || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
        if (!_pressItem.Item.Pinned) return; // only pinned apps have a saved order; a running-only icon just launches on click
        var x = e.GetPosition(ItemsHost).X;
        if (!_dragging && Math.Abs(x - _pressStartX) < SystemParameters.MinimumHorizontalDragDistance) return;
        _dragging = true;
        _pressEl.RenderTransform = new System.Windows.Media.TranslateTransform(x - _pressStartX, 0);
        _pressEl.Opacity = 0.75;
        ReflowDock((int)(x / SlotWidth)); // part the resting items to open a gap at the slot under the cursor
    }

    // Slides the resting dock items toward the gap the dragged item would leave, previewing the new order. The dock is a
    // single row, so the shift is purely horizontal by whole slots; only recomputes when the target slot changes.
    private void ReflowDock(int target)
    {
        if (_pressItem is null) return;
        var from = ItemsHost.Items.IndexOf(_pressItem);
        if (from < 0) return;
        var count = ItemsHost.Items.Count;
        target = Math.Clamp(target, 0, Math.Max(count - 1, 0));
        if (target == _dockReflowTarget) return;
        _dockReflowTarget = target;
        for (var i = 0; i < count; i++)
        {
            if (i == from || ItemsHost.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement c) continue;
            var displaced = i;
            if (target > from && i > from && i <= target) displaced = i - 1;
            else if (target < from && i >= target && i < from) displaced = i + 1;
            AnimateShiftX(c, (displaced - i) * SlotWidth);
        }
    }

    // Animates a resting item's horizontal offset from its home slot (0 = home). Short ease-out so parting feels live.
    private static void AnimateShiftX(FrameworkElement el, double dx)
    {
        if (el.RenderTransform is not TranslateTransform tt)
        {
            tt = new TranslateTransform();
            el.RenderTransform = tt;
        }
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(dx, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
    }

    // Snaps every resting item back home and drops the animations, so a rebuild (or a cancelled drag) starts clean.
    private void ClearDockReflow()
    {
        _dockReflowTarget = -1;
        for (var i = 0; i < ItemsHost.Items.Count; i++)
        {
            if (ItemsHost.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement c) continue;
            if (c.RenderTransform is TranslateTransform tt) tt.BeginAnimation(TranslateTransform.XProperty, null);
            c.RenderTransform = null;
        }
    }

    private void OnItemLeftUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var wasDragging = _dragging;
        var dragItem = _pressItem;
        var dragEl = _pressEl;
        _pressItem = null;
        _pressEl = null;
        _dragging = false;
        if (dragEl is not null)
        {
            dragEl.ReleaseMouseCapture();
            dragEl.RenderTransform = null;
            dragEl.Opacity = 1;
        }
        ClearDockReflow(); // the reorder rebuilds the dock; snap the parted items home first so there is no flash

        if (wasDragging && dragItem is not null)
        {
            var count = _vm.Items.Count;
            var target = Math.Clamp((int)(e.GetPosition(ItemsHost).X / SlotWidth), 0, Math.Max(count - 1, 0));
            ItemReordered?.Invoke(dragItem, target); // a drag rearranges; it is not a launch
            return;
        }
        if (sender is not FrameworkElement { DataContext: DockItemViewModel item } el) return;
        // The dock never has the keyboard, so WPF does not know about Shift: ask Windows.
        if (KeyboardHookNative.IsPhysicallyDown(0x10)) ItemNewWindow?.Invoke(item, KeyboardHookNative.IsPhysicallyDown(0x11));
        else ItemClicked?.Invoke(item, el);
    }

    /// <summary>The pointer is on an app icon (its view model and element) or left one (nulls) — window previews.</summary>
    public event Action<DockItemViewModel?, FrameworkElement?>? ItemHover;

    private void OnItemLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Border { Tag: null, Child: System.Windows.Controls.Grid g } slot) return;
        slot.Tag = this; // loaded can come again
        Theme.Motion.Press(slot, (FrameworkElement)g.Children[0]);
    }

    private void OnItemEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DockItemViewModel item } el) ItemHover?.Invoke(item, el);
    }

    private void OnItemLeave(object sender, System.Windows.Input.MouseEventArgs e) => ItemHover?.Invoke(null, null);

    private void OnItemRightUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement { DataContext: DockItemViewModel item } el) ItemContext?.Invoke(item, el);
    }

    private void OnItemsChanged()
    {
        Pill.Width = ContentWidth;
        var before = _placement.Window;
        Reposition();
        if (_placement.Window != before) PlacementChanged?.Invoke();
    }

    /// <summary>
    /// When the dock reserves space as an appbar, the bottom of the granted strip (physical px); the dock is laid out
    /// above it (pill bottom = granted bottom - gap) instead of above the raw monitor bottom. Null = not reserved.
    /// </summary>
    public void SetReservedBottom(int? bottom)
    {
        if (_reservedBottom == bottom) return;
        _reservedBottom = bottom;
        var before = _placement.Window;
        Reposition();
        if (_placement.Window != before) PlacementChanged?.Invoke();
    }

    public DockPlacement Placement => _placement;

    /// <summary>The app's icon slot on screen (physical px), or null when it is not shown (Plan 7 dot drain).</summary>
    public RectI? IconRect(string appId)
    {
        foreach (var item in ItemsHost.Items)
        {
            if (item is not DockItemViewModel vm || vm.AppId != appId) continue;
            if (ItemsHost.ItemContainerGenerator.ContainerFromItem(vm) is not FrameworkElement c || !c.IsVisible || c.ActualWidth <= 0) return null;
            var a = c.PointToScreen(new Point(0, 0));
            var b = c.PointToScreen(new Point(c.ActualWidth, c.ActualHeight));
            return new RectI((int)Math.Round(a.X), (int)Math.Round(a.Y), (int)Math.Round(b.X), (int)Math.Round(b.Y));
        }
        return null;
    }

    public nint Handle => _hwnd;

    /// <summary>Mouse entered (true) or left (false) the pill.</summary>
    public event Action<bool>? HoverChanged;

    /// <summary>Raised after the dock moved because the display layout or DPI changed.</summary>
    public event Action? PlacementChanged;

    /// <summary>Creates the HWND and places it on the primary monitor without showing it.</summary>
    public void Initialize()
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        Reposition();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        DockWindowNative.ApplyDockStyles(hwnd);
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
        _flashMessage = FlashNative.Listen(hwnd);
        Log.Info($"dock attention messages={_flashMessage != 0}");
        Closed += (_, _) => FlashNative.Stop(hwnd);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_flashMessage != 0 && msg == _flashMessage && FlashNative.IsFlash(wParam)) WindowFlashed?.Invoke(lParam);
        // Let WPF rescale on DPI changes, then put the dock back where it belongs.
        if (msg is DockWindowNative.WmDpiChanged or DockWindowNative.WmDisplayChange) QueueReposition();
        return IntPtr.Zero;
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(QueueReposition);

    private void QueueReposition()
    {
        if (_repositionQueued) return;
        _repositionQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            _repositionQueued = false;
            Reposition();
            PlacementChanged?.Invoke();
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    private void Reposition()
    {
        if (_hwnd == 0) return;
        try
        {
            var (monitor, dpi) = DockWindowNative.GetPrimaryMonitor();
            var scale = dpi / 96.0;
            var layout = _reservedBottom is { } rb ? monitor with { Bottom = Math.Min(rb, monitor.Bottom) } : monitor;
            var pill = EdgeGeometry.DockBounds(layout, ContentWidth * scale, PillHeight * scale, BottomGap * scale);
            var window = new RectI(pill.Left, pill.Top, pill.Right, layout.Bottom);
            var changed = window != _placement.Window || dpi != _placement.Dpi;
            _placement = new DockPlacement(monitor, pill, window, dpi);
            DockWindowNative.PlaceTopmost(_hwnd, window);
            if (changed) Log.Info($"dock placed: monitor={monitor} dpi={dpi} pill={pill} window={window}");
        }
        catch (Exception e)
        {
            Log.Error("dock reposition failed", e);
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DockViewModel.IsVisible)) Animate(_vm.IsVisible);
    }

    private void Animate(bool show)
    {
        var generation = ++_animation;
        if (show)
        {
            if (!IsVisible) Show(); // ShowActivated=false -> SW_SHOWNA
            DockWindowNative.PlaceTopmost(_hwnd, _placement.Window); // re-assert position + topmost band
        }

        var ease = (KeySpline)FindResource("Ease.Standard");
        var slide = Frames(show ? 0 : SlideOffset, ease);
        slide.Completed += (_, _) => OnAnimationDone(generation, show);
        Slide.BeginAnimation(TranslateTransform.YProperty, slide);
        Pill.BeginAnimation(OpacityProperty, Frames(show ? 1 : 0, ease));
    }

    // One key frame at the end: the start is whatever the pill shows now, so an interrupted
    // show/hide reverses smoothly from its current position (default SnapshotAndReplace handoff).
    private static DoubleAnimationUsingKeyFrames Frames(double to, KeySpline ease)
    {
        var a = new DoubleAnimationUsingKeyFrames { Duration = AnimationDuration };
        a.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(AnimationDuration), ease));
        return a;
    }

    private void OnAnimationDone(int generation, bool show)
    {
        if (generation != _animation) return; // superseded by a newer show/hide

        // Pin the final values and drop the clocks so nothing keeps the render loop alive.
        Slide.Y = show ? 0 : SlideOffset;
        Slide.BeginAnimation(TranslateTransform.YProperty, null);
        Pill.Opacity = show ? 1 : 0;
        Pill.BeginAnimation(OpacityProperty, null);

        if (!show) Hide();
    }
}
