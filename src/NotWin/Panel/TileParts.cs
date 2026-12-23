using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using NotWin.Theme;

namespace NotWin.Panel;

/// <summary>
/// A quick-settings tile: a card with a round icon, red while the radio is on. The main area toggles; the ▸ area on the
/// right expands the tile's list.
/// </summary>
public sealed class Tile : Border
{
    private readonly TextBlock _title, _sub;
    private readonly FrameworkElement _glyph;
    private readonly Border _disc;
    private readonly Path _chevron;
    private readonly string _name;

    public event Action? Toggled;
    public event Action? Expanded;

    public Tile(string title, string icon)
    {
        _name = title;
        Height = 66;
        CornerRadius = new CornerRadius(24);
        SetResourceReference(BackgroundProperty, "Shell.Card");
        _glyph = PanelParts.Icon(icon, 19);
        _disc = PanelParts.Disc(_glyph, 38);
        _title = PanelParts.Words(title, 13.5, strong: true);
        _sub = PanelParts.Words("", 11.5, "Shell.Dim");
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 0), Children = { _title, _sub } };
        var main = new Border { Background = Brushes.Transparent, Padding = new Thickness(11, 0, 0, 0), Child = Theme.Look.Columns("Auto *", _disc, text) }.Press(title, () => Toggled?.Invoke());

        _chevron = new Path
        {
            Data = Geometry.Parse("M9,6 L15,12 L9,18"), StrokeThickness = 1.8,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            RenderTransform = new RotateTransform(0, 12, 12), // spun to point down when the list is open
        };
        _chevron.SetResourceReference(Shape.StrokeProperty, "Shell.Dim");
        var more = new Border
        {
            Width = 26, Background = Brushes.Transparent,
            Child = new Viewbox { Width = 15, Height = 15, Child = new Canvas { Width = 24, Height = 24, Children = { _chevron } } },
        }.Press($"{title} list", () => Expanded?.Invoke());
        Child = Theme.Look.Columns("* Auto", main, more);
        SetOn(false, "");
    }

    // Colours are theme resources (Shell.*, user 2026-11-26), so an open panel follows light / dark mode at once.
    public void SetOn(bool on, string subline)
    {
        _disc.SetResourceReference(BackgroundProperty, on ? "Shell.OnBg" : "Shell.Disc");
        PanelParts.Ink(_glyph, on ? "Shell.OnText" : "Shell.Text");
        _sub.Text = subline;
        _sub.ToolTip = subline.Length > 11 ? subline : null;
        System.Windows.Automation.AutomationProperties.SetName(this, $"{_name}: {subline}");
    }

    /// <summary>Turns the ▸ chevron to point down (▾) while the tile's list is open, and back when it closes.</summary>
    public void SetExpanded(bool expanded)
    {
        var rotate = (RotateTransform)_chevron.RenderTransform;
        var anim = new DoubleAnimation(expanded ? 90 : 0, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        rotate.BeginAnimation(RotateTransform.AngleProperty, anim);
    }
}

/// <summary>A tile's expanded list (mockup .list): rounded #0D FFFFFF box, rows with a right-hand action label.</summary>
public sealed class TileList : Border
{
    private readonly StackPanel _rows = new();

    public TileList()
    {
        SetResourceReference(BackgroundProperty, "Shell.Card");
        CornerRadius = new CornerRadius(20);
        Padding = new Thickness(6);
        Margin = new Thickness(0, 0, 0, 8);
        Child = _rows;
        Visibility = Visibility.Collapsed;
    }

    public void Clear() => _rows.Children.Clear();

    public void AddRow(string text, string? action, Action? onClick, bool dim = false)
    {
        var label = PanelParts.Words(action ?? "", 12, "Shell.Dim");
        label.Margin = new Thickness(10, 0, 0, 0);
        DockPanel.SetDock(label, System.Windows.Controls.Dock.Right);
        var name = new TextBlock
        {
            Text = text, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
        };
        name.SetResourceReference(TextBlock.ForegroundProperty, dim ? "Shell.Dim" : "Shell.Text");
        var row = new Border
        {
            CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 9, 12, 9), Background = Brushes.Transparent,
            Cursor = onClick is null ? Cursors.Arrow : Cursors.Hand, Child = new DockPanel { Children = { label, name } },
        };
        row.MouseEnter += (_, _) => { if (onClick is not null) row.SetResourceReference(BackgroundProperty, "Shell.Hover"); };
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        if (onClick is not null)
        {
            row.MouseLeftButtonUp += (_, _) => onClick();
            (row.Focusable, row.FocusVisualStyle) = (true, PanelParts.Ring);
            row.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space && !e.IsRepeat) { e.Handled = true; onClick(); } };
            System.Windows.Automation.AutomationProperties.SetName(row, action is { Length: > 1 } ? $"{action}: {text}" : text);
        }
        _rows.Children.Add(row);
    }
}
