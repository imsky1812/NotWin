using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NotWin.Apps.Tasks;

/// <summary>The last readings as columns of dots, the newest on the right with a red head.</summary>
internal sealed class DotWave(int columns, int rows, double pitch, double dot) : FrameworkElement
{
    private readonly double[] _shares = new double[columns];
    private readonly Brush _on = Look.Text, _off = Look.Unlit;

    public void Show(IReadOnlyList<double> shares)
    {
        for (var i = 0; i < columns; i++) _shares[i] = shares.Count - columns + i is >= 0 and var at ? Math.Clamp(shares[at], 0, 1) : 0;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size s) => new(columns * pitch - pitch + dot, rows * pitch - pitch + dot);

    protected override void OnRender(DrawingContext dc)
    {
        for (var x = 0; x < columns; x++)
        {
            var lit = _shares[x] <= 0 ? 0 : Math.Max(1, (int)Math.Round(_shares[x] * rows));
            for (var y = 0; y < rows; y++) dc.DrawEllipse(x == columns - 1 && y == lit - 1 ? Look.Accent : y < lit ? _on : _off, null, new(x * pitch + dot / 2, (rows - 1 - y) * pitch + dot / 2), dot / 2, dot / 2);
        }
    }
}

/// <summary>A long list of rows of one height; only the rows in sight exist, and they are filled again at every reading.</summary>
internal sealed class RowList<T> : Grid
{
    private readonly double _height;
    private readonly Func<(FrameworkElement Row, Action<T> Fill)> _make;
    private readonly Canvas _canvas = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly ScrollViewer _scroll;
    private readonly List<(FrameworkElement Row, Action<T> Fill)> _rows = [];
    private IReadOnlyList<T> _items = [];

    public RowList(double height, Func<(FrameworkElement, Action<T>)> make)
    {
        (_height, _make) = (height, make);
        _scroll = Look.Scroller(_canvas);
        _scroll.ScrollChanged += (_, _) => Fill();
        Children.Add(_scroll);
        SizeChanged += (_, _) => Fill();
    }

    public IReadOnlyList<T> Items { get => _items; set { _items = value; _canvas.Height = value.Count * _height; Fill(); } }

    public void Reveal(int at)
    {
        if (at < 0) return;
        if (at * _height < _scroll.VerticalOffset) _scroll.ScrollToVerticalOffset(at * _height);
        else if ((at + 1) * _height > _scroll.VerticalOffset + _scroll.ViewportHeight) _scroll.ScrollToVerticalOffset((at + 1) * _height - _scroll.ViewportHeight);
    }

    public void Fill()
    {
        var from = Math.Max(0, (int)(_scroll.VerticalOffset / _height));
        var n = Math.Clamp((int)Math.Ceiling((_scroll.ViewportHeight > 0 ? _scroll.ViewportHeight : ActualHeight) / _height) + 1, 0, Math.Max(0, _items.Count - from));
        while (_rows.Count < n)
        {
            var made = _make();
            made.Item1.Height = _height;
            _canvas.Children.Add(made.Item1);
            _rows.Add(made);
        }
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i].Row;
            row.Visibility = i < n ? Visibility.Visible : Visibility.Collapsed;
            if (i >= n) continue;
            row.Width = Math.Max(0, _scroll.ViewportWidth > 0 ? _scroll.ViewportWidth : ActualWidth);
            Canvas.SetTop(row, (from + i) * _height);
            _rows[i].Fill(_items[from + i]);
        }
    }
}
