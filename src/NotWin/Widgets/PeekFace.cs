using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NotWin.Core.Widgets;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// The face the app folder and the bookmarks share (redesigned 2026-12-22): 1×1 four round chips over the name, 2×2 the
/// name and the count in dots over six chips; the last chip becomes "+N" when there are more.
/// </summary>
internal static class PeekFace
{
    /// <param name="chip">Makes the round chip of item i with this radius.</param>
    /// <param name="caption">The 2×2's name under item i; null = no captions and larger chips.</param>
    public static Face Build(WidgetSize size, string name, string add, int count, Func<int, double, FrameworkElement> chip, Func<int, string>? caption = null)
    {
        var f = Face.Card(size).Clickable();
        var big = size.W >= 2;
        if (count == 0) return Empty(f, big, name, add);
        var (shown, more) = FolderFace.Slots(count, big);
        var places = FolderFace.Places(shown + (more > 0 ? 1 : 0), big);
        if (!big)
        {
            for (var i = 0; i < places.Count; i++)
            {
                var (cx, cy) = (68 + places[i].X * 46, 59 + places[i].Y * 46);
                if (i < shown) f.Put(chip(i, 21), cx - 21, cy - 21);
                else More(f, cx, cy, 21, more);
            }
            f.Label(name, 68, 124, WidgetTheme.Text, At.Middle, max: 104);
            return f;
        }
        Head(f, name, count);
        double r = caption is null ? 37 : 30, middle = caption is null ? 162 : 147, row = caption is null ? 92 : 98;
        for (var i = 0; i < places.Count; i++)
        {
            var (cx, cy) = (142 + places[i].X * 86, middle + places[i].Y * row);
            if (i < shown) f.Put(chip(i, r), cx - r, cy - r);
            else More(f, cx, cy, r, more);
            if (caption is not null) f.Text(i < shown ? caption(i) : "More", cx, cy + 50, 12.5, null, WidgetTheme.Soft, At.Middle, 78);
        }
        return f;
    }

    /// <summary>The 2×2's first line: the name, and how many in dots.</summary>
    public static void Head(Face f, string name, int count)
    {
        var digits = count.ToString(CultureInfo.InvariantCulture);
        f.Text(name, 20, 42, 22, FontWeights.Medium, max: 236 - Face.DotsWidth(digits, 2.8, 1));
        f.Dots(digits, 264, 23, 2.8, 1, at: At.End);
    }

    public static Face Empty(Face f, bool big, string name, string add)
    {
        var (cx, cy, r) = big ? (142.0, 142.0, 37.0) : (68.0, 50.0, 25.0);
        var ring = f.Circle(cx, cy, r, null, WidgetTheme.Dash, 1.5);
        ring.StrokeDashArray = [3, 3];
        f.Line(cx - r * 0.35, cy, cx + r * 0.35, cy, WidgetTheme.Text, 1.8);
        f.Line(cx, cy - r * 0.35, cx, cy + r * 0.35, WidgetTheme.Text, 1.8);
        if (big) f.Text(name, 20, 42, 22, FontWeights.Medium, max: 244);
        else f.Label(name, cx, 100, WidgetTheme.Text, At.Middle, max: 104);
        f.Label(add, cx, big ? 206 : 117, null, At.Middle);
        return f;
    }

    /// <summary>A round chip.</summary>
    public static Border Chip(double r, UIElement child) => new()
    {
        Width = 2 * r, Height = 2 * r, CornerRadius = new CornerRadius(r), Background = WidgetTheme.Hover, Child = child,
    };

    private static void More(Face f, double cx, double cy, double r, int more)
    {
        f.Circle(cx, cy, r, WidgetTheme.Text);
        f.Text("+" + more.ToString(CultureInfo.InvariantCulture), cx, cy + r * 0.2, r * 0.58, FontWeights.Bold, WidgetTheme.Popup, At.Middle, font: TileChrome.Mono);
    }
}
