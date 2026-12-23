using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using NotWin.Core.Notch;
using NotWin.Core.Widgets;
using NotWin.Notch;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>How text or dots sit on their x: starting there, centred on it, or ending there.</summary>
internal enum At { Start, Middle, End }

/// <summary>What a <see cref="Face"/> is drawn in: text, labels, unlit dots, and the mark cut out of a filled shape.</summary>
internal sealed record Inks(Brush Text, Brush Dim, Brush Unlit, Brush Cut)
{
    public static Inks Widgets => new(WidgetTheme.Text, WidgetTheme.Dim, WidgetTheme.Unlit, WidgetTheme.Popup);
    public static Inks Notch => new(DashChrome.Text, DashChrome.Dim, DashChrome.Unlit, DashChrome.Dark);
}

/// <summary>
/// The surface the redesigned widget faces are drawn on (user 2026-12-22, "NotWin widget redesign"): the whole tile in its
/// own pixels, (0, 0) the card's outer corner, so a face reads like its mockup. Text is placed by its baseline. Things are
/// normal elements, so clicks, tooltips and in-place updates work as anywhere else.
/// </summary>
internal sealed class Face : Canvas
{
    private readonly double _w;

    private Face(WidgetSize size, double inset) : this(size.PxW, size.PxH, inset, Inks.Widgets) { }

    private Face(double w, double h, double inset, Inks inks)
    {
        Inks = inks;
        _w = Width = w;
        Height = h;
        Margin = new Thickness(-inset); // cancels the card's padding and edge
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
    }

    /// <summary>A face inside the normal card (padding 16 + edge 1.5).</summary>
    public static Face Card(WidgetSize size) => new(size, 17.5);

    /// <summary>A face inside a round card (padding 10, and its edge except on red).</summary>
    public static Face Round(WidgetSize size, Surface surface = Surface.Dark) => new(size, surface == Surface.Red ? 10 : 11.5);

    /// <summary>A face without a card.</summary>
    public static Face Bare(WidgetSize size) => new(size, 0);

    /// <summary>A notch tile's face, inside <see cref="DashChrome.Card"/> (its edge is 1).</summary>
    public static Face Tile(TileSize size)
    {
        var (w, h) = TileRules.Cells(size);
        return new Face(w * 94 - 10, h * 94 - 10, 1, Inks.Notch);
    }

    /// <summary>A closed notch state, inside the pill's 1 px edge.</summary>
    public static Face Pill(double w, double h) => new(w, h, 1, Inks.Notch);

    /// <summary>Part of a notch tile that is laid out on its own (a row in a list).</summary>
    public static Face Strip(double w, double h) => new(w, h, 0, Inks.Notch);

    /// <summary>The colours this face is drawn in.</summary>
    public Inks Inks { get; }

    /// <summary>Puts any element with its top at <paramref name="y"/>.</summary>
    public T Put<T>(T e, double x, double y, At at = At.Start) where T : FrameworkElement
    {
        FrameworkElement placed = e;
        if (at == At.Middle)
        {
            e.HorizontalAlignment = HorizontalAlignment.Center;
            placed = new Grid { Width = 600, Children = { e } };
            SetLeft(placed, x - 300);
        }
        else if (at == At.End) SetRight(placed, _w - x);
        else SetLeft(placed, x);
        SetTop(placed, y);
        Children.Add(placed);
        return e;
    }

    /// <summary>Dot-matrix text with a red colon; wider than <paramref name="max"/> it is drawn smaller, on the same baseline.</summary>
    public DotMatrix Dots(string text, double x, double y, double dot, double gap, Brush? fill = null, At at = At.Start, double max = double.PositiveInfinity)
    {
        var width = DotsWidth(text, dot, gap);
        if (width > max)
        {
            var k = max / width;
            y += (1 - k) * (DotFont.Rows * (dot + gap) - gap);
            (dot, gap) = (dot * k, gap * k);
        }
        return Put(new DotMatrix { Text = text, Dot = dot, Gap = gap, Fill = fill ?? Inks.Text, ColonFill = TileChrome.Accent }, x, y, at);
    }

    /// <summary>How wide <paramref name="text"/> is in dots.</summary>
    public static double DotsWidth(string text, double dot, double gap) => DotFont.ColumnsFor(text) * (dot + gap) - gap;

    /// <summary>Text in the widgets' sans face; longer than <paramref name="max"/> it is cut with an ellipsis.</summary>
    public TextBlock Text(string text, double x, double baseline, double size, FontWeight? weight = null, Brush? brush = null, At at = At.Start,
        double max = double.PositiveInfinity, FontFamily? font = null)
    {
        var family = font ?? TileChrome.Font;
        var t = new TextBlock
        {
            Text = text, FontFamily = family, FontSize = size, FontWeight = weight ?? FontWeights.Normal, Foreground = brush ?? Inks.Text,
            TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = max,
        };
        return Put(t, x, baseline - family.Baseline * size, at);
    }

    /// <summary>A small upper-case mono label.</summary>
    public TextBlock Label(string text, double x, double baseline, Brush? brush = null, At at = At.Start, double size = 11, double max = double.PositiveInfinity) =>
        Text(text.ToUpperInvariant(), x, baseline, size, null, brush ?? Inks.Dim, at, max, TileChrome.Mono);

    /// <summary>Text on up to <paramref name="lines"/> lines, the first one's baseline at <paramref name="baseline"/>.</summary>
    public TextBlock Lines(string text, double x, double baseline, double width, int lines, double size, double height, Brush? brush = null)
    {
        var t = Text(text, x, baseline, size, FontWeights.Medium, brush);
        t.LineHeight = height;
        t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        // Taken before wrapping: BaselineOffset is the last line's, and this places the first.
        t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        SetTop(t, baseline - t.BaselineOffset);
        t.TextWrapping = TextWrapping.Wrap;
        t.Width = width;
        t.MaxHeight = lines * height + 1;
        t.Measure(new Size(width, double.PositiveInfinity));
        return t;
    }

    /// <summary>Moves something already placed down by <paramref name="dy"/>.</summary>
    public void Move(FrameworkElement e, double dy) => SetTop(e, GetTop(e) + dy);

    public FrameworkElement Icon(string name, double x, double y, double size, Brush? stroke = null, Brush? fill = null) =>
        Put(TileChrome.Icon(name, size, stroke ?? Inks.Text, fill), x, y);

    public Ellipse Circle(double cx, double cy, double r, Brush? fill, Brush? stroke = null, double width = 0) =>
        Put(new Ellipse { Width = 2 * r, Height = 2 * r, Fill = fill, Stroke = stroke, StrokeThickness = width }, cx - r, cy - r);

    public Border Box(double x, double y, double w, double h, double r, Brush fill) =>
        Put(new Border { Width = w, Height = h, CornerRadius = new CornerRadius(r), Background = fill }, x, y);

    public Line Line(double x1, double y1, double x2, double y2, Brush stroke, double width)
    {
        var l = new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = stroke, StrokeThickness = width, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        Children.Add(l);
        return l;
    }

    /// <summary>Loose dots, centres in tile pixels.</summary>
    public void Field(IEnumerable<(double X, double Y)> centres, double dot, Brush fill) =>
        Children.Add(new DotField([.. centres.Select(c => new Point(c.X, c.Y))], dot, fill) { IsHitTestVisible = false });

    public void Dot(double cx, double cy, double dot, Brush fill) => Field([(cx, cy)], dot, fill);

    /// <summary>A row of <paramref name="count"/> dots over <paramref name="width"/>, the first <paramref name="lit"/> lit (centre line at <paramref name="y"/>).</summary>
    public void Bar(double x, double y, double width, int count, int lit, double dot, Brush? on = null, Brush? off = null, Brush? head = null)
    {
        var pitch = count > 1 ? (width - dot) / (count - 1) : 0;
        (double, double) P(int i) => (x + dot / 2 + i * pitch, y);
        Field(Enumerable.Range(0, count).Skip(lit).Select(P), dot, off ?? Inks.Unlit);
        Field(Enumerable.Range(0, Math.Min(lit, count)).Select(P), dot, on ?? Inks.Text);
        if (head is not null && lit > 0) Field([P(Math.Min(lit, count) - 1)], dot * 1.9, head);
    }

    /// <summary>A faint dotted rule.</summary>
    public void Rule(double x, double y, double width, double pitch = 6, double dot = 1.8) =>
        Field(Enumerable.Range(0, (int)(width / pitch) + 1).Select(i => (x + dot / 2 + i * pitch, y)), dot, Inks.Unlit);

    public DotRingView Ring(double cx, double cy, double r, int count, double dot, int lit, Brush? on = null, Brush? head = null, Brush? off = null) =>
        Put(new DotRingView { Count = count, Radius = r, Dot = dot, Lit = lit, LitFill = on ?? Inks.Text, DimFill = off ?? Inks.Unlit, Head = head },
            cx - r - dot / 2, cy - r - dot / 2);

    public DotTrackView Track(double x, double y, double w, double h, double r, int count, double dot) =>
        Put(new DotTrackView(w, h, r, count, dot) { On = Inks.Text, Off = Inks.Unlit, Head = TileChrome.Accent }, x - dot, y - dot);

    /// <summary>A ring of short strokes from <paramref name="r1"/> to <paramref name="r2"/>, the first <paramref name="lit"/> lit.</summary>
    public void Ticks(double cx, double cy, double r1, double r2, int count, int lit, double width, Brush on)
    {
        for (var i = 0; i < count; i++)
        {
            var (a, b) = (Polar(cx, cy, r1, i * 360.0 / count), Polar(cx, cy, r2, i * 360.0 / count));
            Line(a.X, a.Y, b.X, b.Y, i < lit ? on : Inks.Unlit, width);
        }
    }

    /// <summary>A round play / pause button (the whole tile takes the click).</summary>
    public PlayMark Play(double cx, double cy, double r, bool playing, Brush? fill = null, Brush? ink = null) =>
        Put(new PlayMark(r, playing) { Fill = fill ?? Inks.Text, Ink = ink ?? Inks.Cut }, cx - r, cy - r);

    /// <summary>A page with a folded corner; <paramref name="around"/> (the card's colour) sets it off from the one behind it.</summary>
    public void Sheet(double x, double y, double w, double h, Brush around, Brush fill)
    {
        double fold = w * 0.28, r = w * 0.12;
        var g = Geometry.Parse(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"M {r} 0 H {w - fold} L {w} {fold} V {h - r} Q {w} {h} {w - r} {h} H {r} Q 0 {h} 0 {h - r} V {r} Q 0 0 {r} 0 Z"));
        Put(new Path { Data = g, Fill = around, Stroke = around, StrokeThickness = w * 0.1 }, x, y); // hides the page behind
        Put(new Path { Data = g, Fill = fill }, x, y);
    }

    /// <summary>A pill with one line of text, as wide as the text, starting or ending at <paramref name="x"/>.</summary>
    public Border Pill(string text, double x, double y, double height, double size, Brush fill, Brush ink, At at, FontFamily? font = null) =>
        Put(new Border
        {
            Height = height, CornerRadius = new CornerRadius(height / 2), Background = fill, Padding = new Thickness(height * 0.45, 0, height * 0.45, 0),
            Child = new TextBlock { Text = text, FontFamily = font ?? TileChrome.Dot, FontSize = size, Foreground = ink, VerticalAlignment = VerticalAlignment.Center },
        }, x, y, at);

    /// <summary>A bearing on a circle, 0 = up, clockwise.</summary>
    public static (double X, double Y) Polar(double cx, double cy, double r, double degrees)
    {
        var a = degrees * Math.PI / 180;
        return (cx + r * Math.Sin(a), cy - r * Math.Cos(a));
    }

    protected override System.Windows.Automation.Peers.AutomationPeer? OnCreateAutomationPeer() => Theme.Reading.PeerFor(this);

    /// <summary>An unseen area over part of the tile that takes clicks.</summary>
    public Border Hit(double x, double y, double w, double h, Action click)
    {
        var hit = Put(new Border { Width = w, Height = h, Background = Brushes.Transparent, Cursor = Cursors.Hand }, x, y);
        hit.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
        return hit;
    }

    /// <summary>The face behind a see-through surface that takes clicks everywhere on the tile.</summary>
    public Face Clickable()
    {
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
        return this;
    }
}

/// <summary>Dots of one size and colour, drawn in one element.</summary>
internal sealed class DotField(Point[] centres, double dot, Brush fill) : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        foreach (var p in centres) dc.DrawEllipse(fill, null, p, dot / 2, dot / 2);
    }
}

/// <summary>A progress track of dots around a rounded rectangle (<see cref="DotTrack"/>), its last lit dot larger.</summary>
public sealed class DotTrackView : FrameworkElement
{
    private readonly Point[] _points;
    private readonly double _dot;
    private int _lit;
    private Brush? _all;

    public DotTrackView(double w, double h, double r, int count, double dot)
    {
        _dot = dot;
        _points = [.. DotTrack.Points(count, w, h, r).Select(p => new Point(p.X + dot, p.Y + dot))]; // room for the larger head
        Width = w + 2 * dot;
        Height = h + 2 * dot;
    }

    public Brush On { get; init; } = TileChrome.Text;
    public Brush Off { get; init; } = TileChrome.Dim;
    public Brush? Head { get; init; }
    public int Count => _points.Length;
    public int Lit => _lit;

    /// <summary>The first <paramref name="lit"/> dots lit; <paramref name="all"/> paints every dot in one colour (the timer's flash).</summary>
    public void Show(int lit, Brush? all = null)
    {
        lit = Math.Clamp(lit, 0, _points.Length);
        if (lit == _lit && ReferenceEquals(all, _all)) return;
        _lit = lit;
        _all = all;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        for (var i = 0; i < _points.Length; i++) dc.DrawEllipse(_all ?? (i < _lit ? On : Off), null, _points[i], _dot / 2, _dot / 2);
        if (_all is null && Head is not null && _lit > 0) dc.DrawEllipse(Head, null, _points[_lit - 1], _dot * 0.95, _dot * 0.95);
    }
}

/// <summary>A filled round play / pause mark in the theme's text colour.</summary>
public sealed class PlayMark : FrameworkElement
{
    private readonly double _r;
    private bool _playing;

    public PlayMark(double r, bool playing)
    {
        _r = r;
        _playing = playing;
        Width = Height = 2 * r;
        Say();
    }

    protected override System.Windows.Automation.Peers.AutomationPeer? OnCreateAutomationPeer() => Theme.Reading.IsButton(this) ? Theme.Reading.PeerFor(this) : null;

    private void Say() => System.Windows.Automation.AutomationProperties.SetName(this, _playing ? "Pause" : "Play");

    public Brush Fill { get; init; } = WidgetTheme.Text;
    public Brush Ink { get; init; } = WidgetTheme.Popup;

    public bool Playing
    {
        get => _playing;
        set
        {
            if (_playing == value) return;
            _playing = value;
            Say();
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawEllipse(Fill, null, new Point(_r, _r), _r, _r);
        var s = _r * 0.36;
        if (_playing)
        {
            var w = _r * 0.17;
            dc.DrawRoundedRectangle(Ink, null, new Rect(_r - s * 0.62 - w / 2, _r - s, w, 2 * s), w / 2, w / 2);
            dc.DrawRoundedRectangle(Ink, null, new Rect(_r + s * 0.62 - w / 2, _r - s, w, 2 * s), w / 2, w / 2);
            return;
        }
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(_r - s * 0.75, _r - s), true, true);
            c.LineTo(new Point(_r + s * 1.05, _r), true, true);
            c.LineTo(new Point(_r - s * 0.75, _r + s), true, true);
        }
        g.Freeze();
        dc.DrawGeometry(Ink, new Pen(Ink, _r * 0.08) { LineJoin = PenLineJoin.Round }, g);
    }
}
