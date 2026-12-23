using System.Globalization;

namespace NotWin.Core.Calc;

/// <summary>A typed function of x, for the graphs: "sin(x)", "y = x^2 - 3".</summary>
public sealed class Curve
{
    private readonly string _text;
    private readonly double _turn;

    private Curve(string text, double turn) => (_text, _turn) = (text, turn);

    /// <summary>Null: it cannot be read.</summary>
    public static Curve? Read(string typed, double turn)
    {
        var t = typed.Trim().ToLowerInvariant().Replace(" ", "");
        foreach (var head in new[] { "y=", "f(x)=" }) if (t.StartsWith(head, StringComparison.Ordinal)) t = t[head.Length..];
        if (t.Length is 0 or > 200) return null;
        var c = new Curve(t, turn);
        // Nowhere a number at these is not a proof of nonsense (ln of a low one), but wrong words are wrong everywhere.
        return Sum.Reads(t, turn) ? c : null;
    }

    /// <summary>Not a number: it has no value there.</summary>
    public double At(double x)
    {
        if (!double.IsFinite(x) || Math.Abs(x) > 1e15) return double.NaN;
        return Sum.With(_text, _turn, (decimal)x);
    }

    /// <summary>The points of the line, broken where it has no value or jumps to the other end (1/x, tan).</summary>
    public List<List<(double X, double Y)>> Line(double left, double right, int steps, double height)
    {
        var parts = new List<List<(double, double)>>();
        List<(double X, double Y)>? now = null;
        for (var i = 0; i <= steps; i++)
        {
            var x = left + (right - left) * i / steps;
            var y = At(x);
            if (!double.IsFinite(y)) { now = null; continue; }
            if (now is { Count: > 0 } && now[^1] is var b && Math.Sign(b.Y) != Math.Sign(y) && Math.Abs(b.Y - y) > height && !Passes(b.X, b.Y, x, y)) now = null;
            if (now is null) parts.Add(now = []);
            now.Add((x, y));
        }
        return parts;
    }

    // Halving the way: a steep line gets nearer to nought, a jump only grows.
    private bool Passes(double a, double ya, double b, double yb)
    {
        var least = Math.Min(Math.Abs(ya), Math.Abs(yb));
        for (var i = 0; i < 12; i++)
        {
            var (m, ym) = ((a + b) / 2, At((a + b) / 2));
            if (!double.IsFinite(ym)) return false;
            if (Math.Sign(ym) == Math.Sign(ya)) (a, ya) = (m, ym); else (b, yb) = (m, ym);
        }
        return Math.Min(Math.Abs(ya), Math.Abs(yb)) < Math.Max(least, 1e-9);
    }

    /// <summary>1, 2 or 5 times a power of ten, so that about <paramref name="lines"/> of them fit.</summary>
    public static double Step(double span, int lines)
    {
        var rough = span / Math.Max(1, lines);
        var ten = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        return (rough / ten) switch { <= 1 => 1, <= 2 => 2, <= 5 => 5, _ => 10 } * ten;
    }

    public static string Says(double v, double step)
    {
        if (Math.Abs(v) < step / 1000) return "0";
        return Math.Abs(v) is >= 1e6 or < 1e-4 ? v.ToString("0.##E+0", CultureInfo.InvariantCulture) : Math.Round(v, Math.Clamp(1 - (int)Math.Floor(Math.Log10(step)), 0, 10)).ToString("0.##########", CultureInfo.InvariantCulture);
    }
}
