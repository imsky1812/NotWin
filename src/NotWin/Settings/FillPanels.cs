using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NotWin.Settings;

/// <summary>
/// The settings cards in two columns that end on the same line (user 2026-12-23: no free space). What is left after the best split
/// is shared out between the cards of the shorter column. A card that grows a little keeps its place; only a large change, such as
/// signing in to the calendar, deals them again.
/// </summary>
internal sealed class CardColumns : System.Windows.Controls.Panel
{
    /// <summary>How much worse than the best split the columns may become before the cards are dealt again.</summary>
    private const double Patience = 120;
    private IReadOnlyList<int> _in = [];

    public double ColumnWidth { get; init; }
    public double Gap { get; init; }

    protected override Size MeasureOverride(Size available)
    {
        var heights = new double[InternalChildren.Count];
        for (var i = 0; i < heights.Length; i++)
        {
            InternalChildren[i].Measure(new Size(ColumnWidth, double.PositiveInfinity));
            heights[i] = InternalChildren[i].DesiredSize.Height + Gap;
        }
        var best = SettingsLayout.Balance(heights);
        if (_in.Count != heights.Length || SettingsLayout.Uneven(heights, _in) > SettingsLayout.Uneven(heights, best) + Patience)
        {
            _in = best;
            for (var i = 0; i < heights.Length; i++) // Tab goes down the left column, then down the right one
            {
                KeyboardNavigation.SetTabNavigation(InternalChildren[i], KeyboardNavigationMode.Local);
                KeyboardNavigation.SetTabIndex(InternalChildren[i], _in[i] * 1000 + i);
            }
        }
        return new Size(2 * ColumnWidth + Gap, Math.Max(0, Math.Max(Total(0), Total(1)) - Gap));
    }

    private double Total(int column) => Enumerable.Range(0, _in.Count).Where(i => _in[i] == column).Sum(i => InternalChildren[i].DesiredSize.Height + Gap);

    protected override Size ArrangeOverride(Size final)
    {
        for (var column = 0; column < 2; column++)
        {
            var count = _in.Count(c => c == column);
            var share = count == 0 ? 0 : Math.Max(0, final.Height + Gap - Total(column)) / count;
            var y = 0.0;
            for (var i = 0; i < _in.Count; i++)
            {
                if (_in[i] != column) continue;
                var height = InternalChildren[i].DesiredSize.Height + share;
                InternalChildren[i].Arrange(new Rect(column * (ColumnWidth + Gap), y, ColumnWidth, height));
                y += height + Gap;
            }
        }
        return final;
    }
}

/// <summary>Buttons side by side that fill the width together; those that do not fit go on a next line, which is filled too.</summary>
internal sealed class FilledRow : System.Windows.Controls.Panel
{
    public double Gap { get; init; } = 8;
    /// <summary>The children keep their size and the room goes between them (the accent dots).</summary>
    public bool Spread { get; init; }

    private List<List<UIElement>> Lines(double width)
    {
        var lines = new List<List<UIElement>>();
        var used = 0.0;
        foreach (UIElement e in InternalChildren)
        {
            if (e.Visibility == Visibility.Collapsed) continue;
            var w = e.DesiredSize.Width;
            if (lines.Count == 0 || used + Gap + w > width + 0.5) { lines.Add([]); used = w; }
            else used += Gap + w;
            lines[^1].Add(e);
        }
        return lines;
    }

    protected override Size MeasureOverride(Size available)
    {
        foreach (UIElement e in InternalChildren) e.Measure(new Size(available.Width, double.PositiveInfinity));
        var lines = Lines(available.Width);
        return new Size(lines.Count == 0 ? 0 : lines.Max(l => l.Sum(e => e.DesiredSize.Width) + Gap * (l.Count - 1)),
            lines.Sum(l => l.Max(e => e.DesiredSize.Height)) + Gap * Math.Max(0, lines.Count - 1));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var y = 0.0;
        foreach (var line in Lines(final.Width))
        {
            var height = line.Max(e => e.DesiredSize.Height);
            var room = Math.Max(0, final.Width - line.Sum(e => e.DesiredSize.Width) - Gap * (line.Count - 1));
            var wider = Spread ? 0 : room / line.Count;
            var apart = Spread && line.Count > 1 ? room / (line.Count - 1) : 0;
            var x = 0.0;
            foreach (var e in line)
            {
                e.Arrange(new Rect(x, y, e.DesiredSize.Width + wider, height));
                x += e.DesiredSize.Width + wider + Gap + apart;
            }
            y += height + Gap;
        }
        return final;
    }
}
