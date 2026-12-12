using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace NotWin.Panel;

/// <summary>
/// The panel's rounded slider (mockup .track): a 24 px Shell.Tile track with a Shell.Fill (red) fill and a white knob
/// (user 2026-12-05) that rides the end of the fill at the current value. Drag or click to set 0-100.
/// <see cref="ValueChanged"/> fires while dragging (live) only for user input, not for <see cref="SetValueSilently"/>.
/// </summary>
public sealed class PanelSlider : Border
{
    private const double KnobSize = 20; // white handle inside the 24 px track (2 px inset all round), lifted by a soft shadow
    private readonly Border _fill;
    private readonly Border _knob;
    private int _value;
    private bool _dragging;

    public event Action<int>? ValueChanged;

    public PanelSlider()
    {
        Height = 24;
        CornerRadius = new CornerRadius(12);
        SetResourceReference(BackgroundProperty, "Shell.Tile"); // follows light / dark (user 2026-11-26)
        ClipToBounds = false; // let the knob (and its shadow) read cleanly at the track ends
        Cursor = Cursors.Hand;
        _fill = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(12),
            IsHitTestVisible = false,
        };
        _fill.SetResourceReference(BackgroundProperty, "Shell.Fill");
        _knob = new Border
        {
            Width = KnobSize, Height = KnobSize, CornerRadius = new CornerRadius(KnobSize / 2),
            Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
            Effect = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 0, Opacity = 0.35, Color = Colors.Black },
        };
        Child = new Grid { Children = { _fill, _knob } };
        SizeChanged += (_, _) => Redraw();
        MouseLeftButtonDown += (_, e) => { _dragging = CaptureMouse(); FromMouse(e); e.Handled = true; };
        MouseMove += (_, e) => { if (_dragging) FromMouse(e); };
        MouseLeftButtonUp += (_, _) => { _dragging = false; ReleaseMouseCapture(); };
        LostMouseCapture += (_, _) => _dragging = false;
    }

    /// <summary>The knob's left offset (the white handle centred on the fill's end, kept fully inside the track).</summary>
    public double KnobOffset => _knob.Margin.Left;

    public int Value => _value;

    /// <summary>Updates the fill from outside (e.g. the system volume changed) without raising <see cref="ValueChanged"/>.</summary>
    public void SetValueSilently(int value)
    {
        if (_dragging) return; // the user's drag wins
        _value = Math.Clamp(value, 0, 100);
        Redraw();
    }

    private void FromMouse(MouseEventArgs e)
    {
        if (ActualWidth <= 0) return;
        var v = (int)Math.Round(Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1) * 100);
        if (v == _value) return;
        _value = v;
        Redraw();
        ValueChanged?.Invoke(v);
    }

    private void Redraw()
    {
        _fill.Width = ActualWidth * _value / 100.0;
        // Centre the knob on the fill's end, clamped so the whole circle stays inside the rounded track.
        _knob.Margin = new Thickness(Math.Clamp(_fill.Width - KnobSize / 2, 0, Math.Max(0, ActualWidth - KnobSize)), 0, 0, 0);
    }
}
