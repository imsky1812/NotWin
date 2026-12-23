namespace NotWin.Core;

/// <summary>
/// How a list follows the mouse wheel: each click adds a short way to go, and every frame covers part of what is left, so
/// it starts at once and comes softly to rest. Only the way left is kept, never a target: a list may move by itself.
/// </summary>
public sealed class Glide
{
    /// <summary>One click at Windows' usual three lines; WPF itself jumps 48.</summary>
    public const double PerLine = 12;
    public const double WpfPace = 16 / PerLine;
    private const double Settle = 0.095; // seconds to cover about two thirds of the way left

    public double Left { get; private set; }
    public bool Moving => Left != 0;
    private double _part; // of a pixel, kept for the next frame: the pace must not depend on the display's refresh rate

    public static double Way(int delta, int lines) => -delta / 120.0 * Math.Max(1, lines) * PerLine;

    public void Push(double way) => 
        (Left, _part) = Left * way < 0 ? (way, 0) : (Left + way, _part); // the other way: turn round at once

    public void Stop() => Left = _part = 0;

    /// <summary>How far to move in this frame, in whole screen pixels so that words stay sharp.</summary>
    /// <param name="up">How far the list can still go up; <paramref name="down"/> the same for down.</param>
    public double Step(double seconds, double up, double down, double pixelsPerUnit = 1)
    {
        Left = Math.Clamp(Left, -Math.Max(0, up), Math.Max(0, down));
        var whole = Math.Round(Left * pixelsPerUnit);
        if (whole == 0) { Left = _part = 0; return 0; }
        // What is truly left is Left without the part already covered.
        _part += (Left * pixelsPerUnit - _part) * (1 - Math.Exp(-Math.Clamp(seconds, 0, 0.05) / Settle));
        var px = Math.Abs(whole) == 1 && Math.Abs(_part) > 0.5 ? whole : Math.Truncate(_part);
        _part = Math.Abs(whole) == 1 && px != 0 ? 0 : _part - px;
        if (px == 0) return 0;
        var move = px / pixelsPerUnit;
        Left -= move;
        return move;
    }
}
