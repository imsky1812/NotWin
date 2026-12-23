using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using NotWin.Notch.Dashboard;
using NotWin.Theme;

namespace NotWin.Panel;

/// <summary>What the quick settings are drawn with. Colours are theme resources (Shell.*), so an open panel follows light / dark at once.</summary>
internal static class PanelParts
{
    public static TextBlock Words(string text, double size = 13, string ink = "Shell.Text", bool strong = false) => new TextBlock
    {
        Text = text, FontFamily = TileChrome.Font, FontSize = size, FontWeight = strong ? FontWeights.Medium : FontWeights.Normal,
        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
    }.Themed(TextBlock.ForegroundProperty, ink);

    public static TextBlock Mono(string text, double size = 11, string ink = "Shell.Dim") => new TextBlock
    {
        Text = text, FontFamily = TileChrome.Mono, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
    }.Themed(TextBlock.ForegroundProperty, ink);

    public static FrameworkElement Icon(string name, double size, string ink = "Shell.Text")
    {
        var icon = Look.Icon(name, size, Brushes.White);
        Ink(icon, ink);
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        return icon;
    }

    public static void Ink(DependencyObject part, string key)
    {
        if (part is Shape s)
        {
            if (s.Stroke is not null) s.SetResourceReference(Shape.StrokeProperty, key);
            if (s.Fill is not null) s.SetResourceReference(Shape.FillProperty, key);
        }
        foreach (var child in LogicalTreeHelper.GetChildren(part)) if (child is DependencyObject d) Ink(d, key);
    }

    public static Border Card(UIElement content, double radius = 24) => new Border { CornerRadius = new(radius), Child = content }.Themed(Border.BackgroundProperty, "Shell.Card");

    /// <summary>The ring around what the keyboard is on.</summary>
    public static readonly Style Ring = MakeRing();

    private static Style MakeRing()
    {
        var ring = new FrameworkElementFactory(typeof(Border));
        ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(20));
        ring.SetValue(Border.BorderThicknessProperty, new Thickness(1.6));
        ring.SetValue(FrameworkElement.MarginProperty, new Thickness(-3));
        ring.SetResourceReference(Border.BorderBrushProperty, "Shell.Text");
        return new Style { Setters = { new Setter(Control.TemplateProperty, new ControlTemplate { VisualTree = ring }) } };
    }

    /// <summary>Something to press, with the pointer or with Enter / Space: named for screen readers, dimmer while it is held down.</summary>
    public static T Press<T>(this T b, string says, Action act) where T : Border
    {
        b.Cursor = Cursors.Hand;
        b.ToolTip = says;
        AutomationProperties.SetName(b, says);
        b.MouseEnter += (_, _) => Motion.Dim(b, 0.82);
        b.MouseLeave += (_, _) => Motion.Dim(b, 1);
        b.MouseLeftButtonDown += (_, _) => Motion.Dim(b, 0.6);
        b.MouseLeftButtonUp += (_, _) => Motion.Dim(b, b.IsMouseOver ? 0.82 : 1);
        (b.Focusable, b.FocusVisualStyle) = (true, Ring);
        b.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space && !e.IsRepeat && b.IsHitTestVisible) { e.Handled = true; act(); } };
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; act(); };
        return b;
    }

    public static Border Pill(string text, Action act) =>
        new Border { CornerRadius = new(14), Height = 28, Padding = new(12, 0, 12, 0), Child = Words(text, 12) }.Themed(Border.BackgroundProperty, "Shell.Disc").Press(text, act);

    public static Border Disc(UIElement content, double size, string fill = "Shell.Disc") =>
        new Border { Width = size, Height = size, CornerRadius = new(size / 2), Child = content }.Themed(Border.BackgroundProperty, fill);
}

/// <summary>The scale behind a slider: three rows of dots, lit up to the value.</summary>
internal sealed class DotScale : FrameworkElement
{
    public static readonly DependencyProperty OnProperty = DependencyProperty.Register(nameof(On), typeof(Brush), typeof(DotScale), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty OffProperty = DependencyProperty.Register(nameof(Off), typeof(Brush), typeof(DotScale), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush On { get => (Brush)GetValue(OnProperty); set => SetValue(OnProperty, value); }
    public Brush Off { get => (Brush)GetValue(OffProperty); set => SetValue(OffProperty, value); }

    private double _lit;
    /// <summary>Up to where (from the left) dots are lit.</summary>
    public double Lit { get => _lit; set { _lit = value; InvalidateVisual(); } }

    protected override void OnRender(DrawingContext dc)
    {
        const double pitch = 6, dot = 3.2;
        var columns = (int)((ActualWidth - dot) / pitch) + 1;
        if (columns < 2) return;
        var step = (ActualWidth - dot) / (columns - 1); // the last column ends with the track
        var top = (ActualHeight - 2 * pitch) / 2;
        for (var c = 0; c < columns; c++)
        {
            var x = c * step + dot / 2;
            for (var r = 0; r < 3; r++) dc.DrawEllipse(x <= _lit ? On : Off, null, new(x, top + r * pitch), dot / 2, dot / 2);
        }
    }
}
