using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core.Dock;
using NotWin.Panel;
using NotWin.Theme;

namespace NotWin.Dock;

/// <summary>What opens above the dock's arrow: the icons other programs keep in the tray, five in a row.</summary>
internal sealed class TrayMenu : StackPanel
{
    public const int Columns = 5;
    private const double Cell = 44;
    private readonly UniformGrid _grid = new() { Columns = Columns, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _title = PanelParts.Mono("Hidden icons", 11, "Dock.Dim");
    private readonly TextBlock _count = PanelParts.Mono("", 11, "Dock.Dim");
    private readonly Dictionary<(nint, uint, Guid), Button> _cells = [];
    private readonly DispatcherTimer _close = new() { Interval = TimeSpan.FromMilliseconds(Math.Clamp(DoubleClickMs(), 200, 900)) };
    private (nint, uint, Guid)? _first; // pressed once: a second press soon after is a double click

    /// <summary>An icon was pressed, with the pointer at this place (physical px).</summary>
    public event Action<TrayIcon, TrayPress, Point>? Pressed;
    public event Action? CloseAsked;

    /// <param name="windows">Opens Windows' own list.</param>
    public TrayMenu(Action windows)
    {
        Width = Columns * Cell;
        var more = new Button(PanelParts.Icon("winw", 15, "Dock.Dim")) { Width = 30, Height = 30, CornerRadius = new(10), HorizontalAlignment = HorizontalAlignment.Right, ToolTip = "Windows' own list" };
        AutomationProperties.SetName(more, "Open Windows' own list of tray icons");
        more.MouseLeftButtonUp += (_, e) => { e.Handled = true; windows(); };
        _title.Margin = new(8, 0, 8, 0);
        _title.MaxWidth = Columns * Cell - 54;
        Children.Add(new DockPanel { Margin = new(0, 0, 0, 4), Children = { Docked(_title, System.Windows.Controls.Dock.Left), Docked(_count, System.Windows.Controls.Dock.Left), more } });
        Children.Add(_grid);
        _close.Tick += (_, _) => { _close.Stop(); CloseAsked?.Invoke(); };
    }

    public void Show(IReadOnlyList<TrayIcon> icons)
    {
        _count.Text = Look.Count(icons.Count);
        var keep = icons.Select(Key).ToHashSet();
        foreach (var gone in _cells.Keys.Where(k => !keep.Contains(k)).ToList()) _cells.Remove(gone);
        var row = icons.Select(i =>
        {
            if (!_cells.TryGetValue(Key(i), out var cell)) _cells[Key(i)] = cell = MakeCell();
            cell.Tag = i;
            cell.ToolTip = i.Tip.Length > 28 || i.Tip.Contains('\n') ? i.Tip : null; // a short one fits in the header
            if (cell.IsMouseOver) Say(cell);
            AutomationProperties.SetName(cell, i.Tip);
            ((Image)cell.Child).Source = i.Picture as ImageSource;
            return cell;
        }).ToList();
        if (_grid.Children.Cast<UIElement>().SequenceEqual(row)) return; // only a picture or a tip: nothing moves
        _grid.Children.Clear();
        foreach (var cell in row) _grid.Children.Add(cell);
    }

    private static (nint, uint, Guid) Key(TrayIcon i) => i.Guid != Guid.Empty ? (0, 0, i.Guid) : (i.Window, i.Id, i.Guid);

    // The header says what the pointer is on.
    private void Say(Button? cell)
    {
        var tip = (cell?.Tag as TrayIcon)?.Tip.Split('\n')[0].Trim() ?? "";
        _title.Text = tip.Length > 0 ? tip : "Hidden icons";
        _title.SetResourceReference(TextBlock.ForegroundProperty, tip.Length > 0 ? "Dock.Text" : "Dock.Dim");
        _count.Visibility = tip.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private Button MakeCell()
    {
        var picture = new Image { Width = 20, Height = 20 };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        var cell = new Button(picture) { Width = Cell, Height = Cell, CornerRadius = new(14) };
        cell.MouseEnter += (_, _) => Say(cell);
        cell.MouseLeave += (_, _) => Say((Button?)null);
        cell.MouseDown += (_, e) =>
        {
            e.Handled = true;
            var icon = (TrayIcon)cell.Tag;
            if (e.ChangedButton == MouseButton.Left)
            {
                var twice = _first == Key(icon);
                _close.Stop();
                _first = twice ? null : Key(icon);
                Say(cell, twice ? TrayPress.LeftDouble : TrayPress.LeftDown, e);
            }
            else if (e.ChangedButton == MouseButton.Right) Say(cell, TrayPress.RightDown, e);
            else if (e.ChangedButton == MouseButton.Middle) Say(cell, TrayPress.MiddleDown, e);
        };
        cell.MouseUp += (_, e) =>
        {
            e.Handled = true;
            if (e.ChangedButton == MouseButton.Left)
            {
                Say(cell, TrayPress.LeftUp, e);
                if (_first is null) CloseAsked?.Invoke();
                else _close.Start(); // some programs only answer a double click: leave time for the second one
                return;
            }
            // The program's menu opens at the pointer, and would be under this list.
            if (e.ChangedButton is MouseButton.Right or MouseButton.Middle) CloseAsked?.Invoke();
            if (e.ChangedButton == MouseButton.Right) Say(cell, TrayPress.RightUp, e);
            else if (e.ChangedButton == MouseButton.Middle) Say(cell, TrayPress.MiddleUp, e);
        };
        return cell;
    }

    private Point _at;

    private void Say(Button cell, TrayPress press, MouseEventArgs e)
    {
        if (PresentationSource.FromVisual(cell) is not null) _at = cell.PointToScreen(e.GetPosition(cell));
        Pressed?.Invoke((TrayIcon)cell.Tag, press, _at);
    }

    /// <summary>The list closed: no late close of the next one.</summary>
    public void Done()
    {
        _close.Stop();
        Say((Button?)null);
    }

    private static T Docked<T>(T el, System.Windows.Controls.Dock side) where T : UIElement
    {
        DockPanel.SetDock(el, side);
        return el;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetDoubleClickTime();
    private static double DoubleClickMs() => GetDoubleClickTime();

    /// <summary>A place to press that lights up under the pointer.</summary>
    internal sealed class Button : Border
    {
        public Button(FrameworkElement child)
        {
            Child = child;
            Background = Brushes.Transparent;
            Motion.Press(this, child);
            MouseEnter += (_, _) => SetResourceReference(BackgroundProperty, "Dock.Hover");
            MouseLeave += (_, _) => Background = Brushes.Transparent;
        }
    }
}
