using System.Globalization;

namespace NotWin.Core.Tools;

/// <summary>Helpers for the notch's region tools (Grab text, Color, Snip).</summary>
public static class ToolMath
{
    private const int MinSize = 4;

    /// <summary>The rectangle dragged from <paramref name="a"/> to <paramref name="b"/> (any direction), clamped to
    /// <paramref name="bounds"/>; null when smaller than 4×4 px (a click, not a drag).</summary>
    public static RectI? Normalize(PointI a, PointI b, RectI bounds)
    {
        var l = Math.Clamp(Math.Min(a.X, b.X), bounds.Left, bounds.Right);
        var r = Math.Clamp(Math.Max(a.X, b.X), bounds.Left, bounds.Right);
        var t = Math.Clamp(Math.Min(a.Y, b.Y), bounds.Top, bounds.Bottom);
        var btm = Math.Clamp(Math.Max(a.Y, b.Y), bounds.Top, bounds.Bottom);
        return r - l < MinSize || btm - t < MinSize ? null : new RectI(l, t, r, btm);
    }

    public static string Hex(byte r, byte g, byte b) => $"#{r:X2}{g:X2}{b:X2}";

    public static string SnipFileName(DateTime local) =>
        "NotWin " + local.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture) + ".png";

    public static string JoinOcrLines(IEnumerable<string> lines) =>
        string.Join("\n", lines.Select(l => l.Trim()).Where(l => l.Length > 0));

    public static int WordCount(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
}

[Flags]
public enum Grip { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8, Inside = 16 }

/// <summary>Taking hold of a chosen region: which edge is under the pointer, and the region after a pull.</summary>
public static class RegionGrip
{
    public static Grip At(RectI r, PointI p, int reach)
    {
        if (p.X < r.Left - reach || p.X > r.Right + reach || p.Y < r.Top - reach || p.Y > r.Bottom + reach) return Grip.None;
        var g = Grip.None;
        if (Math.Abs(p.X - r.Left) <= reach) g |= Grip.Left; else if (Math.Abs(p.X - r.Right) <= reach) g |= Grip.Right;
        if (Math.Abs(p.Y - r.Top) <= reach) g |= Grip.Top; else if (Math.Abs(p.Y - r.Bottom) <= reach) g |= Grip.Bottom;
        return g == Grip.None ? Grip.Inside : g;
    }

    /// <summary>Moved, or an edge pulled (past the other edge it turns over); always inside <paramref name="all"/> and at least 4 px.</summary>
    public static RectI Pull(RectI r, Grip g, int dx, int dy, RectI all)
    {
        if (g == Grip.Inside)
        {
            dx = Math.Clamp(dx, all.Left - r.Left, all.Right - r.Right);
            dy = Math.Clamp(dy, all.Top - r.Top, all.Bottom - r.Bottom);
            return new(r.Left + dx, r.Top + dy, r.Right + dx, r.Bottom + dy);
        }
        var a = new PointI(r.Left + (g.HasFlag(Grip.Left) ? dx : 0), r.Top + (g.HasFlag(Grip.Top) ? dy : 0));
        var b = new PointI(r.Right + (g.HasFlag(Grip.Right) ? dx : 0), r.Bottom + (g.HasFlag(Grip.Bottom) ? dy : 0));
        return ToolMath.Normalize(a, b, all) ?? r;
    }
}
