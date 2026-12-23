using System.Windows;
using System.Windows.Media;

namespace NotWin.Launcher;

/// <summary>The day as a line of 48 dots, one for each half hour: lit so far, the present one in the accent colour.</summary>
internal sealed class DayDots : FrameworkElement
{
    public const int Count = 48;
    private const double Dot = 4;

    private static DependencyProperty Ink(string name) => DependencyProperty.Register(name, typeof(Brush), typeof(DayDots), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty Past = Ink("Past"), Now = Ink("Now"), Ahead = Ink("Ahead");
    private int _at = -1;

    public DayDots()
    {
        Height = Dot;
        SetResourceReference(Past, "Shell.Dim");
        SetResourceReference(Now, "Shell.Accent");
        SetResourceReference(Ahead, "Shell.Tile");
    }

    /// <summary>How much of the day is over, 0 to 1.</summary>
    public double Part
    {
        set
        {
            var at = Math.Clamp((int)(value * Count), 0, Count - 1);
            if (at == _at) return;
            _at = at;
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        var step = (ActualWidth - Dot) / (Count - 1);
        for (var i = 0; i < Count; i++)
            dc.DrawEllipse((Brush)GetValue(i < _at ? Past : i == _at ? Now : Ahead), null, new(Dot / 2 + i * step, Dot / 2), Dot / 2, Dot / 2);
    }
}
