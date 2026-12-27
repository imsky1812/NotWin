using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using NotWin.Core.Notch;
using NotWin.Notch;
using NotWin.Notch.Dashboard;

namespace NotWin.Theme;

/// <summary>The colours, icons and small parts of NotWin's own programs and panels, from the approved mockups (2026-12-23). Colours are taken when a part is made: a theme change builds it again.</summary>
internal static class Look
{
    public static bool Light { get; set; }

    /// <summary>Parts made until it is disposed are the dark ones, in either theme (over a picture or a darkened screen).</summary>
    public static IDisposable Dark() => new Darkened();

    private sealed class Darkened : IDisposable
    {
        private readonly bool _was = Light;
        public Darkened() => Light = false;
        public void Dispose() => Light = _was;
    }

    private static readonly Dictionary<uint, Brush> Brushes = [];

    public static Brush Of(uint argb)
    {
        if (Brushes.TryGetValue(argb, out var b)) return b;
        b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        b.Freeze();
        return Brushes[argb] = b;
    }

    private static Brush Pick(uint dark, uint light) => Of(Light ? light : dark);

    public static Brush Window => Pick(0xFF070707, 0xFFE9E9E8);
    public static Brush Sheet => Pick(0xFF121212, 0xFFFAFAFA);
    public static Brush Card => Pick(0xFF1B1B1B, 0xFFEFEFEF);
    public static Brush CardHover => Pick(0xFF232323, 0xFFE7E7E7);
    public static Brush Edge => Pick(0x17FFFFFF, 0x14000000);
    public static Brush Text => Pick(0xFFEDEDED, 0xFF101010);
    public static Brush Dim => Pick(0xFF8F8F8F, 0xFF6C6C6C);
    public static Brush Picked => Pick(0xFF262626, 0xFFE3E3E3);
    public static Brush Hover => Pick(0x0DFFFFFF, 0x0A000000);
    public static Brush Unlit => Pick(0x2BE8E8E8, 0x24101010);
    public static Brush Ink => Pick(0xFF0D0D0D, 0xFFF6F6F6); // on a filled pill
    public static Brush Float => Pick(0xFF222222, 0xFFFFFFFF); // dock, menus, questions
    public static Brush FolderBack => Pick(0xFF343434, 0xFFC4C4C4);
    public static Brush FolderFront => Pick(0xFF242424, 0xFFDCDCDC);
    public static Brush Paper => Pick(0xFFE8E8E8, 0xFFFFFFFF);
    public static Brush Page => Pick(0xFF303030, 0xFFD5D5D5); // seen on a selected row too
    public static Brush PageFold => Pick(0xFF454545, 0xFFBBBBBB);
    public static Brush Danger => Pick(0xFFFF5A60, 0xFFC8141C);
    public static Brush Red => Of(0xFFD71921); // warnings, ending, deleting
    public static Brush Accent => Theme.Accent.Fill;
    public static Brush AccentHover => Theme.Accent.Hover;
    public static Brush White => Of(0xFFFFFFFF);
    public static Brush Black => Of(0xFF111111);
    public static Brush SoftWhite => Of(0xCCFFFFFF);
    public static Brush Veil => Of(0xB8000000);
    public static Brush Band => Pick(0x14FFFFFF, 0x12000000);
    public static Brush Clear => System.Windows.Media.Brushes.Transparent; // still takes clicks

    /// <summary>Darkens a picture's foot so its caption reads.</summary>
    public static Brush Scrim { get; } = Freeze(new LinearGradientBrush(
        [new(Color.FromArgb(0, 0, 0, 0), 0.45), new(Color.FromArgb(0xC4, 0, 0, 0), 1)], new Point(0, 0), new Point(0, 1)));

    public static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    private static readonly Dictionary<string, string> Paths = new()
    {
        ["home"] = "M4 11 12 4l8 7v9h-5v-6H9v6H4Z", ["desk"] = "M3 5h18v11H3ZM9 20h6M12 16v4", ["dl"] = "M12 4v11M7 10.5l5 5 5-5M5 20h14",
        ["doc"] = "M6 3h8l4 4v14H6ZM14 3v4h4M9 12h6M9 16h6", ["pic"] = "M4 5h16v14H4ZM4 16l5-5 4 4 3-3 4 4M15.5 9h.01", ["vid"] = "M3 6h12v12H3ZM15 10.5l6-3v9l-6-3",
        ["drive"] = "M4 13h16v6H4ZM4 13l3-8h10l3 8M16.5 16h.01", ["bin"] = "M5 7h14M9 7V4h6v3M7 7l1 13h8l1-13M10.5 11v5M13.5 11v5",
        ["net"] = "M4 4h7v6H4ZM13 14h7v6h-7ZM7.5 10v7H13", ["folder"] = "M3 6h6l2 2.5h10V19H3Z", ["search"] = "M10.5 4a6.5 6.5 0 1 1 0 13 6.5 6.5 0 0 1 0-13ZM15.5 15.5 20 20",
        ["plus"] = "M12 5v14M5 12h14", ["cut"] = "M7 15.5a2.5 2.5 0 1 1 0 5 2.5 2.5 0 0 1 0-5ZM17 15.5a2.5 2.5 0 1 1 0 5 2.5 2.5 0 0 1 0-5ZM8.5 16 17 4M15.5 16 7 4",
        ["copy"] = "M8 8h12v12H8ZM16 8V4H4v12h4", ["paste"] = "M8 5H5v16h14V5h-3M8 3h8v4H8Z", ["share"] = "M12 15V4M8 7.5 12 3.5l4 4M5 12v8h14v-8",
        ["sort"] = "M7 5v14M4 16l3 3 3-3M13 7h7M13 12h5M13 17h3", ["list"] = "M4 6h16M4 12h16M4 18h16", ["grid"] = "M4 4h7v7H4ZM13 4h7v7h-7ZM4 13h7v7H4ZM13 13h7v7h-7Z",
        ["pane"] = "M3 5h18v14H3ZM14.5 5v14", ["back"] = "M15 5l-7 7 7 7", ["fwd"] = "M9 5l7 7-7 7", ["x"] = "M6 6l12 12M18 6 6 18", ["min"] = "M5 12h14", ["max"] = "M6 6h12v12H6Z",
        ["restore"] = "M5 9h10v10H5ZM9 9V5h10v10h-4", ["more"] = "M5.5 12h.01M12 12h.01M18.5 12h.01",
        ["star"] = "M12 4l2.4 5.2 5.6.7-4.1 3.9 1 5.6L12 16.7l-4.9 2.7 1-5.6L4 9.9l5.6-.7Z", ["open"] = "M14 4h6v6M20 4l-9 9M18 13v7H4V6h7",
        ["zip"] = "M4 4h16v16H4ZM12 4v2M12 8v2M12 12v2", ["info"] = "M12 4a8 8 0 1 1 0 16 8 8 0 0 1 0-16ZM12 11v5M12 8h.01", ["term"] = "M3 5h18v14H3ZM7 10l3 2.5-3 2.5M12.5 15.5h4",
        ["pause"] = "M9 6v12M15 6v12", ["play"] = "M8 5l11 7-11 7Z", ["undo"] = "M9 5 4 10l5 5M4 10h10a5.5 5.5 0 0 1 0 11h-3", ["check"] = "M5 12.5 10 17.5 19 7.5",
        ["eye"] = "M2.5 12S6 5.500 12 5.500 21.500 12 21.500 12 18 18.500 12 18.500 2.500 12 2.500 12ZM12 9.500a2.500 2.500 0 1 1 0 5 2.500 2.500 0 0 1 0-5Z",
        ["arrow"] = "M5 19 19 5M10 5h9v9",
        ["phone"] = "M7 3h10v18H7ZM11 18h2", ["usb"] = "M8 10h8v11H8ZM9.500 10V4h5v6M11.500 7h1", ["eject"] = "M12 5l7 8H5ZM5 17.500h14",
        ["box"] = "M4 6h16v12H4Z",
        ["mark"] = "M5 19h14M8 15l8-11 3 2-7 10H8Z",
        ["blur"] = "M5 5h.01M12 5h.01M19 5h.01M5 12h.01M12 12h.01M19 12h.01M5 19h.01M12 19h.01M19 19h.01",
        ["full"] = "M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5",
        ["winw"] = "M3 5h18v14H3ZM3 9h18",
        ["rot"] = "M19 12a7 7 0 1 1-2-5M19 4v4h-4",
        ["crop"] = "M7 3v14h14M3 7h14v14",
        ["cc"] = "M3 5h18v14H3ZM10 10.5a2 2 0 1 0 0 3M17 10.5a2 2 0 1 0 0 3",
        ["vol"] = "M4 10v4h3l5 4V6L7 10ZM15.5 9a4 4 0 0 1 0 6M18 6.5a8 8 0 0 1 0 11",
        ["mute"] = "M4 10v4h3l5 4V6L7 10ZM16 10l5 5M21 10l-5 5",
        ["link"] = "M10 14a4 4 0 0 0 6 0l3-3a4 4 0 0 0-6-6l-1 1M14 10a4 4 0 0 0-6 0l-3 3a4 4 0 0 0 6 6l1-1",
        ["chip"] = "M7 7h10v10H7ZM10 3v4M14 3v4M10 17v4M14 17v4M3 10h4M3 14h4M17 10h4M17 14h4",
        ["save"] = "M5 4h11l3 3v13H5ZM8 4v5h7V4M8 20v-6h8v6",
        ["down2"] = "M6 9l6 6 6-6", ["leaf"] = "M19 4C9 4 5 8.500 5 13.500a5.500 5.500 0 0 0 5.500 5.500C16 19 19 14 19 4ZM5 20l7-8", ["pen"] = "M4 20l1-4.500L16 4.500l3.500 3.500L8.500 19ZM13.500 7l3.500 3.500",
        ["app"] = "M4 4h7v7H4ZM13 4h7v7h-7ZM4 13h7v7H4ZM16.5 13a3.5 3.5 0 1 1 0 7 3.5 3.5 0 0 1 0-7Z",
        ["pip"] = "M3 5h18v14H3ZM12 12h7v5h-7Z",
        ["back2"] = "M9 5h12v14H9l-6-7ZM13 9.5l5 5M18 9.5l-5 5",
        ["globe"] = "M12 4a8 8 0 1 1 0 16 8 8 0 0 1 0-16ZM4 12h16M12 4c-5 5-5 11 0 16M12 4c5 5 5 11 0 16",
        ["calc"] = "M6 3h12v18H6ZM9 7h6M9 12h.01M12 12h.01M15 12h.01M9 16h.01M12 16h.01M15 16h.01",
        ["up"] = "M12 20V5M6 11l6-6 6 6",
        ["down"] = "M12 4v15M6 13l6 6 6-6",
        ["fit"] = "M8 4H4v4M16 4h4v4M8 20H4v-4M16 20h4v-4M8 8h8v8H8Z",
        ["redo"] = "M15 5l5 5-5 5M20 10H10a5.5 5.5 0 0 0 0 11h3",
        ["print"] = "M7 8V3h10v5M7 17H4V8h16v9h-3M7 14h10v7H7Z",
        ["zoomin"] = "M10.5 4a6.5 6.5 0 1 1 0 13 6.5 6.5 0 0 1 0-13ZM15.5 15.5 20 20M10.5 8v5M8 10.5h5",
        ["zoomout"] = "M10.5 4a6.5 6.5 0 1 1 0 13 6.5 6.5 0 0 1 0-13ZM15.5 15.5 20 20M8 10.5h5",
        ["flip"] = "M12 3v18M9 7 3 17h6ZM15 7l6 10h-6Z",
        ["lock"] = "M6 11h12v9H6ZM8.500 11V8a3.500 3.500 0 0 1 7 0v3", ["half"] = "M12 4a8 8 0 1 1 0 16 8 8 0 0 1 0-16ZM12 4v16M15 5v14M18 7.500v9",
        ["swap"] = "M4 8h15M15 4l4 4-4 4M20 16H5M9 12l-4 4 4 4", ["pin"] = "M9 4h6l-1 6 3 3H7l3-3ZM12 13v7", ["shield"] = "M12 3l7 3v6c0 4.500-3 7.500-7 9-4-1.500-7-4.500-7-9V6Z",
        ["power"] = "M12 3.500v8M7 6.500a7.500 7.500 0 1 0 10 0", ["moon"] = "M19.500 14.500A8 8 0 1 1 9.500 4.500a6.500 6.500 0 0 0 10 10Z",
        ["gear"] = "M12 9a3 3 0 1 1 0 6 3 3 0 0 1 0-6ZM12 3v3M12 18v3M3 12h3M18 12h3M5.600 5.600 7.700 7.700M16.300 16.300l2.100 2.100M5.600 18.400l2.100-2.100M16.300 7.700l2.100-2.100",
        ["tab"] = "M3 8h18v11H3ZM3 8V5h8v3", ["restoreBin"] = "M12 15V5M8 8.500 12 4.500l4 4M5 14v6h14v-6",
    };
    private static readonly Dictionary<string, Geometry> Shapes = [];

    /// <summary>A 24-unit line icon.</summary>
    public static FrameworkElement Icon(string name, double size, Brush? stroke = null, Brush? fill = null, double line = 1.55)
    {
        if (!Paths.TryGetValue(name, out var data)) return TileChrome.Icon(name, size, stroke ?? Text, fill);
        if (!Shapes.TryGetValue(name, out var shape)) Shapes[name] = shape = Freeze(Geometry.Parse(data));
        var path = new Path
        {
            Data = shape, Stroke = stroke ?? Text, Fill = fill, StrokeThickness = name is "more" or "blur" ? 2.2 : line,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        };
        return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24, Children = { path } } };
    }

    /// <summary>The page of a colour the user copied.</summary>
    public static Brush Of(byte r, byte g, byte b) => Of(0xFF000000 | (uint)r << 16 | (uint)g << 8 | b);

    public static TextBlock Words(string text, double size = 13.5, Brush? ink = null, bool strong = false) => new()
    {
        Text = text, FontFamily = TileChrome.Font, FontSize = size, Foreground = ink ?? Text, FontWeight = strong ? FontWeights.Medium : FontWeights.Normal,
        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
    };

    public static TextBlock Mono(string text, double size = 11, Brush? ink = null) => new()
    {
        Text = text, FontFamily = TileChrome.Mono, FontSize = size, Foreground = ink ?? Dim, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
    };

    public static DotMatrix Dots(string text, double dot, double gap, Brush? ink = null) => new()
    {
        Text = text, Dot = dot, Gap = gap, Fill = ink ?? Text, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>A count in dots; more than four digits would run out of its place.</summary>
    public static string Count(int n) => Math.Min(n, 9999).ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static T At<T>(this T e, int column = 0, int row = 0, int columns = 1, int rows = 1) where T : UIElement
    {
        Grid.SetColumn(e, column); Grid.SetRow(e, row); Grid.SetColumnSpan(e, columns); Grid.SetRowSpan(e, rows);
        return e;
    }

    public static T Gap<T>(this T e, double left = 0, double top = 0, double right = 0, double bottom = 0) where T : FrameworkElement
    {
        e.Margin = new Thickness(left, top, right, bottom);
        return e;
    }

    public static StackPanel Row(params UIElement[] parts)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var e in parts) p.Children.Add(e);
        return p;
    }

    public static Grid Columns(string widths, params UIElement[] parts)
    {
        var g = new Grid();
        foreach (var w in widths.Split(' ')) g.ColumnDefinitions.Add(new() { Width = (GridLength)new GridLengthConverter().ConvertFromInvariantString(w)! });
        for (var i = 0; i < parts.Length; i++) { Grid.SetColumn(parts[i], i); g.Children.Add(parts[i]); }
        return g;
    }

    /// <summary>A round button with one icon.</summary>
    public static Chip Round(string icon, string says, Action act, double size = 34, double glyph = 17, Brush? fill = null, Brush? ink = null)
    {
        var b = new Chip { Width = size, Height = size, Radius = new(size / 2), Rest = fill ?? Clear, Content = Icon(icon, glyph, ink), ToolTip = says };
        AutomationProperties.SetName(b, says);
        b.Click += (_, _) => act();
        return b;
    }

    /// <summary>A window's close button: a red dot, with its cross while the pointer is over the window's buttons, as on a Mac (user 2026-12-24).</summary>
    public static Chip CloseDot(Action act, double size = 34)
    {
        var cross = new Path { Data = CrossShape, Stroke = White, StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Opacity = 0 };
        var dot = new System.Windows.Shapes.Ellipse { Width = 14, Height = 14, Fill = Red };
        var b = new Chip { Width = size, Height = size, Radius = new(size / 2), Over = Clear, Content = new Grid { Width = 14, Height = 14, Children = { dot, cross } }, ToolTip = "Close" };
        AutomationProperties.SetName(b, "Close");
        b.Click += (_, _) => act();
        UIElement near = b;
        bool over = false;
        void Show()
        {
            var on = over || b.IsKeyboardFocused && InputManager.Current.MostRecentInputDevice is KeyboardDevice;
            cross.BeginAnimation(UIElement.OpacityProperty, Motion.On && b.IsVisible ? new System.Windows.Media.Animation.DoubleAnimation(on ? 1 : 0, TimeSpan.FromMilliseconds(on ? 90 : 160)) : null);
            cross.Opacity = on ? 1 : 0;
        }
        void In(object s, MouseEventArgs e) { over = true; Show(); }
        void Out(object s, MouseEventArgs e) { over = false; Show(); }
        b.Loaded += (_, _) =>
        {
            near.MouseEnter -= In;
            near.MouseLeave -= Out;
            near = b.Parent as StackPanel ?? (UIElement)b; // the row of buttons it stands in
            near.MouseEnter += In;
            near.MouseLeave += Out;
            over = near.IsMouseOver; // the row is made anew when the window grows, under a pointer that has not moved
            Show();
        };
        b.IsKeyboardFocusedChanged += (_, _) => Show();
        b.MouseEnter += (_, _) => dot.Fill = Of(0xFFE8323A);
        b.MouseLeave += (_, _) => dot.Fill = Red;
        return b;
    }

    private static readonly Geometry CrossShape = Freeze(Geometry.Parse("M4.7 4.7L9.3 9.3M9.3 4.7L4.7 9.3"));

    /// <summary>A pill with an icon and a word; <paramref name="filled"/>: the one that is meant.</summary>
    public static Chip Pill(string? icon, string text, Action act, bool filled, double height = 38)
    {
        var ink = filled ? Ink : Text;
        var label = Words(text, 13.5, ink, true);
        var b = new Chip
        {
            Height = height, Radius = new(height / 2), Padding = new(icon is null ? 18 : 13, 0, icon is null ? 18 : 16, 0), Rest = filled ? Text : Card, Over = filled ? Text : CardHover,
            Content = icon is null ? label : Row(Icon(icon, 17, ink).Gap(right: 8), label),
        };
        AutomationProperties.SetName(b, text);
        b.Click += (_, _) => act();
        return b;
    }

    /// <summary>The page icon with the file's type on it.</summary>
    public static FrameworkElement Sheet34(string tag, double zoom = 1, Brush? page = null, Brush? fold = null, Brush? ink = null)
    {
        var c = new Canvas { Width = 34, Height = 42 };
        c.Children.Add(new Path { Data = PageShape, Fill = page ?? Page });
        c.Children.Add(new Path { Data = FoldShape, Fill = fold ?? PageFold });
        var t = Mono(tag, 9.5, ink ?? Text);
        t.Width = 34;
        t.TextAlignment = TextAlignment.Center;
        t.TextTrimming = TextTrimming.None;
        Canvas.SetTop(t, 22);
        c.Children.Add(t);
        return new Viewbox { Width = 34 * zoom, Height = 42 * zoom, Child = c };
    }

    private static readonly Geometry PageShape = Freeze(Geometry.Parse("M8 1H22L33 12V34a7 7 0 0 1-7 7H8a7 7 0 0 1-7-7V8A7 7 0 0 1 8 1Z")), FoldShape = Freeze(Geometry.Parse("M22 1V8a4 4 0 0 0 4 4h7Z"));

    /// <summary>NotWin's mark: a window with one pane missing.</summary>
    public static Canvas Mark(double size)
    {
        var c = new Canvas { Width = size, Height = size };
        var k = size / 22;
        foreach (var (x, y) in new[] { (0, 0), (12, 0), (0, 12) })
        {
            var r = new Rectangle { Width = 10 * k, Height = 10 * k, RadiusX = 2.5 * k, RadiusY = 2.5 * k, Fill = Text };
            Canvas.SetLeft(r, x * k); Canvas.SetTop(r, y * k);
            c.Children.Add(r);
        }
        var dot = new Ellipse { Width = 6 * k, Height = 6 * k, Fill = Red };
        Canvas.SetLeft(dot, 14 * k); Canvas.SetTop(dot, 14 * k);
        c.Children.Add(dot);
        return c;
    }

    /// <summary>The thin upright line between groups of buttons.</summary>
    public static Border Bar() => new() { Width = 1, Height = 20, Background = Edge, Margin = new(8, 0, 8, 0) };

    /// <summary>A bar of buttons that floats over the content.</summary>
    public static Border Floating(UIElement content, double height = 56) => new()
    {
        Height = height, CornerRadius = new(Math.Min(30, height / 2)), Background = Float, BorderBrush = Edge, BorderThickness = new(1), Padding = new(10, 0, 10, 0), Child = content,
    };

    public static TextBox Field(double size = 13.5) => new()
    {
        Background = Clear, BorderThickness = new(0), Foreground = Text, CaretBrush = Text, SelectionBrush = Red, FontFamily = TileChrome.Font, FontSize = size,
        VerticalContentAlignment = VerticalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FocusVisualStyle = null, Padding = new(0),
    };

    /// <summary>A field with words in it for as long as it is empty.</summary>
    public static Grid Hinted(TextBox field, string says)
    {
        var hint = Words(says, field.FontSize, Dim);
        hint.IsHitTestVisible = false;
        var empty = new DataTrigger { Binding = new System.Windows.Data.Binding("Text.Length") { Source = field }, Value = 0, Setters = { new Setter(UIElement.VisibilityProperty, Visibility.Visible) } };
        hint.Style = new Style(typeof(TextBlock)) { Setters = { new Setter(UIElement.VisibilityProperty, Visibility.Collapsed) }, Triggers = { empty } };
        return new() { Children = { hint, field } };
    }

    /// <summary>NotWin's thin scroll bar, as in the launcher.</summary>
    public static ScrollViewer Scroller(UIElement content, double end = 0)
    {
        var s = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        if (Application.Current?.TryFindResource("ScrollBar.Thin") is Style thin) s.Resources[typeof(ScrollBar)] = thin;
        if (end > 0 && content is FrameworkElement f) f.Margin = new(f.Margin.Left, f.Margin.Top, f.Margin.Right, end);
        return s;
    }
}

/// <summary>A button of any round shape: a fill at rest and another under the pointer.</summary>
internal sealed class Chip : Button
{
    private static readonly ControlTemplate Shape = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate TargetType="Button" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
          <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}"
                  CornerRadius="{Binding Radius, RelativeSource={RelativeSource TemplatedParent}}" Padding="{TemplateBinding Padding}">
            <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center" />
          </Border>
        </ControlTemplate>
        """);

    private static readonly Style Ring = (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><Setter Property="Control.Template"><Setter.Value><ControlTemplate>
          <Rectangle RadiusX="17" RadiusY="17" Stroke="#8F8F8F" StrokeThickness="1.5" />
        </ControlTemplate></Setter.Value></Setter></Style>
        """);

    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Reading.ChipPeer(this);

    private Brush _rest = Look.Clear;
    private readonly Brush _hover = Look.Hover;

    public CornerRadius Radius { get; init; } = new(17);
    public Brush Rest { get => _rest; set { _rest = value; Background = IsMouseOver ? Hovered : value; } }
    public Brush? Over { get; init; }

    // A filled one keeps its fill: a see-through hover would show what is behind it.
    private Brush Hovered => Over ?? (_rest == Look.Clear ? _hover : _rest);

    public Chip()
    {
        Template = Shape;
        FocusVisualStyle = Ring;
        BorderThickness = new(0);
        Background = _rest;
        Cursor = Cursors.Hand;
        IsEnabledChanged += (_, _) => Opacity = IsEnabled ? 1 : 0.3;
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(this, true);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        if (e.Property == IsMouseOverProperty) Shade.Change(this, BackgroundProperty, (bool)e.NewValue, () => base.OnPropertyChanged(e));
        else base.OnPropertyChanged(e);
    }

    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); Background = Hovered; }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); Background = _rest; }
}

/// <summary>A field of dots, filled column by column, its last lit dot red and larger.</summary>
internal sealed class DotField(int columns, int rows, double pitch, double dot, bool wholeColumns = false) : FrameworkElement
{
    private double _share;
    private readonly Brush _on = Look.Text, _off = Look.Unlit;

    /// <summary>The last lit dot; null: like the others.</summary>
    public Brush? Head { get; set; } = Look.Accent;
    public Brush? On { get; init; }
    public Brush? Off { get; init; }

    public double Share { get => _share; set { _share = Math.Clamp(value, 0, 1); InvalidateVisual(); } }

    protected override Size MeasureOverride(Size s) => new(columns * pitch, rows * pitch);

    protected override void OnRender(DrawingContext dc)
    {
        var steps = wholeColumns ? columns : columns * rows;
        var lit = _share <= 0 ? 0 : Math.Max(1, (int)Math.Round(_share * steps));
        for (var i = 0; i < columns * rows; i++)
        {
            var step = wholeColumns ? i / rows : i;
            var head = step == lit - 1 && Head is not null;
            var r = (head && !wholeColumns ? dot * 1.35 : dot) / 2;
            dc.DrawEllipse(head ? Head : step < lit ? On ?? _on : Off ?? _off, null, new(i / rows * pitch + dot / 2, i % rows * pitch + dot / 2), r, r);
        }
    }
}

/// <summary>The same around a circle.</summary>
internal sealed class DotRing(double size, int count, double dot, double share) : FrameworkElement
{
    private double _share = share;
    private readonly Brush _on = Look.Text, _off = Look.Unlit;
    public double Share { get => _share; set { _share = Math.Clamp(value, 0, 1); InvalidateVisual(); } }

    protected override Size MeasureOverride(Size s) => new(size, size);

    protected override void OnRender(DrawingContext dc)
    {
        var lit = _share <= 0 ? 0 : Math.Max(1, (int)Math.Round(_share * count));
        for (var i = 0; i < count; i++)
        {
            var a = i * 2 * Math.PI / count;
            var r = (i == lit - 1 ? dot * 1.4 : dot) / 2;
            dc.DrawEllipse(i == lit - 1 ? Look.Accent : i < lit ? _on : _off, null,
                new(size / 2 + (size / 2 - dot) * Math.Sin(a), size / 2 - (size / 2 - dot) * Math.Cos(a)), r, r);
        }
    }
}

/// <summary>A dotted rule.</summary>
internal sealed class DotRule : FrameworkElement
{
    private readonly Brush _dots = Look.Unlit;
    public DotRule() => Height = 2;

    protected override void OnRender(DrawingContext dc)
    {
        for (double x = 1.5; x < ActualWidth; x += 7) dc.DrawEllipse(_dots, null, new(x, 1), 1, 1);
    }
}

/// <summary>A picture that fills its rounded frame.</summary>
internal sealed class Picture : Border
{
    public Picture(double radius) { CornerRadius = new(radius); Background = Look.Card; }

    public void Show(ImageSource image, Stretch stretch = Stretch.UniformToFill) =>
        Background = Look.Freeze(new ImageBrush(image) { Stretch = stretch });
}
