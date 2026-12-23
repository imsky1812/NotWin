using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NotWin.Theme;

/// <summary>
/// Fades a fill to another one instead of changing it in one frame. The fill itself is set at once; the fade only lies
/// over it and then goes, so theme colours, triggers and later changes all keep working.
/// </summary>
internal static class Shade
{
    private static readonly TimeSpan In = TimeSpan.FromMilliseconds(90), Out = TimeSpan.FromMilliseconds(160);

    /// <summary>Does <paramref name="change"/>, then fades from what was seen before to what it set.</summary>
    /// <param name="on">Lighting up is quick; going out takes a little longer.</param>
    public static void Change(UIElement el, DependencyProperty fill, bool on, Action change)
    {
        var from = el.GetValue(fill) as SolidColorBrush;
        // Off first: what is about to run may look at the fill, and must see the real one.
        if (DependencyPropertyHelper.GetValueSource(el, fill).IsAnimated) el.BeginAnimation(fill, null);
        change();
        if (from is null || !Motion.On || !el.IsVisible || el.GetValue(fill) is not SolidColorBrush to || Seen(from) == Seen(to)) return;
        From(el, fill, Seen(from), on ? In : Out);
    }

    /// <summary>Fades from a colour to the fill it has now.</summary>
    public static void From(UIElement el, DependencyProperty fill, Color from, TimeSpan length) =>
        el.BeginAnimation(fill, new BrushFade { From = from, Duration = length, FillBehavior = FillBehavior.Stop });

    internal static Color Seen(SolidColorBrush b) => Color.FromArgb((byte)Math.Round(b.Color.A * Math.Clamp(b.Opacity, 0, 1)), b.Color.R, b.Color.G, b.Color.B);

    /// <summary>Mixed by how much of each is seen: "transparent" is white to WPF, and must not flash up as white.</summary>
    internal static Color Mix(Color a, Color b, double t)
    {
        double wa = a.A * (1 - t), wb = b.A * t, sum = wa + wb;
        if (sum < 0.5) return Color.FromArgb(0, b.R, b.G, b.B);
        byte Of(byte x, byte y) => (byte)Math.Round((x * wa + y * wb) / sum);
        return Color.FromArgb((byte)Math.Round(sum), Of(a.R, b.R), Of(a.G, b.G), Of(a.B, b.B));
    }
}

/// <summary>WPF has no animation for a whole brush, and the theme's brushes are frozen: this one hands out mixed ones.</summary>
internal sealed class BrushFade : AnimationTimeline
{
    private static readonly DependencyProperty FromProperty = DependencyProperty.Register(nameof(From), typeof(Color), typeof(BrushFade));
    public Color From { get => (Color)GetValue(FromProperty); set => SetValue(FromProperty, value); }

    public override Type TargetPropertyType => typeof(Brush);
    protected override Freezable CreateInstanceCore() => new BrushFade();

    public override object GetCurrentValue(object origin, object destination, AnimationClock clock)
    {
        if (destination is not SolidColorBrush to || clock.CurrentProgress is not { } t) return destination;
        var b = new SolidColorBrush(Shade.Mix(From, Shade.Seen(to), 1 - Math.Pow(1 - t, 2)));
        b.Freeze();
        return b;
    }
}
