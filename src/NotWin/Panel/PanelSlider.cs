using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NotWin.Theme;

namespace NotWin.Panel;

/// <summary>
/// The panel's slider: a scale of dots, lit up to a round knob (user 2026-12-05) with a red heart. Drag, click or turn the
/// wheel to set 0-100.
/// <see cref="ValueChanged"/> fires while dragging (live) only for user input, not for <see cref="SetValueSilently"/>.
/// </summary>
public sealed class PanelSlider : Border
{
    private const double KnobSize = 20;
    private readonly DotScale _dots = new() { IsHitTestVisible = false };
    private readonly Border _knob;
    private int _value;
    private bool _dragging;

    public event Action<int>? ValueChanged;

    public PanelSlider()
    {
        Height = 24;
        CornerRadius = new CornerRadius(12);
        Background = Brushes.Transparent; // the whole height takes the pointer
        Cursor = Cursors.Hand;
        _dots.SetResourceReference(DotScale.OnProperty, "Shell.Text"); // follows light / dark (user 2026-11-26)
        _dots.SetResourceReference(DotScale.OffProperty, "Shell.Line");
        var heart = new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        heart.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Shell.Fill");
        _knob = new Border
        {
            Width = KnobSize, Height = KnobSize, CornerRadius = new CornerRadius(KnobSize / 2),
            Child = heart, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
        };
        _knob.SetResourceReference(BackgroundProperty, "Shell.Text");
        Child = new Grid { Children = { _dots, _knob } };
        SizeChanged += (_, _) => Redraw();
        MouseLeftButtonDown += (_, e) => { FromMouse(e, true); _dragging = CaptureMouse(); e.Handled = true; };
        MouseMove += (_, e) => { if (_dragging) FromMouse(e, false); };
        MouseLeftButtonUp += (_, _) => { _dragging = false; ReleaseMouseCapture(); };
        LostMouseCapture += (_, _) => _dragging = false;
        (Focusable, FocusVisualStyle) = (true, PanelParts.Ring);
        KeyDown += (_, e) =>
        {
            int? to = e.Key switch { Key.Left or Key.Down => _value - 2, Key.Right or Key.Up => _value + 2, Key.PageDown => _value - 10, Key.PageUp => _value + 10, Key.Home => 0, Key.End => 100, _ => null };
            if (to is not { } v) return;
            e.Handled = true;
            Move(v, true);
        };
        MouseWheel += (_, e) => { e.Handled = true; Move(_value + (e.Delta > 0 ? 2 : -2), true); };
    }

    /// <summary>The knob's left offset (the white handle centred on the fill's end, kept fully inside the track).</summary>
    public double KnobOffset => _knob.Margin.Left;

    public int Value => _value;

    /// <summary>Updates the fill from outside (e.g. the system volume changed) without raising <see cref="ValueChanged"/>.</summary>
    public void SetValueSilently(int value)
    {
        if (_dragging) return; // the user's drag wins
        _value = Math.Clamp(value, 0, 100);
        Follow(true);
    }

    private void FromMouse(MouseEventArgs e, bool glide)
    {
        if (ActualWidth <= 0) return;
        Move((int)Math.Round(Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1) * 100), glide);
    }

    private void Move(int v, bool glide)
    {
        v = Math.Clamp(v, 0, 100);
        if (v == _value) return;
        _value = v;
        Follow(glide);
        ValueChanged?.Invoke(v);
    }

    // Where the knob is drawn: a click or a turn of the wheel sends it there in a moment, a drag keeps it in the hand.
    private static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(PanelSlider),
        new PropertyMetadata(0.0, (d, _) => ((PanelSlider)d).Redraw()));

    private void Follow(bool glide)
    {
        if (glide && IsVisible && Motion.On)
        {
            BeginAnimation(ShownProperty, new DoubleAnimation(_value, Motion.Quick) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            return;
        }
        BeginAnimation(ShownProperty, null);
        SetValue(ShownProperty, (double)_value);
        Redraw();
    }

    private void Redraw()
    {
        var end = ActualWidth * (double)GetValue(ShownProperty) / 100.0;
        _dots.Lit = end;
        // Centre the knob on the fill's end, clamped so the whole circle stays inside the rounded track.
        _knob.Margin = new Thickness(Math.Clamp(end - KnobSize / 2, 0, Math.Max(0, ActualWidth - KnobSize)), 0, 0, 0);
    }
}
