using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using NotWin.Theme;
using NotWin.Widgets;

namespace NotWin.Notch.Dashboard;

/// <summary>
/// The notch dashboard's look in the current theme (Plan 13 follow-up, user 2026-11-26: "the notch tiles are still
/// black"). Same API as <see cref="TileChrome"/> (which stays dark for Settings and the edit popups), but every colour
/// follows <see cref="ShellTheme.Light"/>: light mode = #EFEFEF tiles with ink text inside the frosted white pill.
/// Tiles are built each time the dashboard shows a page, so a theme change takes effect on the next open.
/// </summary>
public static class DashChrome
{
    private static readonly Brush LightTile = Frozen(0xEF, 0xEF, 0xEF), LightHover = Frozen(0xE6, 0xE6, 0xE6);
    private static readonly Brush LightText = Frozen(0x10, 0x10, 0x10), LightDim = Frozen(0x6B, 0x6B, 0x6B);
    private static readonly Brush LightEdge = FrozenArgb(0x0F, 0x00, 0x00, 0x00), LightDark = Frozen(0xF2, 0xF2, 0xF2);
    private static readonly Brush LightOff = Frozen(0xD6, 0xD6, 0xD6), DarkOff = Frozen(0x33, 0x33, 0x33);

    private static bool Light => ShellTheme.Light;

    public static Brush TileBrush => Light ? LightTile : TileChrome.TileBrush;
    public static Brush HoverBrush => Light ? LightHover : TileChrome.HoverBrush;
    public static Brush Text => Light ? LightText : TileChrome.Text;
    public static Brush Dim => Light ? LightDim : TileChrome.Dim;
    public static Brush Edge => Light ? LightEdge : TileChrome.Edge;

    /// <summary>The colour drawn on top of <see cref="Text"/> (a play glyph on a filled circle, a toggle's knob).</summary>
    public static Brush Dark => Light ? LightDark : TileChrome.Dark;

    /// <summary>A step quieter than <see cref="Text"/>: hints, placeholders.</summary>
    public static Brush Muted => Light ? Frozen(0x55, 0x55, 0x55) : Frozen(0xCC, 0xCC, 0xCC);

    /// <summary>A small chip or highlighted row inside a tile.</summary>
    public static Brush Chip => Light ? Frozen(0xE2, 0xE2, 0xE2) : Frozen(0x22, 0x22, 0x22);

    public static Brush ChipHover => Light ? Frozen(0xDA, 0xDA, 0xDA) : Frozen(0x26, 0x26, 0x26);

    public static Brush Red => TileChrome.Red;
    public static Brush Accent => TileChrome.Accent;

    /// <summary>A notch tile, and the discs and chips on it (Settings and the update window keep <see cref="TileBrush"/>).</summary>
    public static Brush CardFill => Light ? LightTile : DarkCard;
    public static Brush Disc => Light ? LightDisc : DarkDisc;
    public static Brush DiscHover => Light ? LightOff : DarkOff;

    private static readonly Brush DarkCard = Frozen(0x1B, 0x1B, 0x1B), DarkCardHover = Frozen(0x20, 0x20, 0x20);
    private static readonly Brush DarkDisc = Frozen(0x2A, 0x2A, 0x2A), LightDisc = Frozen(0xDF, 0xDF, 0xDF);

    /// <summary>Unlit dots in tracks, rings and bars, and dotted rules.</summary>
    public static Brush Unlit => Light ? LightUnlit : DarkUnlit;

    /// <summary>Red for small text and digits (Nothing red itself is too dark to read on a dark tile).</summary>
    public static Brush RedText => Light ? LightRed : DarkRed;

    /// <summary>The accent for small text and digits.</summary>
    public static Brush AccentText => Light ? Theme.Accent.OnLight : Theme.Accent.OnDark;

    /// <summary>Charging.</summary>
    public static Brush Green => Light ? LightGreen : TileChrome.Green;

    private static readonly Brush DarkUnlit = FrozenArgb(0x38, 0xE8, 0xE8, 0xE8), LightUnlit = FrozenArgb(0x26, 0x10, 0x10, 0x10);
    private static readonly Brush DarkRed = Frozen(0xFF, 0x5A, 0x60), LightRed = Frozen(0xC8, 0x14, 0x1C), LightGreen = Frozen(0x1F, 0x9D, 0x49);
    public static FontFamily Font => TileChrome.Font;
    public static FontFamily Mono => TileChrome.Mono;

    public static SolidColorBrush Frozen(byte r, byte g, byte b) => TileChrome.Frozen(r, g, b);
    public static SolidColorBrush FrozenArgb(byte a, byte r, byte g, byte b) => TileChrome.FrozenArgb(a, r, g, b);

    /// <summary>
    /// A tile around a <see cref="Face"/> (redesign 2026-12-23): no padding, the face draws in the tile's own pixels.
    /// <paramref name="radius"/> 42 makes it round: a switch.
    /// </summary>
    internal static Border Card(Face face, double radius = 22, Brush? background = null)
    {
        var (fill, hover) = (background ?? CardFill, Light ? LightHover : DarkCardHover);
        var card = new Border { Background = fill, BorderBrush = Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(radius), ClipToBounds = true, Child = face };
        if (background is null)
        {
            card.MouseEnter += (_, _) => card.Background = hover;
            card.MouseLeave += (_, _) => card.Background = fill;
        }
        return card;
    }

    /// <summary><see cref="TileChrome.Tile"/> in the theme's colours.</summary>
    public static Border Tile(UIElement content, bool center = false, Brush? background = null)
    {
        var tile = TileBrush;
        var hover = HoverBrush;
        var b = new Border
        {
            Background = background ?? tile, BorderBrush = Edge, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(22), Padding = new Thickness(12), ClipToBounds = true, Child = content,
        };
        if (center && content is FrameworkElement fe)
        {
            b.Padding = new Thickness(6);
            fe.HorizontalAlignment = HorizontalAlignment.Center;
            fe.VerticalAlignment = VerticalAlignment.Center;
        }
        if (background is null)
        {
            b.MouseEnter += (_, _) => b.Background = hover;
            b.MouseLeave += (_, _) => b.Background = tile;
        }
        return b;
    }

    public static FrameworkElement Icon(string name, double size, Brush? stroke = null) => TileChrome.Icon(name, size, stroke ?? Text);

    public static TextBlock Label(string text, Brush? brush = null) => TileChrome.Label(text, brush ?? Dim);

    public static TextBlock Body(string text, double size, FontWeight weight, Brush? brush = null) => TileChrome.Body(text, size, weight, brush ?? Text);

    /// <summary>Toggle switch 40×24 in the theme's colours.</summary>
    /// <param name="moved">It was just switched: the knob slides over and the colours change with it.</param>
    public static Border Toggle(bool on, bool moved = false)
    {
        var knob = new Ellipse
        {
            Width = 18, Height = 18, Fill = on ? Dark : Text,
            HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(3),
        };
        var look = new Border
        {
            Width = 40, Height = 24, CornerRadius = new CornerRadius(12), Background = on ? Text : (Light ? LightOff : DarkOff),
            Child = new Grid { Children = { knob } }, Cursor = System.Windows.Input.Cursors.Hand,
        };
        Theme.Plate.SetPressable(look, false); // the row it is in is what is pressed
        if (!moved || !Theme.Motion.On) return look;
        Theme.Motion.Slide(knob, on ? -16 : 16);
        Theme.Shade.From(knob, Shape.FillProperty, ((SolidColorBrush)(on ? Text : Dark)).Color, Theme.Motion.Quick);
        Theme.Shade.From(look, Border.BackgroundProperty, ((SolidColorBrush)(on ? (Light ? LightOff : DarkOff) : Text)).Color, Theme.Motion.Quick);
        return look;
    }
}
