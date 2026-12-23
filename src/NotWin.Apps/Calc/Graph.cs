using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Core.Calc;

namespace NotWin.Apps.Calc;

/// <summary>The sheet of the graphs: dots for the squares, a line for each function. Drag moves it, the wheel zooms where the pointer is.</summary>
internal sealed class Graph : FrameworkElement
{
    private readonly Brush[] _inks = [Look.Accent, Look.Text, Look.Dim];
    private Point? _held;
    private (double X, double Y) _heldAt;
    private Point? _over;

    public Curve?[] Curves { get; set; } = [null, null, null];
    public double X { get; private set; } // the middle
    public double Y { get; private set; }
    public double Across { get; private set; } = 20; // how much of x fits in the width
    public (double X, double Y, double Across) Place { get => (X, Y, Across); set { (X, Y, Across) = value; InvalidateVisual(); } }

    /// <summary>What the pointer is over: x and each function's value, or null.</summary>
    public event Action<double?>? Read;

    public Graph()
    {
        ClipToBounds = true;
        Cursor = Cursors.Cross;
        MouseWheel += (_, e) => { e.Handled = true; Zoom(Math.Pow(1.18, -e.Delta / 120.0), e.GetPosition(this)); };
        MouseLeftButtonDown += (_, e) => { (_held, _heldAt) = (e.GetPosition(this), (X, Y)); CaptureMouse(); };
        MouseLeftButtonUp += (_, _) => { _held = null; ReleaseMouseCapture(); };
        MouseMove += (_, e) =>
        {
            var p = e.GetPosition(this);
            if (_held is { } h) (X, Y) = (Bound(_heldAt.X - (p.X - h.X) * Unit), Bound(_heldAt.Y + (p.Y - h.Y) * Unit));
            Over(p);
        };
        MouseLeave += (_, _) => Over(null);
    }

    private static double Bound(double v) => Math.Clamp(v, -1e9, 1e9);
    private double Unit => Across / Math.Max(1, ActualWidth); // of x for one pixel; the same upwards, so circles stay round

    public void Home() => Place = (0, 0, 20);

    public void Zoom(double by, Point? at = null)
    {
        var p = at ?? new(ActualWidth / 2, ActualHeight / 2);
        var (x, y) = (AtX(p.X), AtY(p.Y));
        Across = Math.Clamp(Across * by, 1e-4, 1e8);
        (X, Y) = (Bound(x - (p.X - ActualWidth / 2) * Unit), Bound(y + (p.Y - ActualHeight / 2) * Unit));
        InvalidateVisual();
    }

    internal void Over(Point? p)
    {
        _over = p;
        Read?.Invoke(p is { } q ? AtX(q.X) : null);
        InvalidateVisual();
    }

    private double AtX(double px) => X + (px - ActualWidth / 2) * Unit;
    private double AtY(double py) => Y - (py - ActualHeight / 2) * Unit;
    private double PxOf(double x) => ActualWidth / 2 + (x - X) / Unit;
    private double PyOf(double y) => Math.Clamp(ActualHeight / 2 - (y - Y) / Unit, -5000, 5000);

    /// <summary>x to the pointer's own precision, not more.</summary>
    public string Says(double v) => Curve.Says(v, Unit * 5);

    protected override void OnRender(DrawingContext dc)
    {
        var (w, h) = (ActualWidth, ActualHeight);
        if (w < 10 || h < 10) return;
        dc.DrawRectangle(Look.Clear, null, new(0, 0, w, h));
        var step = Curve.Step(Across, 8);
        var small = step / 5;
        for (var x = Math.Ceiling(AtX(0) / small) * small; x <= AtX(w); x += small) if (OnLine(x, step)) for (var y = Math.Ceiling(AtY(h) / small) * small; y <= AtY(0); y += small) Dot(x, y);
        for (var y = Math.Ceiling(AtY(h) / step) * step; y <= AtY(0); y += step) for (var x = Math.Ceiling(AtX(0) / small) * small; x <= AtX(w); x += small) if (!OnLine(x, step)) Dot(x, y);
        void Dot(double x, double y) => dc.DrawEllipse(Look.Unlit, null, new(PxOf(x), PyOf(y)), 0.9, 0.9);

        var axis = Look.Freeze(new Pen(Look.Dim, 1));
        var (ox, oy) = (Math.Round(PxOf(0)) + 0.5, Math.Round(PyOf(0)) + 0.5);
        if (oy > 0 && oy < h) dc.DrawLine(axis, new(0, oy), new(w, oy));
        if (ox > 0 && ox < w) dc.DrawLine(axis, new(ox, 0), new(ox, h));
        // The figures stay in sight when the axis is not.
        for (var x = Math.Ceiling(AtX(0) / step) * step; x <= AtX(w); x += step)
            if (Math.Abs(x) > step / 1000 && Text(Curve.Says(x, step)) is var t && PxOf(x) - t.Width / 2 is > 4 and var px && px + t.Width < w - 4) dc.DrawText(t, new(px, Math.Clamp(oy + 4, 4, h - t.Height - 4)));
        for (var y = Math.Ceiling(AtY(h) / step) * step; y <= AtY(0); y += step)
            if (Math.Abs(y) > step / 1000 && Text(Curve.Says(y, step)) is var t && PyOf(y) - t.Height / 2 is > 4 and var py && py + t.Height < h - 4) dc.DrawText(t, new(Math.Clamp(ox + 6, 6, w - t.Width - 6), py));

        for (var i = Curves.Length - 1; i >= 0; i--)
        {
            if (Curves[i] is not { } c) continue;
            var pen = Look.Freeze(new Pen(_inks[i], 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
            var g = new StreamGeometry();
            using (var s = g.Open())
                foreach (var part in c.Line(AtX(0), AtX(w), (int)w, h * Unit))
                {
                    s.BeginFigure(new(PxOf(part[0].X), PyOf(part[0].Y)), false, false);
                    s.PolyLineTo([.. part.Skip(1).Select(p => new Point(PxOf(p.X), PyOf(p.Y)))], true, true);
                }
            dc.DrawGeometry(null, pen, Look.Freeze(g));
        }
        if (_over is not { } o || _held is not null) return;
        for (var i = Curves.Length - 1; i >= 0; i--)
            if (Curves[i]?.At(AtX(o.X)) is { } y && double.IsFinite(y) && PyOf(y) is >= 0 and var py && py <= h) dc.DrawEllipse(_inks[i], Look.Freeze(new Pen(Look.Card, 2)), new(o.X, py), 6, 6);
    }

    private static bool OnLine(double x, double step) => Math.Abs(x / step - Math.Round(x / step)) < 0.01;

    private FormattedText Text(string s) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new(Look.Mono("").FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 10, Look.Dim, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
