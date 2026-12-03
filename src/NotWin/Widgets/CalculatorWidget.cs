using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Core.Widgets;
using NotWin.Notch;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// A Nothing-style calculator (Plan 15, user 2026-12-03): a dot-matrix display over round keys — monochrome digits, a
/// red operator column, like the dock's language rather than the macOS look it was inspired by. Click-only; the engine
/// is <see cref="Calculator"/>. 2×3 only, so the keypad has room.
/// </summary>
public sealed class CalculatorWidget : IDesktopWidget
{
    private enum Role { Digit, Util, Operator }

    private readonly Calculator _calc = new();
    private Border? _display;

    public WidgetKind Kind => WidgetKind.Calculator;

    public FrameworkElement Build(WidgetSize size)
    {
        var contentW = size.PxW - 32.0; // the card pads 16 all round
        var contentH = size.PxH - 32.0;
        const double displayH = 84, gap = 8;
        var cellW = contentW / 4.0;
        var cellH = (contentH - displayH - gap) / 5.0;
        var d = Math.Max(24, Math.Min(cellW, cellH) - 8); // round-key diameter, with a little room in its cell

        var grid = new Grid();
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
        // The dot-matrix number fills the display height and shrinks to fit when it gets long (right-aligned).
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
        NotWin.Theme.Motion.Hover(btn); // a small press/lift, like the notch tiles
        return new Grid { Children = { btn } }; // centre the round key in its cell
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

    public void Dispose() { }
}
