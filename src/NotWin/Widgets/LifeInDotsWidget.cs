using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using NotWin.Core.Widgets;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// "Life in Dots" (Nothing Playground widget, user 2026-12-13): four rows — YEAR, MONTH, DAY, HOUR — each a label, a
/// percentage and a row of dots that fills as the period elapses. The leading lit dot is red (the "now" edge). Pure maths
/// (<see cref="LifeInDots"/>) feeds the dots; redraws once a minute. 4×2 is a wide grid, 2×2 a compact one.
/// </summary>
public sealed class LifeInDotsWidget : IDesktopWidget
{
    private readonly Func<DateTime> _now;
    private readonly MinuteTicker _minute;
    private Border? _host;
    private WidgetSize _size;
    private bool _paused;

    public LifeInDotsWidget(Func<DateTime> now)
    {
        _now = now;
        _minute = new MinuteTicker(Fill);
    }

    public WidgetKind Kind => WidgetKind.Life;

    public FrameworkElement Build(WidgetSize size)
    {
        _size = size;
        _host = new Border { VerticalAlignment = VerticalAlignment.Center };
        Fill();
        if (!_paused) _minute.Start();
        return _host;
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        if (paused) { _minute.Stop(); return; }
        Fill();
        _minute.Start();
    }

    private void Fill()
    {
        if (_host is null) return;
        try
        {
            var (year, month, day, hour) = LifeInDots.Fractions(_now());
            var wide = _size.W >= 4;
            var count = wide ? 28 : 14;
            var dot = wide ? 6.5 : 6.0;
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(Row("YEAR", year, count, dot, first: true));
            stack.Children.Add(Row("MONTH", month, count, dot));
            stack.Children.Add(Row("DAY", day, count, dot));
            stack.Children.Add(Row("HOUR", hour, count, dot));
            _host.Child = stack;
        }
        catch (Exception e) { Log.Error("life-in-dots draw failed", e); }
    }

    private static FrameworkElement Row(string label, double frac, int count, double dot, bool first = false)
    {
        var lit = LifeInDots.Lit(frac, count);
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
        var pct = new TextBlock
        {
            Text = $"{(int)Math.Round(frac * 100, MidpointRounding.AwayFromZero)}%",
            FontFamily = TileChrome.Mono, FontSize = 11, FontWeight = FontWeights.Medium, Foreground = WidgetTheme.Soft,
        };
        DockPanel.SetDock(pct, System.Windows.Controls.Dock.Right);
        header.Children.Add(pct);
        header.Children.Add(new TextBlock
        {
            Text = label, FontFamily = TileChrome.Mono, FontSize = 11, FontWeight = FontWeights.Medium, Foreground = WidgetTheme.Dim,
        });

        var dots = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < count; i++)
            dots.Children.Add(new Ellipse
            {
                Width = dot, Height = dot, Margin = new Thickness(0, 0, dot * 0.52, 0),
                Fill = i < lit ? (i == lit - 1 ? TileChrome.Red : WidgetTheme.Text) : WidgetTheme.Unlit,
            });

        return new StackPanel
        {
            Margin = new Thickness(0, first ? 0 : 14, 0, 0),
            Children = { header, dots },
        };
    }

    public void Dispose() => _minute.Dispose();
}
