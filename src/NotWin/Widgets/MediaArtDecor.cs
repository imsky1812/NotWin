using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NotWin.Widgets;

/// <summary>
/// Shared chrome for the album-art-as-background media surfaces (2026-12-05, Kawsar Ahmed / Geex Arts direction): a
/// bottom-up black scrim that keeps white text legible over any cover, and a small red equalizer glyph that marks
/// "now playing". Used by both the desktop <see cref="MediaWidget"/> and the notch MediaTile so they read as one design.
/// </summary>
public static class MediaArtDecor
{
    /// <summary>
    /// A transparent-at-the-top to near-black-at-the-bottom gradient, laid over the art behind the text and controls.
    /// Not hit-testable, so taps still reach the seek strip and buttons above it.
    /// </summary>
    public static Border BottomScrim(double bottomAlpha = 0.74, double radius = 0)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.0),
                new GradientStop(Color.FromArgb(0x14, 0, 0, 0), 0.45),
                new GradientStop(Color.FromArgb((byte)(bottomAlpha * 255), 0, 0, 0), 1.0),
            },
        };
        brush.Freeze();
        // CornerRadius matches the card so the scrim's dark bottom corners follow the rounded edge (a Border's background
        // respects CornerRadius even though ClipToBounds does not clip children to it).
        return new Border { Background = brush, CornerRadius = new CornerRadius(radius), IsHitTestVisible = false };
    }

    // The four bars' resting heights, animation periods (ms) and start offsets (ms): different speeds and phases so the
    // bars never march in lockstep — a real equalizer bouncing, not a metronome. ScaleY is animated (not Height) so each
    // frame is a cheap render transform, never a layout pass.
    private static readonly double[] EqFloor = { 0.35, 0.60, 0.30, 0.50 };
    private static readonly int[] EqPeriod = { 340, 260, 420, 300 };
    private static readonly int[] EqOffset = { 0, 120, 60, 200 };

    /// <summary>
    /// A four-bar equalizer glyph in <paramref name="accent"/> (Nothing red), bottom-aligned, whose bars bounce
    /// continuously to visualise "now playing". Each bar scales from its resting height to full on its own period and
    /// phase, forever, so the glyph keeps moving between the surfaces' once-a-second progress updates.
    /// </summary>
    public static FrameworkElement EqGlyph(Brush accent, double height = 13)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
        for (var i = 0; i < 4; i++)
        {
            var scale = new ScaleTransform(1, EqFloor[i]);
            row.Children.Add(new Border
            {
                Width = 2.5, Height = height, Background = accent, CornerRadius = new CornerRadius(1.25),
                Margin = new Thickness(0, 0, 2.5, 0), VerticalAlignment = VerticalAlignment.Bottom,
                RenderTransformOrigin = new Point(0.5, 1.0), RenderTransform = scale, // grow upward from the baseline
            });
            var anim = new DoubleAnimation(EqFloor[i], 1.0, TimeSpan.FromMilliseconds(EqPeriod[i]))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                BeginTime = TimeSpan.FromMilliseconds(EqOffset[i]),
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }
        return row;
    }
}
