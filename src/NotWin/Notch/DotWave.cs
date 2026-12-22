using System.Windows;
using System.Windows.Media;
using NotWin.Core.Notch;

namespace NotWin.Notch;

/// <summary>
/// The live sound as a wave of dots (redesign 2026-12-23): every <see cref="EqualizerModel"/> column grows the same
/// way up and down from the centre line, one dot when silent. Drawn in one pass and snapped to whole device pixels like
/// <see cref="DotMatrix"/>, so every dot is the same size at 125 %.
/// </summary>
public sealed class DotWave : FrameworkElement
{
    private const int Cols = EqualizerModel.Columns, Arm = EqualizerModel.Rows - 1;
    private readonly int[] _heights = Enumerable.Repeat(1, Cols).ToArray();

    public double Dot { get; init; } = 2.4;
    public double Gap { get; init; } = 1.5;
    public Brush On { get; init; } = Brushes.White;

    public DotWave() => SnapsToDevicePixels = true;

    public void Show(EqualizerModel model)
    {
        var changed = false;
        for (var c = 0; c < Cols; c++)
        {
            if (_heights[c] == model.Heights[c]) continue;
            _heights[c] = model.Heights[c];
            changed = true;
        }
        if (changed) InvalidateVisual();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var (dot, pitch) = DotCells.Grid(this, Dot, Gap);
        return new Size((Cols - 1) * pitch + dot, 2 * Arm * pitch + dot);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var (dot, pitch) = DotCells.Grid(this, Dot, Gap);
        var r = dot / 2;
        for (var c = 0; c < Cols; c++)
            for (var k = 1 - _heights[c]; k < _heights[c]; k++)
                dc.DrawEllipse(On, null, new Point(c * pitch + r, (Arm + k) * pitch + r), r, r);
    }
}

/// <summary>A level as a block of dots, filled column by column (the battery). Dots are whole device pixels.</summary>
public sealed class DotCells : FrameworkElement
{
    /// <summary>How many dots the plugged-in card has.</summary>
    public const int Power = 60;

    private int _lit;

    public int Columns { get; init; } = 5;
    public int Rows { get; init; } = 2;
    public double Dot { get; init; } = 3.2;
    public double Gap { get; init; } = 1.8;
    public Brush On { get; init; } = Brushes.White;
    public Brush Off { get; init; } = Brushes.DimGray;

    public int Lit
    {
        get => _lit;
        set
        {
            if (_lit == value) return;
            _lit = value;
            InvalidateVisual();
        }
    }

    public DotCells() => SnapsToDevicePixels = true;

    internal static (double Dot, double Pitch) Grid(Visual of, double dot, double gap)
    {
        var scale = VisualTreeHelper.GetDpi(of).DpiScaleX;
        if (scale <= 0) scale = 1;
        var dotPx = Math.Max(2, Math.Round(dot * scale));
        var gapPx = Math.Max(1, Math.Round(gap * scale));
        return (dotPx / scale, (dotPx + gapPx) / scale);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var (dot, pitch) = Grid(this, Dot, Gap);
        return new Size((Columns - 1) * pitch + dot, (Rows - 1) * pitch + dot);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var (dot, pitch) = Grid(this, Dot, Gap);
        var r = dot / 2;
        for (var i = 0; i < Columns * Rows; i++)
            dc.DrawEllipse(i < _lit ? On : Off, null, new Point(i / Rows * pitch + r, i % Rows * pitch + r), r, r);
    }
}
