using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Core.Switcher;
using NotWin.Theme;

namespace NotWin.Switcher;

internal sealed record SwitchItem(nint Handle, string Name, string Title, ImageSource? Icon);

/// <summary>Where a live picture goes: <paramref name="Fill"/> crops it to the place, otherwise the place has its shape.</summary>
internal sealed record Slot(nint Handle, Border Place, double Radius, bool Fill, bool Ring);

/// <summary>
/// Alt+Tab as drawn in the approved mockup (2026-12-23): the picked window large on the left, the six around it on the
/// right, each with its number. Drawn at 1260 × 720 and scaled to the screen; the live pictures lie in <see cref="Slots"/>.
/// </summary>
internal sealed class SwitcherView : Grid
{
    public const int PerPage = 7;
    private const double W = 1260, Big = 760, BigH = 546, TileW = 229, TileH = 155;
    private readonly List<Slot> _slots = [];

    public event Action<int>? Take;
    public event Action<int>? CloseOne;
    public event Action? Leave;

    public IReadOnlyList<Slot> Slots => _slots;

    /// <param name="shape">A window's size, for the large picture's shape.</param>
    public void Draw(IReadOnlyList<SwitchItem> items, int at, Func<nint, (int W, int H)> shape)
    {
        using var dark = Look.Dark();
        _slots.Clear();
        Children.Clear();
        Background = Look.Clear;
        MouseLeftButtonUp -= OnEmpty;
        MouseLeftButtonUp += OnEmpty;
        var body = new Grid { Width = W, Height = 720, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        Children.Add(new Viewbox { Child = body, Margin = new(ActualWidth > 0 ? ActualWidth * 0.05 : 70, ActualHeight > 0 ? ActualHeight * 0.06 : 60, ActualWidth > 0 ? ActualWidth * 0.05 : 70, ActualHeight > 0 ? ActualHeight * 0.05 : 50) });
        if (items.Count == 0)
        {
            var none = Look.Words("Nothing open", 34, strong: true);
            none.HorizontalAlignment = HorizontalAlignment.Center;
            body.Children.Add(none);
            return;
        }
        var alone = items.Count == 1;
        var left = Main(items[at], at, shape(items[at].Handle));
        left.HorizontalAlignment = alone ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        body.Children.Add(left);
        if (!alone)
        {
            var right = new Canvas { Width = 2 * TileW + 16, Height = 640, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            var first = at / PerPage * PerPage;
            var place = 0;
            for (var i = first; i < Math.Min(items.Count, first + PerPage); i++)
            {
                if (i == at) continue;
                var t = Small(items[i], i);
                Canvas.SetLeft(t, place % 2 * (TileW + 16));
                Canvas.SetTop(t, place / 2 * (TileH + 46 + 18));
                right.Children.Add(t);
                place++;
            }
            body.Children.Add(right);
        }
        var hints = new List<UIElement> { Hint("Tab", "next") };
        if (!alone) hints.Add(Hint($"1-{Math.Min(9, items.Count)}", "jump"));
        hints.AddRange([Hint("Del", "close"), Hint("Esc", "stay")]);
        if (items.Count > PerPage) hints.Add(Look.Mono($"{at / PerPage + 1} of {(items.Count + PerPage - 1) / PerPage}", 13));
        var row = Look.Row([.. hints]);
        row.HorizontalAlignment = HorizontalAlignment.Center;
        row.VerticalAlignment = VerticalAlignment.Bottom;
        body.Children.Add(row);
    }

    private void OnEmpty(object sender, MouseButtonEventArgs e) { if (!e.Handled) Leave?.Invoke(); }

    private FrameworkElement Main(SwitchItem item, int index, (int W, int H) shape)
    {
        // The largest of its own shape; a small window is drawn larger than life so the picture stays the main thing.
        var (w, h) = shape is { W: > 0, H: > 0 } ? (shape.W * 100.0, shape.H * 100.0) : (Big, BigH);
        (w, h) = WindowOrder.Fit(w, h, Big, BigH);
        var place = Place(item, Math.Max(w, 160), Math.Max(h, 100), 26, false, true, index);
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Look.Words(item.Name, 19, strong: true), Look.Mono(item.Title, 12).Gap(top: 3) } };
        var close = Look.Round("x", $"Close {item.Name}", () => CloseOne?.Invoke(index), 42, 15, Look.Picked);
        var foot = Look.Columns("Auto 20 Auto 13 * 20 Auto", Look.Dots(Look.Count(index + 1), 7, 2.2), new Border(), Icon(item, 40), new Border(), names, new Border(), close);
        foot.Height = 76;
        foot.Margin = new(4, 18, 4, 0);
        foot.VerticalAlignment = VerticalAlignment.Top;
        var g = new Grid { Width = Big, Height = 640, VerticalAlignment = VerticalAlignment.Top };
        g.RowDefinitions.Add(new() { Height = GridLength.Auto });
        g.RowDefinitions.Add(new());
        g.Children.Add(place);
        g.Children.Add(foot.At(row: 1));
        return g;
    }

    private FrameworkElement Small(SwitchItem item, int index)
    {
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Look.Words(item.Name, strong: true), Look.Mono(item.Title, 10).Gap(top: 1) } };
        var foot = Look.Columns("Auto 12 *", Look.Dots(Look.Count(index + 1), 2.6, 0.9), new Border(), names);
        foot.Height = 36;
        foot.Margin = new(3, 10, 0, 0);
        var p = new StackPanel { Width = TileW, Background = Look.Clear, Cursor = Cursors.Hand, Children = { Place(item, TileW, TileH, 18, true, false, index), foot } };
        AutomationProperties.SetName(p, item.Name);
        p.MouseLeftButtonUp += (_, e) => { e.Handled = true; Take?.Invoke(index); };
        p.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; CloseOne?.Invoke(index); } };
        return p;
    }

    // Until its live picture lies on it (or when Windows has none), the place shows the app's icon.
    private Border Place(SwitchItem item, double w, double h, double radius, bool fill, bool ring, int index)
    {
        var b = new Border { Width = w, Height = h, CornerRadius = new(radius), Background = Look.Card, HorizontalAlignment = HorizontalAlignment.Center, Cursor = Cursors.Hand, Child = Icon(item, fill ? 44 : 96) };
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Take?.Invoke(index); };
        _slots.Add(new(item.Handle, b, radius, fill, ring));
        return b;
    }

    private static FrameworkElement Icon(SwitchItem item, double size) => item.Icon is { } i
        ? new Image { Source = i, Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        : Look.Icon("winw", size * 0.7, Look.Dim);

    public static FrameworkElement Hint(string key, string does) => Look.Row(
        new Border { CornerRadius = new(7), Background = Look.Picked, Padding = new(8, 4, 8, 4), Child = Look.Mono(key, 10.5, Look.Text) }, Look.Words(does, 13, Look.Dim).Gap(left: 8)).Gap(13, 0, 13, 0);
}
