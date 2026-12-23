using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NotWin.Core.Launcher;
using NotWin.Native;
using NotWin.Theme;

namespace NotWin.Launcher;

/// <summary>
/// The launcher surface: a scrim over the primary monitor and one panel above the dock: Start (LauncherWindow.Start.cs) or Search (LauncherWindow.Search.cs).
/// Created once and then only shown/hidden; per-open state (query, icons) is dropped on hide.
/// </summary>
public partial class LauncherWindow : Window
{
    private static readonly Duration OpenDuration = new(NotWin.Theme.Motion.In);
    private readonly LauncherViewModel _vm;
    private bool _hiding;
    private bool _allowClose;
    private IReadOnlyList<LaunchItem>? _allAppsShown;
    private Point? _openPointer;

    /// <summary>The launcher should close: Esc, a click on the scrim, or focus moved elsewhere.</summary>
    public event Action? Dismissed;

    /// <summary>A power choice was clicked ("sleep", "restart", "shutdown").</summary>
    public event Action<string>? PowerRequested;

    /// <summary>A result's "Run as administrator" was chosen (right-click menu; apps and files only).</summary>
    public event Action<LaunchItem>? RunAsAdminRequested;

    /// <summary>"Open file location" was chosen (apps/files with a real file path).</summary>
    public event Action<LaunchItem>? RevealRequested;

    /// <summary>"Pin to Start" was chosen for an app.</summary>
    public event Action<LaunchItem>? PinRequested;

    /// <summary>"Unpin from Start" was chosen for an app.</summary>
    public event Action<LaunchItem>? UnpinRequested;

    /// <summary>"Pin to taskbar" was chosen for an app (adds it to the dock's pinned apps).</summary>
    public event Action<LaunchItem>? TaskbarPinRequested;

    /// <summary>"Unpin from taskbar" was chosen for an app (removes it from the dock's pinned apps).</summary>
    public event Action<LaunchItem>? TaskbarUnpinRequested;

    /// <summary>"Uninstall" was chosen for an app (opens Windows' Apps settings).</summary>
    public event Action<LaunchItem>? UninstallRequested;

    private bool _menuOpen; // a result's context menu is up: don't dismiss the launcher while it steals focus
    private Popup? _itemMenu; // the current right-click menu popup (styled to match the launcher)

    public LauncherWindow(LauncherViewModel vm)
    {
        InitializeComponent();
        BuildStart();
        BuildSearch();
        _vm = vm;
        _vm.PropertyChanged += OnVmChanged;
        PreviewKeyDown += OnPreviewKeyDown;
        // WPF also raises MouseMove when a window appears under a still cursor: only a real change of position counts.
        PreviewMouseMove += (_, e) =>
        {
            var p = e.GetPosition(Root);
            if (_openPointer is null) { _openPointer = p; return; }
            if ((p - _openPointer.Value).Length > 2) _vm.PointerMoved();
        };
        Deactivated += (_, _) => { if (IsVisible && !_hiding && !_menuOpen) Dismissed?.Invoke(); };
        // Alt+F4 would really close (destroy) the window, and the launcher (and the Win key, which still masks
        // Start) would be dead until the shell restarts. Turn it into an ordinary dismiss instead.
        Closing += (_, e) =>
        {
            if (_allowClose) return;
            e.Cancel = true;
            Dismissed?.Invoke();
        };
    }

    /// <summary>True while the quick fade-out runs: the launcher counts as closed.</summary>
    public bool Hiding => _hiding;

    private int _generation; // a re-open during the fade-out cancels its hide

    private LauncherSurface _surface = LauncherSurface.Start;

    // Both stand on the dock. Start has its field on top, over the pins; Search has it at the foot, under its tiles.
    private void ApplySurface(LauncherSurface surface)
    {
        _surface = surface;
        var search = surface == LauncherSurface.Search;
        _vm.SetHomeSurface(search); // Home selection follows the shown list (Pinned vs MostUsed)
        System.Windows.Controls.DockPanel.SetDock(SearchField, search ? System.Windows.Controls.Dock.Bottom : System.Windows.Controls.Dock.Top);
        SearchField.Margin = search ? new Thickness(0, 12, 0, 0) : new Thickness(0, 0, 0, 14);
        SearchBox.FontSize = Placeholder.FontSize = Rest.FontSize = search ? 20 : 17;
        // Under Start's field come the matches, then what can be done; Search has the matches at the foot, by its own field.
        ResultsView.Children.Remove(RowsTile);
        ResultsView.Children.Insert(search ? 3 : 2, RowsTile);
        Head.Visibility = FooterBar.Visibility = search ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Switches the open launcher between Start and Search in place (clicking the other dock button).</summary>
    public void SetSurface(LauncherSurface surface)
    {
        if (surface == _surface) { SearchBox.Focus(); return; }
        ApplySurface(surface);
        RenderAll(); // the surfaces show different home content (Start grid vs Spotlight suggestions) — re-render it
        PanelShift.Y = Rise;
        var ease = new KeySpline(0.2, 0.8, 0.2, 1);
        PanelShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimationUsingKeyFrames
        {
            KeyFrames = { new SplineDoubleKeyFrame(0, KeyTime.FromTimeSpan(OpenDuration.TimeSpan), ease) },
        });
        SearchBox.Focus();
    }

    /// <summary>Everything a fresh opening shows, for a screen of this size; the window itself is not touched.</summary>
    internal void Prepare(LauncherSurface surface, double width, double height)
    {
        LauncherIcons.BeginSession();
        (Width, Height) = (width, height);
        _vm.Reset();
        Disarm();
        SearchBox.Text = "";
        ApplySurface(surface);
        TickHead();
        _arriving = true; // the tiles come in one after the other, once
        RenderAll();
        _arriving = false;
    }

    private bool _arriving;

    public void ShowAndFocus(LauncherSurface surface = LauncherSurface.Start)
    {
        _hiding = false;
        _generation++;
        _openPointer = null;
        // Cover the primary monitor (DIPs).
        Left = 0;
        Top = 0;
        Prepare(surface, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        _ = _vm.LoadRecentAsync();

        Root.Opacity = 0;
        PanelShift.Y = Rise;
        Show();
        var ok = ForegroundNative.Activate(new WindowInteropHelper(this).Handle);
        Activate();
        SearchBox.Focus();
        Keyboard.Focus(SearchBox);
        Log.Info($"launcher focus ok={ok}");

        var ease = new KeySpline(0.2, 0.8, 0.2, 1);
        Root.BeginAnimation(OpacityProperty, new DoubleAnimationUsingKeyFrames
        {
            KeyFrames = { new SplineDoubleKeyFrame(1, KeyTime.FromTimeSpan(OpenDuration.TimeSpan), ease) },
        });
        PanelShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimationUsingKeyFrames
        {
            KeyFrames = { new SplineDoubleKeyFrame(0, KeyTime.FromTimeSpan(OpenDuration.TimeSpan), ease) },
        });
    }

    private const double Rise = 20;

    /// <summary>Really closes the window (shell exit only).</summary>
    public void CloseForGood()
    {
        _allowClose = true;
        Close();
    }

    /// <summary>Closes with a quick fade and drop (110 ms; at once when Windows' animations are off), then drops per-open state.</summary>
    public void HideNow()
    {
        _hiding = true;
        var generation = ++_generation;
        if (!IsVisible || NotWin.Theme.Motion.Enabled == false || (NotWin.Theme.Motion.Enabled is null && !SystemParameters.ClientAreaAnimation))
        {
            FinishHide();
            return;
        }
        var ease = new KeySpline(0.4, 0, 1, 1);
        var dur = KeyTime.FromTimeSpan(NotWin.Theme.Motion.Out);
        var fade = new DoubleAnimationUsingKeyFrames { KeyFrames = { new SplineDoubleKeyFrame(0, dur, ease) } };
        fade.Completed += (_, _) => { if (generation == _generation && _hiding) FinishHide(); };
        Root.BeginAnimation(OpacityProperty, fade);
        PanelShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimationUsingKeyFrames { KeyFrames = { new SplineDoubleKeyFrame(6, dur, ease) } });
    }

    private void FinishHide()
    {
        Root.BeginAnimation(OpacityProperty, null);
        PanelShift.BeginAnimation(TranslateTransform.YProperty, null);
        Hide();
        _vm.Reset();
        PinGrid.Children.Clear();
        RecentGrid.Children.Clear();
        SuggestTiles.Children.Clear();
        SearchRecent.Children.Clear();
        ClearResults();
        Disarm();
        AllAppsList.ItemsSource = null;
        _allAppsShown = null;
        LauncherIcons.EndSession();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e) => OnKey(e);

    internal void OnKey(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down or Key.Up or Key.Left or Key.Right when _vm.View == LauncherView.Home: // nothing is typed: the arrows walk the tiles
                _vm.MoveHome(e.Key switch { Key.Down => HomeMove.Down, Key.Up => HomeMove.Up, Key.Left => HomeMove.Left, _ => HomeMove.Right });
                e.Handled = true;
                break;
            case Key.Right or Key.End when TakeRest(): e.Handled = true; break;
            case >= Key.D1 and <= Key.D4 when Keyboard.Modifiers == ModifierKeys.Control && _surface == LauncherSurface.Search && _vm.View == LauncherView.Results:
                _vm.Scope = (SearchScope)(e.Key - Key.D1);
                e.Handled = true;
                break;
            case Key.Down: _vm.MoveSelection(1); e.Handled = true; break;
            case Key.Up: _vm.MoveSelection(-1); e.Handled = true; break;
            case Key.Enter: if (!RunAction()) _vm.ActivateSelected(); e.Handled = true; break;
            case Key.Tab:
                if (_vm.Answer is not null && _vm.SelectedItem is null or { Kind: LaunchKind.Answer }) { if (_vm.Answer is not null && PartLink.Installed("Calculator")) CalculatorRequested?.Invoke(_vm.Query); }
                else StepAction(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
                e.Handled = true;
                break;
            case Key.Escape:
                if (_itemMenu?.IsOpen == true) _itemMenu.IsOpen = false;
                else if (Disarm()) { }
                else if (!_vm.Back()) Dismissed?.Invoke();
                e.Handled = true;
                break;
        }
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        Placeholder.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _vm.Query = SearchBox.Text;
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(LauncherViewModel.View):
            case nameof(LauncherViewModel.Results):
            case nameof(LauncherViewModel.MostUsed):
            case nameof(LauncherViewModel.Pinned):
            case nameof(LauncherViewModel.Recent):
            case nameof(LauncherViewModel.AllApps):
                RenderAll();
                break;
            case nameof(LauncherViewModel.Scope):
                DrawScopes();
                break;
            case nameof(LauncherViewModel.Selected):
                RenderSelection();
                break;
        }
    }

    private LauncherView _pageShown = LauncherView.Home;
    private double _homeHeight; // Start keeps its height while its results or all apps are shown: the field stays where it is

    private void RenderAll()
    {
        var home = _vm.View == LauncherView.Home;
        var start = _surface == LauncherSurface.Start;
        if (HomeView.IsVisible && HomeView.ActualHeight > 0) _homeHeight = HomeView.ActualHeight;
        HomeView.Visibility = home && start ? Visibility.Visible : Visibility.Collapsed;
        SuggestView.Visibility = home && !start ? Visibility.Visible : Visibility.Collapsed;
        ResultsView.Visibility = _vm.View == LauncherView.Results ? Visibility.Visible : Visibility.Collapsed;
        AllAppsView.Visibility = _vm.View == LauncherView.AllApps ? Visibility.Visible : Visibility.Collapsed;
        Views.MinHeight = start && !home ? _homeHeight : 0;
        AllAppsList.Height = start && _homeHeight > 0 ? Math.Max(260, _homeHeight - 30) : 380;

        if (home && start) RenderStart();
        else if (home) RenderSuggested();
        else if (_vm.View == LauncherView.Results) RenderResults();
        else if (!ReferenceEquals(_allAppsShown, _vm.AllApps))
        {
            _allAppsShown = _vm.AllApps;
            AllAppsList.ItemsSource = LetterGroups(_vm.AllApps);
        }
        RenderSelection();
        ShowRest();
        Fit();
        // All apps lie to the right of what they came from; what is typed only fades in, so that it never seems to wait.
        var before = _pageShown;
        _pageShown = _vm.View;
        if (_arriving || _hiding || before == _vm.View) return;
        Motion.Arrive(_vm.View switch { LauncherView.AllApps => AllAppsView, LauncherView.Results => ResultsView, _ => start ? HomeView : SuggestView },
            _vm.View == LauncherView.AllApps ? 28 : before == LauncherView.AllApps ? -28 : 0);
    }

    // A small screen, or very many pins: everything is drawn smaller rather than cut off at the top.
    private void Fit()
    {
        var room = Height - Panel.Margin.Bottom - 16;
        Panel.LayoutTransform = Transform.Identity;
        Panel.UpdateLayout(); // what was just filled has its new height
        if (double.IsNaN(room) || room <= 0) return;
        Panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var tall = Panel.DesiredSize.Height - Panel.Margin.Bottom;
        if (tall > room) Panel.LayoutTransform = new ScaleTransform(room / tall, room / tall);
    }

    private void RenderSelection()
    {
        var sel = _vm.SelectedItem;
        if (_vm.View == LauncherView.AllApps)
        {
            AllAppsList.SelectedIndex = _vm.Selected;
            if (sel is not null) AllAppsList.ScrollIntoView(sel);
            return;
        }
        if (_vm.View == LauncherView.Results) { ShowChosen(sel); return; }
        foreach (var child in PinGrid.Children.OfType<Border>().Concat(RecentGrid.Children.OfType<Border>()).Concat(SuggestTiles.Children.OfType<Border>()).Concat(SearchRecent.Children.OfType<Border>()))
            Paint(child, sel is not null && child.Tag is LaunchItem it && it.Id == sel.Id);
    }

    // The chosen one is lighter; a tile goes back to its own shade, a bare row to none.
    private static void Paint(Border b, bool chosen) => Shade.Change(b, Border.BackgroundProperty, chosen, () =>
    {
        if (b.Name == "Tile") b.SetResourceReference(Border.BackgroundProperty, chosen ? "Shell.Tile" : "Shell.Card");
        else if (chosen) b.SetResourceReference(Border.BackgroundProperty, "Shell.RowSel");
        else b.Background = Brushes.Transparent;
    });

    // ---- item visuals (mockup .app / .best / .ri) ----

    private Border Circle(LaunchItem item, double circle, double icon, int px) => new()
    {
        Width = circle,
        Height = circle,
        CornerRadius = new CornerRadius(circle * 0.3),
        Background = (Brush)FindResource("Shell.Circle"),
        Child = Picture(item, icon, px),
    };

    // A Start-grid pinned tile. Unlike Interactive(), it tells a click (launch) from a drag (rearrange): the tile captures
    // the pointer on press and, once it passes the drag threshold, follows the cursor; on release a drag reorders the
    // Start pins (StartReorderRequested) instead of launching.
    private Border PinnedTile(LaunchItem item)
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var face = Circle(item, 48, 28, 48);
        Motion.Hover(face);
        stack.Children.Add(new Grid { HorizontalAlignment = HorizontalAlignment.Center, Children = { face, RunMark(item) } });
        if (_arriving) Motion.PopIn(stack, delay: Motion.Stagger(PinGrid.Children.Count));
        stack.Children.Add(new TextBlock
        {
            Text = item.Name, FontSize = 11.5, FontWeight = FontWeights.Medium, Foreground = (Brush)FindResource("Shell.Soft"),
            Margin = new Thickness(4, 7, 4, 0), TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 92,
        });
        var tile = new Border
        {
            CornerRadius = new CornerRadius(14), Padding = new Thickness(0, 10, 0, 10), Margin = new Thickness(2),
            Child = stack, Tag = item, Cursor = Cursors.Hand, Background = Brushes.Transparent,
            RenderTransformOrigin = new Point(0.5, 0.5),
        };
        tile.MouseEnter += (_, _) => _vm.HoverSelect(item);
        if (item.Kind is LaunchKind.App or LaunchKind.File)
            tile.MouseRightButtonUp += (s, _) => OpenItemMenu(item, (FrameworkElement)s);
        tile.MouseLeftButtonDown += OnPinTileDown;
        tile.MouseMove += OnPinTileMove;
        tile.MouseLeftButtonUp += OnPinTileUp;
        return tile;
    }

    // ---- Start-grid drag to rearrange pins ----
    private LaunchItem? _pinPressItem;
    private Border? _pinPressEl;
    private Point _pinPressPos;
    private bool _pinDragging;
    private int _pinReflowTarget = -1; // the cell the resting tiles are currently parted for (-1 = none)

    /// <summary>A Start-grid pinned tile was dragged to a new cell; the int is the target index among the pins.</summary>
    public event Action<LaunchItem, int>? StartReorderRequested;

    private void OnPinTileDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is not Border { Tag: LaunchItem item } el) return;
        _pinPressItem = item;
        _pinPressEl = el;
        _pinPressPos = e.GetPosition(PinGrid);
        _pinDragging = false;
        _pinReflowTarget = -1;
        el.CaptureMouse();
    }

    private void OnPinTileMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_pinPressItem is null || _pinPressEl is null || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
        var p = e.GetPosition(PinGrid);
        if (!_pinDragging
            && Math.Abs(p.X - _pinPressPos.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(p.Y - _pinPressPos.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _pinDragging = true;
        _pinPressEl.RenderTransform = new System.Windows.Media.TranslateTransform(p.X - _pinPressPos.X, p.Y - _pinPressPos.Y);
        _pinPressEl.Opacity = 0.75;
        System.Windows.Controls.Panel.SetZIndex(_pinPressEl, 10);
        ReflowPinGrid(PinDropIndex(p)); // part the resting tiles to open a gap at the cell under the cursor
    }

    // Slides every resting tile toward the gap the dragged tile would leave, so the grid previews the new order live.
    // The dragged tile keeps its own cursor-following transform (skipped here). Only recomputes when the target cell
    // changes, and animates each affected tile to its displaced cell; a wrap across a row edge slides diagonally.
    private void ReflowPinGrid(int target)
    {
        if (_pinPressEl is null) return;
        var from = PinGrid.Children.IndexOf(_pinPressEl);
        if (from < 0) return;
        target = Math.Clamp(target, 0, Math.Max(PinGrid.Children.Count - 1, 0));
        if (target == _pinReflowTarget) return;
        _pinReflowTarget = target;

        const int cols = 6;
        var rows = Math.Max(1, (int)Math.Ceiling(PinGrid.Children.Count / (double)cols));
        var cellW = PinGrid.ActualWidth / cols;
        var cellH = PinGrid.ActualHeight / rows;
        for (var i = 0; i < PinGrid.Children.Count; i++)
        {
            if (i == from || PinGrid.Children[i] is not Border tile) continue;
            // Where tile i sits once the dragged pin moves from -> target: the span between them shifts by one toward the gap.
            var displaced = i;
            if (target > from && i > from && i <= target) displaced = i - 1;
            else if (target < from && i >= target && i < from) displaced = i + 1;
            AnimateShift(tile, (displaced % cols - i % cols) * cellW, (displaced / cols - i / cols) * cellH);
        }
    }

    // Animates a resting tile's offset from its home cell (0,0 = home). Short ease-out so parting feels responsive.
    private static void AnimateShift(Border tile, double dx, double dy)
    {
        if (tile.RenderTransform is not System.Windows.Media.TranslateTransform tt)
        {
            tt = new System.Windows.Media.TranslateTransform();
            tile.RenderTransform = tt;
        }
        var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        var dur = TimeSpan.FromMilliseconds(170);
        tt.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(dx, dur) { EasingFunction = ease });
        tt.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(dy, dur) { EasingFunction = ease });
    }

    // Snaps every resting tile back home and drops the animations, so a rebuild (or a cancelled drag) starts clean.
    private void ClearPinReflow()
    {
        _pinReflowTarget = -1;
        foreach (var tile in PinGrid.Children.OfType<Border>())
        {
            if (ReferenceEquals(tile, _pinPressEl)) continue;
            if (tile.RenderTransform is System.Windows.Media.TranslateTransform tt)
            {
                tt.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
                tt.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, null);
            }
            tile.RenderTransform = null;
        }
    }

    private void OnPinTileUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var dragging = _pinDragging;
        var item = _pinPressItem;
        var el = _pinPressEl;
        _pinPressItem = null;
        _pinPressEl = null;
        _pinDragging = false;
        if (el is not null)
        {
            el.ReleaseMouseCapture();
            el.RenderTransform = null;
            el.Opacity = 1;
            System.Windows.Controls.Panel.SetZIndex(el, 0);
        }
        ClearPinReflow(); // the reorder rebuilds the grid fresh; snap the parted tiles home first so there is no flash
        if (dragging && item is not null)
        {
            StartReorderRequested?.Invoke(item, PinDropIndex(e.GetPosition(PinGrid)));
            return; // a drag rearranges; it is not a launch
        }
        if (item is not null) _vm.Activate(item);
    }

    // Which pin slot a drop landed on: the UniformGrid is 6 columns, laid out row-major, so the cell under the cursor is
    // row*6 + col, clamped into the current pin count.
    private int PinDropIndex(Point p)
    {
        var count = _vm.Pinned.Count;
        if (count == 0) return 0;
        const int cols = 6;
        var rows = Math.Max(1, (int)Math.Ceiling(count / (double)cols));
        var cellW = PinGrid.ActualWidth / cols;
        var cellH = PinGrid.ActualHeight / rows;
        var col = cellW > 0 ? Math.Clamp((int)(p.X / cellW), 0, cols - 1) : 0;
        var row = cellH > 0 ? Math.Clamp((int)(p.Y / cellH), 0, rows - 1) : 0;
        return Math.Clamp(row * cols + col, 0, count - 1);
    }

    private Border Interactive(Border b, LaunchItem item, Action? press = null)
    {
        b.Tag = item;
        b.Cursor = Cursors.Hand;
        if (b.Background is null) b.Background = Brushes.Transparent; // hit-testable
        b.MouseEnter += (_, _) => RestOn(item);
        b.MouseLeave += (_, _) => _rest.Stop();
        b.MouseLeftButtonUp += (_, _) => { if (press is null) _vm.Activate(item); else press(); };
        if (item.Kind is LaunchKind.App or LaunchKind.File)
            b.MouseRightButtonUp += (s, _) => OpenItemMenu(item, (FrameworkElement)s);
        return b;
    }

    // A tiny context menu on a result. The launcher dismisses on focus loss, and opening the menu's popup takes focus,
    // so _menuOpen is raised first (before IsOpen) to hold the launcher open, and dropped when the menu closes.
    // A right-click menu styled like the launcher's own popups (glass panel, rounded rows, Nothing red for Uninstall) —
    // not WPF's system ContextMenu, which ignores the shell theme. A Popup child of this window keeps the launcher
    // activated, so _menuOpen only needs to hold the dismiss-on-deactivate guard while the menu is up.
    // Themed destructive red (re-read per menu so it recolours): soft on dark glass, deeper on light so it stays readable.
    private static Brush DangerBrush =>
        Application.Current?.TryFindResource("Shell.Danger") as Brush ?? new SolidColorBrush(Color.FromRgb(0xC8, 0x10, 0x2E));

    private void OpenItemMenu(LaunchItem item, FrameworkElement anchor)
    {
        _menuOpen = true;
        var stack = new StackPanel();
        var panel = new Border
        {
            CornerRadius = new CornerRadius(14),
            Background = (Brush)FindResource("Shell.Glass"),
            BorderBrush = (Brush)FindResource("Shell.Line"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6),
            MinWidth = 196,
            Child = stack,
        };
        var popup = new Popup
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.Mouse,
            AllowsTransparency = true,
            StaysOpen = false,
            PopupAnimation = PopupAnimation.Fade,
            Child = panel,
        };
        _itemMenu = popup;
        popup.Closed += (_, _) => { _menuOpen = false; if (ReferenceEquals(_itemMenu, popup)) _itemMenu = null; };

        // dismiss: close the launcher after the action (the default); pin/unpin keep it open so the user can keep going.
        void Row(string header, Action act, bool dismiss = true, bool danger = false)
        {
            var text = new TextBlock
            {
                Text = header, FontSize = 13, FontWeight = FontWeights.Medium,
                Foreground = danger ? DangerBrush : (Brush)FindResource("Shell.Text"),
            };
            var row = new Border { Style = (Style)FindResource("PowerRow"), Child = text };
            row.MouseLeftButtonUp += (_, e) => { e.Handled = true; popup.IsOpen = false; act(); if (dismiss) Dismissed?.Invoke(); };
            stack.Children.Add(row);
        }
        void Separator() => stack.Children.Add(new Border { Height = 1, Background = (Brush)FindResource("Shell.Line"), Margin = new Thickness(10, 5, 10, 5) });

        var group = 0;
        foreach (var a in ActionsFor(item))
        {
            if (a.Group != group) Separator();
            group = a.Group;
            Row(a.Text, a.Do, a.Closes, a.Danger);
        }

        popup.IsOpen = true;
    }

    // "Open file location" only makes sense for an item backed by a real file on disk (a user-added program or a file
    // result); an indexed Store/AppsFolder app's target is a shell: moniker with no folder.
    private static bool HasFileLocation(LaunchItem item)
    {
        try { return System.IO.Path.IsPathRooted(item.Target) && System.IO.File.Exists(item.Target); }
        catch { return false; }
    }

    private static string KindLabel(LaunchKind k) => k switch
    {
        LaunchKind.App => "App",
        LaunchKind.Setting => "Setting",
        LaunchKind.Folder => "Folder",
        LaunchKind.Command => "Command",
        LaunchKind.Address => "Web address",
        _ => "File",
    };

    // ---- footer, scrim, all apps ----

    private void OnScrimDown(object sender, MouseButtonEventArgs e) => Dismissed?.Invoke();

    private void OnAllAppsClick(object sender, MouseButtonEventArgs e) => _vm.ShowAllApps();

    private void OnBackClick(object sender, MouseButtonEventArgs e) => _vm.Back();

    // A-Z sections ("#" for names starting with a digit or symbol). The view keeps the list's order, so the view
    // model's selection index and the ListBox index stay the same.
    private static ListCollectionView LetterGroups(IReadOnlyList<LaunchItem> apps)
    {
        var view = new ListCollectionView(apps.ToList());
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LaunchItem.Name), new FirstLetter()));
        return view;
    }

    private sealed class FirstLetter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            var s = (value as string)?.TrimStart() ?? "";
            var ch = s.Length > 0 ? char.ToUpperInvariant(s[0]) : '#';
            return ch is >= 'A' and <= 'Z' ? ch.ToString() : "#";
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            => throw new NotSupportedException();
    }

    private void OnAllAppsItemUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: LaunchItem item }) _vm.Activate(item);
    }
}
