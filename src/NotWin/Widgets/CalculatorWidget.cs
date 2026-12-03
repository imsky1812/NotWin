using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Core;
using NotWin.Core.Widgets;
using NotWin.Notch;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// A Nothing-style calculator (Plan 15, user 2026-12-03). The widget is a small button tile (a dot calculator icon);
/// tapping it opens the keypad in a popup next to it (<see cref="CalculatorPopup"/>), the way the folder and notes
/// widgets open their own windows. The engine (<see cref="Calculator"/>) is kept so a reopen shows the last result.
/// </summary>
public sealed class CalculatorWidget : IDesktopWidget
{
    private readonly Calculator _calc = new();
    private RectI _screen;
    private CalculatorPopup? _popup;

    public WidgetKind Kind => WidgetKind.Calculator;

    public FrameworkElement Build(WidgetSize size)
    {
        var icon = new DotArtView { Rows = DotArt.Rows("calc"), Dot = 3, Gap = 1.3, Fill = WidgetTheme.Text, HorizontalAlignment = HorizontalAlignment.Center };
        FrameworkElement content;
        if (size.W >= 2)
        {
            icon.Margin = new Thickness(0, 0, 12, 0);
            var label = WidgetTheme.Body("Calculator", 14, FontWeights.SemiBold);
            label.VerticalAlignment = VerticalAlignment.Center;
            content = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Children = { icon, label },
            };
        }
        else
        {
            var label = WidgetTheme.Label("CALC");
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.Margin = new Thickness(0, 6, 0, 0);
            content = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { icon, label } };
        }

        var tile = new Border { Background = System.Windows.Media.Brushes.Transparent, Cursor = Cursors.Hand, Child = content };
        tile.MouseLeftButtonUp += (_, e) => { e.Handled = true; OpenPopup(); };
        return tile;
    }

    public void Placed(RectI screen, RectI monitor) => _screen = screen;

    private void OpenPopup()
    {
        _popup?.CloseIfOpen();
        _popup = CalculatorPopup.Show(_calc, _screen);
    }

    public void Dispose() => _popup?.CloseIfOpen();
}

/// <summary>The calculator keypad, in a popup next to the widget: a dot-matrix display over round keys (red operators).</summary>
public sealed class CalculatorPopup : WidgetPopupWindow
{
    private enum Role { Digit, Util, Operator }

    private readonly Calculator _calc;
    private Border? _display;

    private CalculatorPopup(Calculator calc)
    {
        _calc = calc;
        Content = new Border
        {
            Background = WidgetTheme.Popup, BorderBrush = WidgetTheme.Edge, BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(26), Padding = new Thickness(14), Child = Keypad(),
        };
    }

    public static CalculatorPopup Show(Calculator calc, RectI widget)
    {
        var popup = new CalculatorPopup(calc);
        popup.ShowNear(widget);
        return popup;
    }

    private FrameworkElement Keypad()
    {
        const double w = 252, h = 392, displayH = 84, gap = 8;
        var d = Math.Min(w / 4.0, (h - displayH - gap) / 5.0) - 8;

        var grid = new Grid { Width = w, Height = h };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(displayH) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(gap) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        _display = new Border { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetRow(_display, 0);
        grid.Children.Add(_display);

        var keypad = new UniformGrid { Rows = 5, Columns = 4 };
        foreach (var key in Keys()) keypad.Children.Add(Cell(key.Label, key.Role, key.Act, d));
        Grid.SetRow(keypad, 2);
        grid.Children.Add(keypad);

        RefreshDisplay();
        return grid;
    }

    private IEnumerable<(string Label, Role Role, Action Act)> Keys() =>
    [
        ("AC", Role.Util, _calc.Clear), ("⌫", Role.Util, _calc.Back), ("%", Role.Util, _calc.Percent), ("÷", Role.Operator, () => _calc.Operator(CalcOp.Divide)),
        ("7", Role.Digit, () => _calc.Digit(7)), ("8", Role.Digit, () => _calc.Digit(8)), ("9", Role.Digit, () => _calc.Digit(9)), ("×", Role.Operator, () => _calc.Operator(CalcOp.Multiply)),
        ("4", Role.Digit, () => _calc.Digit(4)), ("5", Role.Digit, () => _calc.Digit(5)), ("6", Role.Digit, () => _calc.Digit(6)), ("−", Role.Operator, () => _calc.Operator(CalcOp.Subtract)),
        ("1", Role.Digit, () => _calc.Digit(1)), ("2", Role.Digit, () => _calc.Digit(2)), ("3", Role.Digit, () => _calc.Digit(3)), ("+", Role.Operator, () => _calc.Operator(CalcOp.Add)),
        ("±", Role.Util, _calc.Negate), ("0", Role.Digit, () => _calc.Digit(0)), (".", Role.Digit, _calc.Dot), ("=", Role.Operator, _calc.Equals),
    ];

    private void RefreshDisplay()
    {
        if (_display is null) return;
        if (_calc.Display == "Error")
        {
            _display.Child = new TextBlock
            {
                Text = "Error", Foreground = TileChrome.Red, FontFamily = TileChrome.Font, FontSize = 30, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            };
            return;
        }
        _display.Child = new Viewbox
        {
            Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Child = new DotMatrix { Text = _calc.Display, Dot = 3, Gap = 1, Fill = WidgetTheme.Text },
        };
    }

    private FrameworkElement Cell(string label, Role role, Action act, double d)
    {
        var (bg, fg) = Fills(role);
        var btn = new Border
        {
            Width = d, Height = d, CornerRadius = new CornerRadius(d / 2), Background = bg, Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = label, Foreground = fg, FontFamily = TileChrome.Font, FontWeight = FontWeights.Medium,
                FontSize = d * (role == Role.Operator ? 0.46 : 0.4),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        btn.MouseEnter += (_, _) => btn.Background = role == Role.Operator ? RedHover : KeyHover;
        btn.MouseLeave += (_, _) => btn.Background = bg;
        btn.MouseLeftButtonUp += (_, e) => { e.Handled = true; Run(act); };
        NotWin.Theme.Motion.Hover(btn);
        return new Grid { Children = { btn } };
    }

    private void Run(Action act)
    {
        try { act(); }
        catch (Exception ex) { Log.Error("calculator key failed", ex); }
        RefreshDisplay();
    }

    private static (Brush Bg, Brush Fg) Fills(Role role) => role switch
    {
        Role.Operator => (TileChrome.Red, White),
        Role.Util => (KeyBg, WidgetTheme.Dim),
        _ => (KeyBg, WidgetTheme.Text),
    };

    private static Brush White => TileChrome.Frozen(0xFF, 0xFF, 0xFF);
    private static Brush KeyBg => WidgetTheme.Light ? TileChrome.Frozen(0xDD, 0xDD, 0xDD) : TileChrome.Frozen(0x2E, 0x2E, 0x2E);
    private static Brush KeyHover => WidgetTheme.Light ? TileChrome.Frozen(0xD2, 0xD2, 0xD2) : TileChrome.Frozen(0x38, 0x38, 0x38);
    private static Brush RedHover => TileChrome.Frozen(0xB3, 0x15, 0x1B);
}
