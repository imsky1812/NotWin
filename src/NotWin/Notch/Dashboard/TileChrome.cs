using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace NotWin.Notch.Dashboard;

/// <summary>
/// Shared look of the notch dashboard tiles (mockup <c>.t</c>, <c>.hd</c>, <c>.lbl2</c>, <c>.play</c>, <c>.tg</c>):
/// tile #161616 (hover #202020), radius 22, padding 12, inner 1 px #0FFFFFFF edge; Geist SemiBold 13 headers;
/// Geist Mono 11 dim uppercase labels. This chrome is the dark-only base for the Settings window and edit popups.
/// </summary>
public static class TileChrome
{
    public static readonly Brush TileBrush = Frozen(0x16, 0x16, 0x16), HoverBrush = Frozen(0x20, 0x20, 0x20);
    // Nothing design pass (user, 2026-11-21): text #E8E8E8, secondary #999999, Nothing red #D71921.
    public static readonly Brush Text = Frozen(0xE8, 0xE8, 0xE8), Dim = Frozen(0x99, 0x99, 0x99), Red = Frozen(0xD7, 0x19, 0x21);
    /// <summary>The accent the user chose (red unless changed); <see cref="Red"/> itself is for warnings and removing.</summary>
    public static Brush Accent => Theme.Accent.Fill;
    // Electric green for the charging state (user, 2026-12-12): battery goes green + bolt when the charger is in.
    public static readonly Brush Green = Frozen(0x35, 0xD9, 0x6B);
    public static readonly Brush Edge = FrozenArgb(0x0F, 0xFF, 0xFF, 0xFF), Dark = Frozen(0x11, 0x11, 0x11);

    private static ResourceDictionary? s_icons;

    private static ResourceDictionary Icons => s_icons ??= new ResourceDictionary
    {
        Source = new Uri("pack://application:,,,/NotWin;component/Notch/Dashboard/NotchIcons.xaml"),
    };

    // Fallbacks keep the chrome usable without the app's resources (tests, a failed theme load).
    public static FontFamily Font => Application.Current?.TryFindResource("Font.Grotesk") as FontFamily ?? new FontFamily("Segoe UI");
    public static FontFamily Mono => Application.Current?.TryFindResource("Font.Mono") as FontFamily ?? new FontFamily("Consolas");

    /// <summary>DotGothic16: the dot-matrix face for the Nothing lock-strip (Glance widget). Falls back to <see cref="Mono"/>.</summary>
    public static FontFamily Dot => Application.Current?.TryFindResource("Font.Dot") as FontFamily ?? Mono;

    /// <summary>A tile surface. <paramref name="center"/> centres its content (mockup <c>.t.center</c>).</summary>
    public static Border Tile(UIElement content, bool center = false, Brush? background = null)
    {
        var b = new Border
        {
            Background = background ?? TileBrush,
            BorderBrush = Edge,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(22),
            Padding = new Thickness(12),
            ClipToBounds = true,
            Child = content,
        };
        if (center && content is FrameworkElement fe)
        {
            b.Padding = new Thickness(6); // 1x1 stacks (icon, dots, label) need the room in an 84 DIP cell
            fe.HorizontalAlignment = HorizontalAlignment.Center;
            fe.VerticalAlignment = VerticalAlignment.Center;
        }
        if (background is null)
        {
            b.MouseEnter += (_, _) => b.Background = HoverBrush;
            b.MouseLeave += (_, _) => b.Background = TileBrush;
        }
        return b;
    }

    /// <summary>A 24-unit line icon from <c>NotchIcons.xaml</c> drawn at <paramref name="size"/> DIP.</summary>
    public static FrameworkElement Icon(string name, double size, Brush? stroke = null, Brush? fill = null)
    {
        var path = new Path
        {
            Data = (Geometry)Icons["Icon." + name],
            Stroke = stroke ?? Text,
            Fill = fill,
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        };
        var canvas = new Canvas { Width = 24, Height = 24, Children = { path } };
        return new Viewbox { Width = size, Height = size, Child = canvas, SnapsToDevicePixels = true };
    }

    /// <summary>Small uppercase label (Geist Mono 11, dim; Nothing design: labels are 11 px at the smallest).</summary>
    public static TextBlock Label(string text, Brush? brush = null) => new()
    {
        Text = text.ToUpperInvariant(),
        FontFamily = Mono,
        FontWeight = FontWeights.Normal,
        FontSize = 11,
        Foreground = brush ?? Dim,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public static TextBlock Body(string text, double size, FontWeight weight, Brush? brush = null) => new()
    {
        Text = text,
        FontFamily = Font,
        FontSize = size,
        FontWeight = weight,
        Foreground = brush ?? Text,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    /// <summary>Toggle switch 40×24 (mockup <c>.tg</c>): off #333 with a light knob; on #F2F2F2 with a dark knob.</summary>
    public static Border Toggle(bool on)
    {
        var knob = new Ellipse
        {
            Width = 18, Height = 18, Fill = on ? Dark : Text,
            HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Margin = new Thickness(3),
        };
        return new Border
        {
            Width = 40, Height = 24, CornerRadius = new CornerRadius(12),
            Background = on ? Text : Frozen(0x33, 0x33, 0x33),
            Child = new Grid { Children = { knob } },
            Cursor = System.Windows.Input.Cursors.Hand,
        };
    }

    public static SolidColorBrush Frozen(byte r, byte g, byte b) => FrozenArgb(0xFF, r, g, b);

    public static SolidColorBrush FrozenArgb(byte a, byte r, byte g, byte b)
    {
        var br = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        br.Freeze();
        return br;
    }
}
