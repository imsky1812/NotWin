using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using NotWin.Core;
using NotWin.Native;
using NotWin.Theme;

namespace NotWin.Tests;

/// <summary>What used to change in one frame (2026-12-23).</summary>
[Collection("WidgetTheme")]
public sealed class SoftChangeTests
{
    private static readonly Brush Red = Frozen(Colors.Red), Blue = Frozen(Colors.Blue);

    private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    private static void Moving(Action test) => Stand.Run(() =>
    {
        var before = Motion.Enabled;
        Motion.Enabled = true;
        try { test(); }
        finally { Motion.Enabled = before; }
    });

    // What WPF itself does when the pointer arrives or leaves.
    private static void Point(UIElement e, bool over)
    {
        var key = (DependencyPropertyKey)typeof(UIElement).GetField("IsMouseOverPropertyKey", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        e.SetValue(key, over);
    }

    private static Color Seen(Border b) => ((SolidColorBrush)b.Background).Color;

    [Fact]
    public void AHoverFades_WhetherAStyleOrAHandlerMakesIt() => Moving(() =>
    {
        var style = new Style(typeof(System.Windows.Controls.Border)) { Setters = { new Setter(System.Windows.Controls.Border.BackgroundProperty, Red) } };
        style.Triggers.Add(new Trigger { Property = UIElement.IsMouseOverProperty, Value = true, Setters = { new Setter(System.Windows.Controls.Border.BackgroundProperty, Blue) } });
        var styled = new Border { Height = 30, Style = style };
        var handled = new Border { Height = 30, Background = Red };
        handled.MouseEnter += (_, _) => handled.Background = Blue;
        handled.MouseLeave += (_, _) => { Assert.Same(Blue, handled.Background); handled.Background = Red; }; // a handler sees the real fill, even in the middle of a fade
        using var s = new Stand(new StackPanel { Children = { styled, handled } }, 100, 60);
        var frames = new List<Color>();
        CompositionTarget.Rendering += (_, _) => frames.Add(Seen(styled));
        void Faded(Brush to, Color from)
        {
            Stand.Wait(() => ReferenceEquals(styled.Background, to) && frames.Count > 3);
            var changed = frames.SkipWhile(c => c == from).ToList();
            Assert.Contains(changed, c => c != Seen(styled)); // colours in between were drawn,
            Assert.NotEqual(Seen(styled), changed[0]);        // and the last one never came first
            frames.Clear();
        }
        foreach (var b in new[] { styled, handled })
        {
            Point(b, true);
            if (b == handled) b.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });
        }
        Stand.Wait(() => frames.Any(c => c != Colors.Red));
        Faded(Blue, Colors.Red);
        Point(styled, false);
        Stand.Wait(() => frames.Any(c => c != Colors.Blue));
        Faded(Red, Colors.Blue);
        Stand.Wait(() => ReferenceEquals(handled.Background, Blue));
        Point(handled, false);
        Stand.Wait(() => ReferenceEquals(handled.Background, Red) || ReferenceEquals(handled.Background, Blue));
    });

    [Fact]
    public void TransparentNeverFlashesWhite()
    {
        var c = Shade.Mix(Colors.Transparent, Color.FromArgb(0xFF, 0x20, 0x20, 0x20), 0.5);
        Assert.Equal((0x20, 0x80), (c.R, (int)c.A));
        Assert.Equal(Colors.Red, Shade.Mix(Colors.Blue, Colors.Red, 1));
        Assert.Equal(Colors.Blue, Shade.Mix(Colors.Blue, Colors.Red, 0));
    }

    [Fact]
    public void WithAnimationsOff_EverythingIsAtOnce() => Stand.Run(() =>
    {
        var before = Motion.Enabled;
        Motion.Enabled = false;
        try
        {
            var b = new Border { Height = 30, Background = Red };
            using var s = new Stand(b, 100, 60);
            Shade.Change(b, Border.BackgroundProperty, true, () => b.Background = Blue);
            Assert.Same(Blue, b.Background);
            Motion.Dim(b, 0.5);
            Assert.Equal(0.5, b.Opacity);
        }
        finally { Motion.Enabled = before; }
    });

    [Fact]
    public void ASwitchSlides_AndEndsWhereItBelongs() => Moving(() =>
    {
        var look = Notch.Dashboard.DashChrome.Toggle(true, moved: true);
        var knob = ((Grid)look.Child).Children.OfType<Ellipse>().Single();
        using var s = new Stand(new Grid { Children = { look } }, 100, 60);
        double X() => knob.RenderTransform.Value.OffsetX;
        Assert.True(X() < 0);
        Stand.Wait(() => X() == 0 && ReferenceEquals(look.Background, Notch.Dashboard.DashChrome.Text));
    });

    [Fact]
    public void TheSlidersKnob_GlidesAfterAKey_AndEndsOnTheValue() => Moving(() =>
    {
        var slider = new Panel.PanelSlider();
        slider.SetValueSilently(20);
        using var s = new Stand(slider, 220, 24);
        Assert.Equal(34, slider.KnobOffset, 1);
        slider.SetValueSilently(80);
        Assert.Equal(80, slider.Value); // the value itself never waits
        Assert.True(slider.KnobOffset < 160);
        Stand.Wait(() => Math.Abs(slider.KnobOffset - 166) < 0.5);
    });

    [Fact]
    public void SeveralWidgetsGlideTogether() => Stand.Run(() =>
    {
        List<RectI> a = [], b = [];
        var slide = new Widgets.WidgetSlide();
        slide.Start([(a.Add, new(0, 0, 10, 10), new(100, 0, 110, 10)), (b.Add, new(50, 50, 60, 60), new(50, 90, 60, 100))], 120);
        Stand.Wait(() => !slide.Running);
        Assert.Equal((new RectI(100, 0, 110, 10), new RectI(50, 90, 60, 100)), (a[^1], b[^1]));
        Assert.Equal(a.Count, b.Count);
        Assert.True(a.Count > 2);
    });

    [Fact]
    public void TheVeil_CanBeFadedAndTakenAway()
    {
        using var veil = ScreenVeil.Take();
        if (veil is null) return; // no screen to read here
        Assert.True(veil.Fade(0.1));
        Assert.True(veil.Fade(0));
        veil.Dispose();
        Assert.False(veil.Fade(1));
    }

    [Fact]
    public void TheClick_IsAShortQuietWave()
    {
        var w = Clicks.Wave(1500);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(w, 0, 4));
        Assert.Equal(w.Length - 8, BitConverter.ToInt32(w, 4));
        Assert.Equal(w.Length - 44, BitConverter.ToInt32(w, 40));
        var loudest = Enumerable.Range(22, (w.Length - 44) / 2).Max(i => Math.Abs((int)BitConverter.ToInt16(w, i * 2)));
        Assert.InRange(loudest, 500, 8000);
        Assert.InRange(Math.Abs((int)BitConverter.ToInt16(w, w.Length - 2)), 0, 60); // it has died away: no crack at the end
        Assert.False(new ShellSettings().Clicks);
    }
}
