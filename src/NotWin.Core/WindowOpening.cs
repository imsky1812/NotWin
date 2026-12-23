namespace NotWin.Core;

/// <summary>Where a program's window opens. All in units; <c>Left</c> and <c>Top</c> count from the work area's corner.</summary>
public static class WindowOpening
{
    public const double Notch = 50, Dock = 82; // what the notch and the dock take at the top and the bottom, with a little air

    /// <summary>In the middle, clear of the notch and the dock while the window can be that small. A size the user chose is kept as it is.</summary>
    public static (double Left, double Top, double Width, double Height) At((double Width, double Height) work, (double Width, double Height) least, (double Width, double Height) start, (double Width, double Height)? last)
    {
        var chosen = last is { } l && l != start;
        var (w, h) = chosen ? last!.Value : start;
        var free = work.Height - Notch - Dock;
        if (!chosen) h = Math.Min(h, Math.Max(free, least.Height));
        (w, h) = (Math.Min(work.Width, Math.Max(least.Width, w)), Math.Min(work.Height, Math.Max(least.Height, h)));
        return ((work.Width - w) / 2, h <= free ? Notch + (free - h) / 2 : (work.Height - h) / 2, w, h);
    }
}
