using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NotWin.Theme;

/// <param name="Text">Empty: a dotted line.</param>
internal sealed record MenuRow(string Icon, string Text, Action? Act, string Keys = "", bool Ticked = false, bool Danger = false)
{
    public static MenuRow Line { get; } = new("", "", null);
}

/// <summary>A menu in the window's own style. Arrows, Enter and Esc work; a click elsewhere closes it.</summary>
internal sealed class FilesMenu : Grid
{
    private readonly List<(Border Row, MenuRow Item, Action<bool> Light)> _rows = [];
    private readonly Action _closed;
    private int _at = -1;

    public FilesMenu(IReadOnlyList<MenuRow> items, Point at, Size room, Action closed)
    {
        _closed = closed;
        Background = Look.Clear;
        Focusable = true;
        FocusVisualStyle = null;
        var list = new StackPanel();
        foreach (var item in items)
        {
            if (item.Text.Length == 0) { list.Children.Add(new DotRule().Gap(12, 6, 12, 6)); continue; }
            list.Children.Add(Make(item));
        }
        var card = new Border
        {
            Width = 256, CornerRadius = new(24), Background = Look.Float, BorderBrush = Look.Edge, BorderThickness = new(1), Padding = new(8),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = Look.Scroller(list), MaxHeight = Math.Max(120, room.Height - 24),
        };
        card.Measure(new(256, double.PositiveInfinity));
        var h = Math.Min(card.DesiredSize.Height, card.MaxHeight);
        card.Margin = new(Math.Clamp(at.X, 12, Math.Max(12, room.Width - 268)), Math.Clamp(at.Y, 12, Math.Max(12, room.Height - h - 12)), 0, 0);
        Children.Add(card);
        MouseDown += (_, e) => { if (!card.IsMouseOver) { e.Handled = true; Close(); } };
        PreviewKeyDown += OnKey;
        Loaded += (_, _) => Keyboard.Focus(this);
    }

    private Border Make(MenuRow item)
    {
        var ink = item.Danger ? Look.Danger : Look.Text;
        var row = new Border { Height = 35, CornerRadius = new(17), Padding = new(12, 0, 12, 0), Background = Look.Clear, Cursor = Cursors.Hand, Opacity = item.Act is null ? 0.4 : 1 };
        void Light(bool on)
        {
            row.Background = on ? Look.Text : Look.Clear;
            var c = on ? Look.Ink : ink;
            row.Child = Look.Columns("17 12 * Auto", Look.Icon(item.Icon, 17, c), new Border(), Look.Words(item.Text, 13.5, c, on), item.Ticked ? Look.Icon("check", 14, c) : Look.Mono(item.Keys, 10, on ? Look.Ink : Look.Dim));
        }
        Light(false);
        System.Windows.Automation.AutomationProperties.SetName(row, item.Text);
        var index = _rows.Count;
        _rows.Add((row, item, Light));
        row.MouseEnter += (_, _) => Go(index);
        row.MouseLeftButtonUp += (_, e) => { e.Handled = true; Run(index); };
        return row;
    }

    private void Go(int index)
    {
        if (_at == index) return;
        if (_at >= 0) _rows[_at].Light(false);
        _at = _rows[index].Item.Act is null ? -1 : index;
        if (_at >= 0) _rows[_at].Light(true);
    }

    private void Run(int index)
    {
        if (_rows[index].Item.Act is not { } act) return;
        Close();
        act();
    }

    private void Close() => _closed();

    private void OnKey(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Enter or Key.Space: if (_at >= 0) Run(_at); break;
            case Key.Down or Key.Up:
                for (int n = 0, i = _at; n < _rows.Count; n++)
                {
                    i = (i + (e.Key == Key.Down ? 1 : i < 0 ? 0 : -1) + _rows.Count) % _rows.Count;
                    if (_rows[i].Item.Act is null) continue;
                    Go(i);
                    _rows[i].Row.BringIntoView();
                    break;
                }
                break;
            default: e.Handled = false; break;
        }
    }
}

/// <summary>A question over the window. The first choice is the filled one; Esc gives the last.</summary>
internal sealed class Ask : Grid
{
    public Ask(string title, string body, IReadOnlyList<string> choices, string? all, Action<int, bool> answered, bool danger = false)
    {
        Background = Look.Veil;
        Focusable = true;
        FocusVisualStyle = null;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        var forAll = false;
        var done = false;
        void Answer(int i) { if (done) return; done = true; answered(i, forAll); }
        var words = Look.Words(body, 13.5, Look.Dim);
        words.TextWrapping = TextWrapping.Wrap;
        words.LineHeight = 20;
        var head = Look.Words(title, 21, strong: true);
        head.TextWrapping = TextWrapping.Wrap;
        var card = new StackPanel { Children = { head, words.Gap(top: 10) } };
        if (all is not null)
        {
            var mark = new Border { Width = 20, Height = 20, CornerRadius = new(10), BorderBrush = Look.Dim, BorderThickness = new(1.5) };
            var toggle = new Chip { Height = 32, Radius = new(16), Padding = new(6, 0, 12, 0), Margin = new(-6, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Content = Look.Row(mark, Look.Words(all).Gap(left: 10)) };
            toggle.Click += (_, _) =>
            {
                forAll = !forAll;
                mark.Background = forAll ? Look.Text : null;
                mark.Child = forAll ? new Grid { Children = { Look.Icon("check", 12, Look.Ink) } } : null;
            };
            card.Children.Add(toggle);
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 22, 0, 0) };
        for (var i = 0; i < choices.Count; i++)
        {
            var n = i;
            var b = Look.Pill(null, choices[i], () => Answer(n), i == 0, 40);
            if (i == 0 && danger) { b.Rest = Look.Red; ((TextBlock)b.Content).Foreground = Look.White; }
            b.Margin = new(0, 0, 8, 0);
            row.Children.Add(b);
        }
        card.Children.Add(row);
        Children.Add(new Border
        {
            Width = 440, CornerRadius = new(28), Background = Look.Float, BorderBrush = Look.Edge, BorderThickness = new(1), Padding = new(26, 24, 26, 24),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = card,
        });
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Answer(choices.Count - 1); } };
        // A question that destroys something starts on its harmless answer, so Enter alone never does it.
        Loaded += (_, _) => row.Children[danger ? choices.Count - 1 : 0].Focus();
    }
}
