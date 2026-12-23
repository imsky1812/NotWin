using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NotWin.Core.Snap;
using NotWin.Theme;

namespace NotWin.Snap;

/// <summary>The layouts in small. It never gets the mouse (the dragged window has it): the pointer is given to it.</summary>
internal sealed class SnapView : Border
{
    private const double CellW = 92, CellH = 58, Between = 14, Gap = 3;
    private readonly List<(SnapZone Zone, Rect Place, Border Cell)> _cells = [];
    private readonly Canvas _canvas = new();
    private int _at = -1;

    public SnapZone? Picked => _at < 0 ? null : _cells[_at].Zone;

    public SnapView(IReadOnlyList<IReadOnlyList<SnapZone>> layouts)
    {
        (CornerRadius, Background, BorderBrush, BorderThickness, Padding) = (new(28), Look.Float, Look.Edge, new(1), new(18));
        (_canvas.Width, _canvas.Height) = (layouts.Count * CellW + (layouts.Count - 1) * Between, CellH);
        for (var i = 0; i < layouts.Count; i++)
            foreach (var z in layouts[i])
            {
                var r = new Rect(i * (CellW + Between) + z.X * (CellW + Gap), z.Y * (CellH + Gap), z.W * (CellW + Gap) - Gap, z.H * (CellH + Gap) - Gap);
                var cell = new Border { Width = r.Width, Height = r.Height, CornerRadius = new(7), Background = Look.Unlit };
                Canvas.SetLeft(cell, r.X);
                Canvas.SetTop(cell, r.Y);
                _canvas.Children.Add(cell);
                _cells.Add((z, r, cell));
            }
        Child = _canvas;
    }

    /// <summary>The pointer, from the view's corner; null: elsewhere. True: another place is lit.</summary>
    public bool Point(Point? p)
    {
        var at = -1;
        if (p is { } q && q.X >= 0 && q.Y >= 0 && q.X <= ActualWidth && q.Y <= ActualHeight)
        {
            // The space between two belongs to the nearer one.
            var on = new Point(q.X - Padding.Left - 1, q.Y - Padding.Top - 1);
            at = Enumerable.Range(0, _cells.Count).MinBy(i => Away(_cells[i].Place, on));
        }
        if (at == _at) return false;
        if (_at >= 0) _cells[_at].Cell.Background = Look.Unlit;
        if (at >= 0) _cells[at].Cell.Background = Look.Accent;
        _at = at;
        return true;
    }

    private static double Away(Rect r, Point p)
    {
        var (dx, dy) = (Math.Max(Math.Max(r.Left - p.X, p.X - r.Right), 0), Math.Max(Math.Max(r.Top - p.Y, p.Y - r.Bottom), 0));
        return dx * dx + dy * dy;
    }
}
