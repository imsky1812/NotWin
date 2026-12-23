namespace NotWin.Core.Snap;

/// <summary>A part of the screen, from 0 to 1.</summary>
public readonly record struct SnapZone(double X, double Y, double W, double H);

/// <summary>The arrangements the notch offers while a window is dragged.</summary>
public static class SnapLayouts
{
    private const double T = 1 / 3.0;

    private static readonly IReadOnlyList<IReadOnlyList<SnapZone>> Wide =
    [
        [new(0, 0, 1, 1)],
        [new(0, 0, .5, 1), new(.5, 0, .5, 1)],
        [new(0, 0, 2 * T, 1), new(2 * T, 0, T, 1)],
        [new(0, 0, .5, 1), new(.5, 0, .5, .5), new(.5, .5, .5, .5)],
        [new(0, 0, .5, .5), new(.5, 0, .5, .5), new(0, .5, .5, .5), new(.5, .5, .5, .5)],
        [new(0, 0, T, 1), new(T, 0, T, 1), new(2 * T, 0, T, 1)],
    ];

    /// <summary>On an upright screen the same ones lie on their side; a narrow screen has no thirds.</summary>
    public static IReadOnlyList<IReadOnlyList<SnapZone>> For(double width, double height) =>
        height > width ? [.. Wide.Select(l => (IReadOnlyList<SnapZone>)[.. l.Select(z => new SnapZone(z.Y, z.X, z.H, z.W))])]
        : width < 1200 ? [.. Wide.Take(5)] : Wide;

    /// <summary>Where the window goes: the same gap at the edges and between two windows.</summary>
    public static RectI Place(SnapZone z, RectI work, int gap)
    {
        double w = work.Right - work.Left - gap, h = work.Bottom - work.Top - gap;
        int X(double f) => work.Left + (int)Math.Round(w * f);
        int Y(double f) => work.Top + (int)Math.Round(h * f);
        return new(X(z.X) + gap, Y(z.Y) + gap, X(z.X + z.W), Y(z.Y + z.H));
    }
}

/// <summary>
/// When the picker comes and goes during a drag. Pixels of the screen; the caller gives the notch's middle and the
/// picker's place. It comes near the notch, and stays while the pointer is on it or close by.
/// </summary>
public sealed class SnapReach(double unit)
{
    public const double Aside = 210, Down = 46, Leave = 70;
    public bool Open { get; private set; }

    public bool Moved(PointI p, int middle, int top, RectI picker)
    {
        if (!Open) Open = Math.Abs(p.X - middle) <= Aside * unit && p.Y >= top && p.Y <= top + Down * unit;
        else Open = p.X >= picker.Left - Leave * unit && p.X <= picker.Right + Leave * unit && p.Y >= top && p.Y <= picker.Bottom + Leave * unit;
        return Open;
    }

    public void End() => Open = false;
}
