using System.Windows;
using System.Windows.Media;
using NotWin.Theme;

namespace NotWin.Dock;

/// <summary>
/// Monochrome line glyphs used when the shell has no real icon for an item (user 2026-12-16: "fix the icons" — plain
/// folders in search and the odd app in the dock were falling back to a grey blob). Drawn once per theme in a 24x24
/// space and frozen, so they scale to whatever <c>Image</c> size the caller asks for, in the same line style as the
/// launcher's settings gear.
/// </summary>
public static class IconGlyphs
{
    private static readonly Dictionary<string, ImageSource> s_cache = new();
    private static bool s_light;

    public static ImageSource Folder() => Glyph("folder", g =>
    {
        g.Children.Add(new RectangleGeometry(new Rect(3, 8, 18, 11), 2, 2));
        var tab = new PathFigure { StartPoint = new Point(3, 8), IsClosed = false };
        tab.Segments.Add(new LineSegment(new Point(3, 6), true));
        tab.Segments.Add(new LineSegment(new Point(9, 6), true));
        tab.Segments.Add(new LineSegment(new Point(11, 8), true));
        g.Children.Add(new PathGeometry(new[] { tab }));
    });

    public static ImageSource File() => Glyph("file", g =>
    {
        var body = new PathFigure { StartPoint = new Point(6, 3), IsClosed = true };
        body.Segments.Add(new LineSegment(new Point(14, 3), true));
        body.Segments.Add(new LineSegment(new Point(19, 8), true));
        body.Segments.Add(new LineSegment(new Point(19, 21), true));
        body.Segments.Add(new LineSegment(new Point(6, 21), true));
        g.Children.Add(new PathGeometry(new[] { body }));
        var fold = new PathFigure { StartPoint = new Point(14, 3), IsClosed = false };
        fold.Segments.Add(new LineSegment(new Point(14, 8), true));
        fold.Segments.Add(new LineSegment(new Point(19, 8), true));
        g.Children.Add(new PathGeometry(new[] { fold }));
    });

    public static ImageSource App() => Glyph("app", g => g.Children.Add(new RectangleGeometry(new Rect(4, 4, 16, 16), 4, 4)));

    private static ImageSource Glyph(string name, Action<GeometryGroup> build)
    {
        if (s_light != ShellTheme.Light) { s_cache.Clear(); s_light = ShellTheme.Light; }
        if (s_cache.TryGetValue(name, out var cached)) return cached;
        var stroke = new SolidColorBrush(ShellTheme.Light ? Color.FromRgb(0x10, 0x10, 0x10) : Color.FromRgb(0xE8, 0xE8, 0xE8));
        var pen = new Pen(stroke, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        var geo = new GeometryGroup();
        build(geo);
        var img = new DrawingImage(new GeometryDrawing(null, pen, geo));
        img.Freeze();
        return s_cache[name] = img;
    }
}
