using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using NotWin.Core;
using NotWin.Core.Tools;
using NotWin.Theme;

namespace NotWin.Tools;

internal enum ShotAct { Cancel, Copy, Save, Shelf, Text, Later }
internal enum ShotMode { Region, Window, Screen, Free }

/// <summary>
/// The Win+Shift+S screen (approved mockup 2026-12-23): the frozen screen, darkened outside what is chosen, with the
/// tools below. All positions are the picture's pixels; the screen shows them at <c>1 / scale</c>.
/// </summary>
internal sealed class ShotView : Grid
{
    private readonly BitmapSource _shot;
    private readonly double _scale;
    private readonly IReadOnlyList<RectI> _windows;
    private readonly RectI _all;
    private readonly Path _veil = new() { Fill = Look.Of(0xA8000000), IsHitTestVisible = false };
    private readonly Canvas _frame = new() { IsHitTestVisible = false };
    private readonly MarkLayer _layer;
    private readonly Border _dock = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 56) };
    private PointI? _from;
    private RectI _was;
    private Grip _grip;
    private List<Point>? _free;
    private Geometry? _shape;
    private Color _ink = Color.FromRgb(0xD7, 0x19, 0x21);

    public event Action<ShotAct>? Done;

    public Marks Marks { get; }
    public ShotMode Mode { get; private set; } = ShotMode.Region;
    public MarkTool Tool { get; private set; }

    /// <summary>What is chosen; null: nothing yet.</summary>
    public RectI? Cut { get; private set; }

    public ShotView(BitmapSource shot, double scale, IReadOnlyList<RectI> windows)
    {
        (_shot, _scale, _windows) = (shot, scale, windows);
        _all = new(0, 0, shot.PixelWidth, shot.PixelHeight);
        Marks = new(shot);
        Background = Brushes.Black;
        Focusable = true;
        FocusVisualStyle = null;
        Cursor = Cursors.Cross;
        double w = _all.Right / scale, h = _all.Bottom / scale;
        Children.Add(new Image { Source = shot, Stretch = Stretch.Fill, Width = w, Height = h, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false });
        _layer = new MarkLayer(Marks, 1 / scale);
        Children.Add(_layer);
        Children.Add(_veil);
        Children.Add(_frame);
        Children.Add(_dock);
        Marks.Changed += () => { if (Marks.Now is null) Dock(); };
        MouseLeftButtonDown += (_, e) => { if (!_dock.IsMouseOver) { CaptureMouse(); Down(At(e)); } };
        MouseMove += (_, e) => Over(At(e));
        MouseLeftButtonUp += (_, e) => { if (IsMouseCaptured) { ReleaseMouseCapture(); Up(At(e)); } };
        MouseRightButtonUp += (_, _) => Done?.Invoke(ShotAct.Cancel);
        PreviewKeyDown += (_, e) => e.Handled = Press(e.Key, Keyboard.Modifiers);
        Loaded += (_, _) => Keyboard.Focus(this);
        Update();
    }

    private PointI At(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        return new((int)Math.Round(p.X * _scale), (int)Math.Round(p.Y * _scale));
    }

    public void Use(ShotMode mode)
    {
        (Mode, Tool, _shape) = (mode, MarkTool.None, null);
        Cut = mode == ShotMode.Screen ? _all : null;
        Marks.Clear();
        Update();
    }

    public void Use(MarkTool tool)
    {
        Tool = Tool == tool ? MarkTool.None : tool; // pressed again: put down, so the region can be moved
        Dock();
    }

    // ---- the pointer

    internal void Down(PointI p)
    {
        _grip = Grip.None;
        if (Cut is { } cut && Mode is not (ShotMode.Free or ShotMode.Screen))
        {
            _grip = RegionGrip.At(cut, p, (int)(8 * _scale));
            if (Tool != MarkTool.None && _grip == Grip.Inside) _grip = Grip.None;
        }
        if (_grip != Grip.None) { (_from, _was) = (p, Cut!.Value); return; }
        if (Tool != MarkTool.None && Cut is { } c && RegionGrip.At(c, p, 0) != Grip.None)
        {
            Marks.Begin(Tool, _ink, 4.5 * _scale, new(p.X, p.Y));
            return;
        }
        if (Mode == ShotMode.Screen) return;
        if (Mode == ShotMode.Window) { if (Under(p) is { } w) { Cut = w; Update(); } return; }
        _from = p;
        if (Marks.All.Count > 0) Marks.Clear(); // a new region starts clean
        Cut = null;
        if (Mode == ShotMode.Free) _free = [new(p.X, p.Y)];
        Update();
    }

    internal void Over(PointI p)
    {
        if (Marks.Now is not null) { Marks.Move(new(p.X, p.Y)); return; }
        if (_from is { } f)
        {
            if (_grip != Grip.None) Cut = RegionGrip.Pull(_was, _grip, p.X - f.X, p.Y - f.Y, _all);
            else if (_free is { } line) { if ((line[^1] - new Point(p.X, p.Y)).Length > 2) line.Add(new(Math.Clamp(p.X, 0, _all.Right), Math.Clamp(p.Y, 0, _all.Bottom))); }
            else Cut = ToolMath.Normalize(f, p, _all);
            Update();
            return;
        }
        if (Mode == ShotMode.Window && Tool == MarkTool.None && !_locked) { var w = Under(p); if (w != Cut) { Cut = w; Update(); } }
        Cursor = Tool != MarkTool.None || Cut is not { } cut || Mode is ShotMode.Window or ShotMode.Screen or ShotMode.Free ? Cursors.Cross : RegionGrip.At(cut, p, (int)(8 * _scale)) switch
        {
            Grip.Inside => Cursors.SizeAll,
            Grip.Left or Grip.Right => Cursors.SizeWE,
            Grip.Top or Grip.Bottom => Cursors.SizeNS,
            Grip.Left | Grip.Top or Grip.Right | Grip.Bottom => Cursors.SizeNWSE,
            Grip.None => Cursors.Cross,
            _ => Cursors.SizeNESW,
        };
    }

    private bool _locked; // a window was clicked: moving on no longer changes it

    internal void Up(PointI p)
    {
        if (Marks.Now is not null) { Marks.End(); return; }
        if (Mode == ShotMode.Window) _locked = Cut is not null;
        _from = null;
        if (_free is { } line)
        {
            _free = null;
            if (line.Count > 2)
            {
                var g = new PathGeometry([new PathFigure(line[0], [new PolyLineSegment(line.Skip(1), true)], true)]);
                g.Freeze();
                var b = g.Bounds;
                Cut = ToolMath.Normalize(new((int)b.Left, (int)b.Top), new((int)Math.Ceiling(b.Right), (int)Math.Ceiling(b.Bottom)), _all);
                _shape = Cut is null ? null : g;
            }
        }
        Update();
    }

    private RectI? Under(PointI p)
    {
        foreach (var w in _windows)
            if (p.X >= w.Left && p.X < w.Right && p.Y >= w.Top && p.Y < w.Bottom)
                return ToolMath.Normalize(new(w.Left, w.Top), new(w.Right, w.Bottom), _all);
        return _all;
    }

    // ---- keys

    internal bool Press(Key key, ModifierKeys with)
    {
        var ctrl = with.HasFlag(ModifierKeys.Control);
        var step = with.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        switch (key)
        {
            case Key.Escape: Done?.Invoke(ShotAct.Cancel); return true;
            case Key.Enter: Finish(ShotAct.Copy); return true;
            case Key.C when ctrl: Finish(ShotAct.Copy); return true;
            case Key.S when ctrl: Finish(ShotAct.Save); return true;
            case Key.T when ctrl: Finish(ShotAct.Text); return true;
            case Key.A when ctrl: Use(ShotMode.Screen); return true;
            case Key.Z when ctrl: if (with.HasFlag(ModifierKeys.Shift)) Marks.Redo(); else Marks.Undo(); return true;
            case Key.Y when ctrl: Marks.Redo(); return true;
            case Key.Left or Key.Right or Key.Up or Key.Down when Cut is { } c && Mode == ShotMode.Region:
                Cut = RegionGrip.Pull(c, Grip.Inside, key == Key.Left ? -step : key == Key.Right ? step : 0, key == Key.Up ? -step : key == Key.Down ? step : 0, _all);
                Update();
                return true;
        }
        return false;
    }

    private void Finish(ShotAct act) { if (Cut is not null) Done?.Invoke(act); }

    public BitmapSource? Picture()
    {
        if (Cut is not { } c) return null;
        return Marks.Render(new(c.Left, c.Top, c.Right - c.Left, c.Bottom - c.Top), _shape);
    }

    // ---- drawing

    private void Update()
    {
        if (Cut is null) _locked = false;
        double w = _all.Right / _scale, h = _all.Bottom / _scale;
        var full = new RectangleGeometry(new Rect(0, 0, w, h));
        _frame.Children.Clear();
        _veil.Opacity = 1;
        var small = new ScaleTransform(1 / _scale, 1 / _scale);
        if (_free is { Count: > 1 } line)
        {
            _veil.Data = full;
            _veil.Opacity = 0.6;
            _frame.Children.Add(new Polyline { Points = new(line.Select(small.Transform)), Stroke = Look.White, StrokeThickness = 1.5 });
        }
        else if (Cut is not { } c)
        {
            _veil.Data = full;
            _veil.Opacity = 0.6;
            _layer.Clip = Geometry.Empty;
        }
        else
        {
            var r = new Rect(c.Left / _scale, c.Top / _scale, (c.Right - c.Left) / _scale, (c.Bottom - c.Top) / _scale);
            Geometry hole = new RectangleGeometry(r);
            if (_shape is not null) { hole = _shape.Clone(); hole.Transform = small; }
            _veil.Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, hole);
            _layer.Clip = hole;
            if (_shape is not null) _frame.Children.Add(new Path { Data = hole, Stroke = Look.White, StrokeThickness = 1.5 });
            else Put(new Rectangle { Width = r.Width + 1.5, Height = r.Height + 1.5, Stroke = Look.White, StrokeThickness = 1.5, RadiusX = 1, RadiusY = 1 }, r.X - 0.75, r.Y - 0.75);
            if (Mode == ShotMode.Region)
                foreach (var (x, y) in new[] { (r.Left, r.Top), (r.Right, r.Top), (r.Left, r.Bottom), (r.Right, r.Bottom) })
                    Put(new Ellipse { Width = 12, Height = 12, Fill = Look.White }, x - 6, y - 6);
            var size = new Border
            {
                Height = 42, CornerRadius = new(21), Padding = new(18, 0, 18, 0), Background = Look.Of(0xFF0E0E0E),
                Child = Look.Row(Look.Dots(Look.Count(c.Right - c.Left), 2.8, 0.9, Look.White), Look.Mono("x", 11, Look.Of(0xFF8F8F8F)).Gap(10, 0, 10, 0), Look.Dots(Look.Count(c.Bottom - c.Top), 2.8, 0.9, Look.White)),
            };
            size.Measure(new(400, 42));
            var below = r.Bottom + 24 + 42 < h - 130; // clear of the tools
            Put(size, Math.Clamp(r.Left, 12, Math.Max(12, w - size.DesiredSize.Width - 12)), below ? r.Bottom + 24 : r.Top > 70 ? r.Top - 24 - 42 : r.Top + 16);
        }
        if (_from is null) Dock();
    }

    private void Put(FrameworkElement e, double x, double y)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        _frame.Children.Add(e);
    }

    private void Dock()
    {
        using var dark = Look.Dark();
        var have = Cut is not null;
        Chip B(string icon, string says, Action act, bool on = false, bool can = true, double glyph = 17)
        {
            var b = Look.Round(icon, says, () => { act(); Keyboard.Focus(this); }, 38, glyph, on ? Look.FolderBack : null);
            b.IsEnabled = can;
            return b;
        }
        var row = Look.Row(
            B("region", "Region", () => Use(ShotMode.Region), Mode == ShotMode.Region), B("winw", "Window", () => Use(ShotMode.Window), Mode == ShotMode.Window),
            B("full", "Full screen", () => Use(ShotMode.Screen), Mode == ShotMode.Screen), B("draw", "Freehand region", () => Use(ShotMode.Free), Mode == ShotMode.Free),
            B("timer", "In 3 seconds", () => Done?.Invoke(ShotAct.Later)), Look.Bar());
        foreach (var (icon, says, tool) in new[] { ("pencil", "Pencil", MarkTool.Pencil), ("arrow", "Arrow", MarkTool.Arrow), ("box", "Box", MarkTool.Box), ("mark", "Marker", MarkTool.Marker), ("blur", "Blur", MarkTool.Blur) })
            row.Children.Add(B(icon, says, () => Use(tool), Tool == tool, have));
        foreach (var (name, ink) in new[] { ("Red", Color.FromRgb(0xD7, 0x19, 0x21)), ("White", Colors.White), ("Black", Color.FromRgb(0x11, 0x11, 0x11)) }) row.Children.Add(Ink(name, ink));
        row.Children.Add(B("undo", "Undo", Marks.Undo, can: Marks.All.Count > 0));
        row.Children.Add(Look.Bar());
        var text = Look.Pill("text", "Copy text", () => Finish(ShotAct.Text), false);
        text.Rest = Look.FolderBack;
        text.IsEnabled = have;
        row.Children.Add(text.Gap(right: 5));
        row.Children.Add(B("shelf", "Send to notch Shelf", () => Finish(ShotAct.Shelf), can: have));
        row.Children.Add(B("save", "Save", () => Finish(ShotAct.Save), can: have));
        var copy = Look.Pill("copy", "Copy", () => Finish(ShotAct.Copy), true);
        copy.IsEnabled = have;
        row.Children.Add(copy.Gap(5, 0, 5, 0));
        row.Children.Add(B("x", "Close", () => Done?.Invoke(ShotAct.Cancel), glyph: 15));
        var bar = Look.Floating(row, 62);
        bar.CornerRadius = new(31);
        bar.Background = Look.Of(0xFF141414);
        bar.Cursor = Cursors.Arrow;
        _dock.Child = bar;
    }

    private Chip Ink(string name, Color c)
    {
        var on = _ink == c;
        var dot = new Border { Width = 18, Height = 18, CornerRadius = new(9), Background = new SolidColorBrush(c), BorderBrush = Look.Of(0x40FFFFFF), BorderThickness = new(on ? 0 : 1) };
        var b = new Chip { Width = 27, Height = 38, Content = new Border { Width = 25, Height = 25, CornerRadius = new(12.5), BorderThickness = new(2), BorderBrush = on ? Look.White : Look.Clear, Child = dot }, ToolTip = name };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.Click += (_, _) => { _ink = c; Dock(); Keyboard.Focus(this); };
        return b;
    }
}
