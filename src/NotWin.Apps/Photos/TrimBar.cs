using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Core.Viewer;

namespace NotWin.Apps.Photos;

/// <summary>The whole video as a row of pictures; the frame around the kept part is pulled by its ends.</summary>
internal sealed class TrimBar : FrameworkElement
{
    private const double Grip = 14, Rail = 3;
    private static readonly Brush Off = Look.Of(0xB3000000), Empty = Look.Of(0xFF2A2A2A);
    private readonly TrimRange _part;
    private IReadOnlyList<ImageSource> _pictures = [];
    private char _held; // s, e or p
    private double _at;

    /// <summary>The end that is pulled, or the place that is pressed: show that moment.</summary>
    public event Action<double>? Wanted;
    public event Action? Changed;

    public TrimBar(TrimRange part)
    {
        _part = part;
        Height = 60;
        Cursor = Cursors.Hand;
        AutomationProperties.SetName(this, "The part to keep");
        MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            var x = e.GetPosition(this).X;
            _held = Near(x);
            CaptureMouse();
            Pull(x);
        };
        MouseMove += (_, e) =>
        {
            var x = e.GetPosition(this).X;
            if (_held != 0) Pull(x); else Cursor = Near(x) == 'p' ? Cursors.Hand : Cursors.SizeWE;
        };
        MouseLeftButtonUp += (_, e) => { e.Handled = true; ReleaseMouseCapture(); };
        LostMouseCapture += (_, _) => _held = (char)0;
    }

    private double Room => Math.Max(1, ActualWidth - 2 * Grip);
    private double Px(double s) => Grip + (_part.Length <= 0 ? 0 : s / _part.Length) * Room;
    private double At(double x) => Math.Clamp((x - Grip) / Room, 0, 1) * _part.Length;

    private char Near(double x)
    {
        var (s, e) = (Px(_part.Start) - Grip / 2, Px(_part.End) + Grip / 2);
        var (ds, de) = (Math.Abs(x - s), Math.Abs(x - e));
        return Math.Min(ds, de) > Grip ? 'p' : ds < de ? 's' : 'e';
    }

    internal void Pull(double x, char? end = null)
    {
        switch (end ?? _held)
        {
            case 's': _part.From(At(x)); Wanted?.Invoke(_part.Start); break;
            case 'e': _part.To(At(x)); Wanted?.Invoke(_part.End); break;
            default: Wanted?.Invoke(Math.Clamp(At(x), _part.Start, _part.End)); return;
        }
        Changed?.Invoke();
        InvalidateVisual();
    }

    internal int Pictures => _pictures.Count;
    public void Show(IReadOnlyList<ImageSource> pictures) { _pictures = pictures; InvalidateVisual(); }
    public void Show(double at) { _at = at; InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc)
    {
        var (w, h) = (ActualWidth, ActualHeight);
        if (w < 60) return;
        var strip = new Rect(Grip, Rail, Room, h - 2 * Rail);
        dc.PushClip(new RectangleGeometry(new(0, 0, w, h), 14, 14));
        dc.DrawRectangle(Empty, null, new(0, Rail, w, h - 2 * Rail));
        if (_pictures.Count > 0)
        {
            var each = Room / _pictures.Count;
            for (var i = 0; i < _pictures.Count; i++) dc.DrawRectangle(new ImageBrush(_pictures[i]) { Stretch = Stretch.UniformToFill }, null, new(strip.X + i * each, strip.Y, each + 0.5, strip.Height));
        }
        var (a, b) = (Px(_part.Start), Px(_part.End));
        dc.DrawRectangle(Off, null, new(0, 0, Math.Max(0, a - Grip), h));
        dc.DrawRectangle(Off, null, new(Math.Min(w, b + Grip), 0, Math.Max(0, w - b - Grip), h));
        dc.Pop();

        var frame = Geometry.Combine(new RectangleGeometry(new(a - Grip, 0, b - a + 2 * Grip, h), 14, 14), new RectangleGeometry(new(a, Rail, Math.Max(0, b - a), h - 2 * Rail), 4, 4), GeometryCombineMode.Exclude, null);
        dc.DrawGeometry(Look.White, null, frame);
        foreach (var x in new[] { a - Grip / 2, b + Grip / 2 }) for (var i = -1; i <= 1; i++) dc.DrawEllipse(Look.Black, null, new(x, h / 2 + i * 6), 1.5, 1.5);
        if (_at >= _part.Start - 0.01 && _at <= _part.End + 0.01) dc.DrawRoundedRectangle(Look.Accent, null, new(Px(_at) - 1.5, Rail, 3, h - 2 * Rail), 1.5, 1.5);
    }
}
