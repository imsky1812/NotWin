using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NotWin.Panel;
using NotWin.Widgets;
using static NotWin.Tests.WidgetSurfaceTests;

namespace NotWin.Tests;

/// <summary>
/// User 2026-12-05 polish pass: the quick-settings sliders get a white knob at the fill's end, and the "now playing"
/// equalizer glyph actually animates. Both are small, visual bits, but the structural guarantees are worth pinning.
/// </summary>
public sealed class MediaChromeTests
{
    private static PanelSlider Laid(int value, double width = 200)
    {
        var slider = new PanelSlider();
        slider.SetValueSilently(value);
        slider.Measure(new Size(width, 28));
        slider.Arrange(new Rect(0, 0, width, 28));
        slider.UpdateLayout();
        return slider;
    }

    [Fact]
    public void SliderKnob_SitsAtTheFillEnd() => OnSta(() =>
    {
        // At 50% the knob is centred on the fill's end: fill = 100, knob (22) centred there → left ≈ 89.
        Assert.Equal(89, Laid(50).KnobOffset, 1);
    });

    [Fact]
    public void SliderKnob_StaysInsideTheTrackAtTheEnds() => OnSta(() =>
    {
        Assert.Equal(0, Laid(0).KnobOffset, 1);            // fully left, not clipped off the left edge
        Assert.Equal(178, Laid(100).KnobOffset, 1);        // fully right, whole 22 px circle still inside the 200 px track
    });

    [Fact]
    public void EqGlyph_HasFourBarsThatAnimate() => OnSta(() =>
    {
        var brush = new SolidColorBrush(Colors.Red);
        var row = (System.Windows.Controls.Panel)MediaArtDecor.EqGlyph(brush);
        var bars = row.Children.OfType<Border>().ToList();
        Assert.Equal(4, bars.Count);
        foreach (var bar in bars)
        {
            var scale = Assert.IsType<ScaleTransform>(bar.RenderTransform);
            Assert.True(scale.HasAnimatedProperties, "each bar scales continuously (a running equalizer)");
            Assert.Equal(1.0, bar.RenderTransformOrigin.Y); // grows up from the baseline, not the centre
        }
    });
}
