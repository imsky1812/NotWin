using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NotWin.Tools;

internal enum MarkTool { None, Pencil, Arrow, Box, Marker, Blur }

/// <summary>One thing drawn on a picture; points and width in the picture's pixels.</summary>
internal sealed record Mark(MarkTool Tool, Color Ink, double Width, List<Point> Points);

/// <summary>What was drawn on a picture, with undo. Draws itself over the picture and into the saved one alike.</summary>
internal sealed class Marks(BitmapSource picture)
{
    private readonly List<Mark> _done = [], _undone = [];
    private readonly Dictionary<Mark, (Rect At, ImageSource Tiles)> _tiles = [];

    public IReadOnlyList<Mark> All => _done;
    public Mark? Now { get; private set; }
    public bool CanRedo => _undone.Count > 0;
    public event Action? Changed;

    public void Begin(MarkTool tool, Color ink, double width, Point at)
    {
        Now = new(tool, ink, width, [at, at]);
        Changed?.Invoke();
    }

    public void Move(Point to)
    {
        if (Now is not { } m) return;
        if (m.Tool is MarkTool.Pencil or MarkTool.Marker) { if ((m.Points[^1] - to).Length >= 1) m.Points.Add(to); }
        else m.Points[1] = to;
        _tiles.Remove(m);
        Changed?.Invoke();
    }

    public void End()
    {
        if (Now is { } m && (m.Tool is MarkTool.Pencil or MarkTool.Marker || (m.Points[0] - m.Points[1]).Length > 3)) { _done.Add(m); _undone.Clear(); }
        Now = null;
        Changed?.Invoke();
    }

    public void Undo() { if (_done.Count > 0) { _undone.Add(_done[^1]); _done.RemoveAt(_done.Count - 1); Changed?.Invoke(); } }
    public void Redo() { if (_undone.Count > 0) { _done.Add(_undone[^1]); _undone.RemoveAt(_undone.Count - 1); Changed?.Invoke(); } }
    public void Clear() { _done.Clear(); _undone.Clear(); Now = null; Changed?.Invoke(); }

    public void Draw(DrawingContext dc)
    {
        foreach (var m in _done) Draw(dc, m);
        if (Now is { } now) Draw(dc, now);
    }

    private void Draw(DrawingContext dc, Mark m)
    {
        var ink = m.Tool == MarkTool.Marker ? Color.FromArgb(0x66, m.Ink.R, m.Ink.G, m.Ink.B) : m.Ink;
        var pen = new Pen(new SolidColorBrush(ink), m.Width * (m.Tool == MarkTool.Marker ? 5 : 1)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        var (a, b) = (m.Points[0], m.Points[^1]);
        switch (m.Tool)
        {
            case MarkTool.Pencil or MarkTool.Marker:
                dc.DrawGeometry(null, pen, new PathGeometry([new PathFigure(a, [new PolyLineSegment(m.Points.Skip(1), true)], false)]));
                break;
            case MarkTool.Box:
                var r = new Rect(a, b);
                var round = Math.Min(m.Width * 3, Math.Min(r.Width, r.Height) / 2);
                dc.DrawRoundedRectangle(null, pen, r, round, round);
                break;
            case MarkTool.Arrow:
                dc.DrawLine(pen, a, b);
                var back = a - b;
                if (back.Length < 1) break;
                back *= Math.Min(m.Width * 6, back.Length * 0.6) / back.Length;
                foreach (var turn in new[] { 32.0, -32.0 })
                {
                    var t = Matrix.Identity;
                    t.Rotate(turn);
                    dc.DrawLine(pen, b, b + back * t);
                }
                break;
            case MarkTool.Blur:
                if (Tiles(m, new Rect(a, b)) is not var (at, tiles)) break;
                var g = new DrawingGroup();
                RenderOptions.SetBitmapScalingMode(g, BitmapScalingMode.NearestNeighbor);
                g.Children.Add(new ImageDrawing(tiles, at));
                dc.DrawDrawing(g);
                break;
        }
    }

    // Coarse squares, each the average of what was there: nothing can be read back out of them.
    private (Rect, ImageSource)? Tiles(Mark m, Rect r)
    {
        if (_tiles.TryGetValue(m, out var have)) return have;
        var cell = (int)Math.Max(10, m.Width * 3.2);
        r.Intersect(new Rect(0, 0, picture.PixelWidth, picture.PixelHeight));
        if (r.IsEmpty || r.Width < 1 || r.Height < 1) return null;
        int x0 = (int)r.X, y0 = (int)r.Y, w = Math.Max(1, (int)r.Width), h = Math.Max(1, (int)r.Height);
        w = Math.Min(w, picture.PixelWidth - x0);
        h = Math.Min(h, picture.PixelHeight - y0);
        var px = new byte[w * h * 4];
        Bgr().CopyPixels(new Int32Rect(x0, y0, w, h), px, w * 4, 0);
        int cols = (w + cell - 1) / cell, rows = (h + cell - 1) / cell;
        var o = new byte[cols * rows * 4];
        for (var cy = 0; cy < rows; cy++)
            for (var cx = 0; cx < cols; cx++)
            {
                long b = 0, g = 0, d = 0, n = 0;
                for (var y = cy * cell; y < Math.Min(h, (cy + 1) * cell); y++)
                    for (var x = cx * cell; x < Math.Min(w, (cx + 1) * cell); x++, n++)
                    {
                        var i = (y * w + x) * 4;
                        b += px[i]; g += px[i + 1]; d += px[i + 2];
                    }
                var k = (cy * cols + cx) * 4;
                (o[k], o[k + 1], o[k + 2]) = ((byte)(b / n), (byte)(g / n), (byte)(d / n));
            }
        var tiles = BitmapSource.Create(cols, rows, 96, 96, PixelFormats.Bgr32, null, o, cols * 4);
        tiles.Freeze();
        var made = (new Rect(x0, y0, w, h), (ImageSource)tiles);
        if (m != Now) _tiles[m] = made;
        return made;
    }

    private BitmapSource? _bgr;
    private BitmapSource Bgr() => _bgr ??= picture.Format == PixelFormats.Bgr32 ? picture : new FormatConvertedBitmap(picture, PixelFormats.Bgr32, null, 0);

    /// <summary>The picture with everything on it, cut to <paramref name="part"/>; outside <paramref name="shape"/> it is see-through.</summary>
    public BitmapSource Render(Int32Rect part, Geometry? shape = null)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(-part.X, -part.Y));
            if (shape is not null) dc.PushClip(shape);
            dc.PushClip(new RectangleGeometry(new Rect(part.X, part.Y, part.Width, part.Height)));
            dc.DrawImage(picture, new Rect(0, 0, picture.PixelWidth, picture.PixelHeight));
            Draw(dc);
        }
        var b = new RenderTargetBitmap(part.Width, part.Height, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        b.Freeze();
        return b;
    }
}

/// <summary>Shows the marks over their picture, at the picture's size on screen.</summary>
internal sealed class MarkLayer : FrameworkElement
{
    private readonly Marks _marks;
    private readonly double _zoom;

    public MarkLayer(Marks marks, double zoom)
    {
        (_marks, _zoom, IsHitTestVisible) = (marks, zoom, false);
        marks.Changed += InvalidateVisual;
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(new ScaleTransform(_zoom, _zoom));
        _marks.Draw(dc);
    }
}
