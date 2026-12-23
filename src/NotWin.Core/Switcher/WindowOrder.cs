namespace NotWin.Core.Switcher;

/// <summary>Which window was used last, for Alt+Tab. Windows not seen in front yet keep the order they lie in.</summary>
public sealed class WindowOrder
{
    private readonly List<nint> _used = [];

    public void Used(nint window)
    {
        if (window == 0) return;
        _used.Remove(window);
        _used.Insert(0, window);
        if (_used.Count > 200) _used.RemoveAt(200);
    }

    public IReadOnlyList<T> Sort<T>(IReadOnlyList<T> windows, Func<T, nint> handle)
    {
        var at = new Dictionary<nint, int>();
        for (var i = 0; i < _used.Count; i++) at[_used[i]] = i;
        return [.. windows.Select((w, i) => (w, Rank: at.TryGetValue(handle(w), out var r) ? r : 1000 + i)).OrderBy(x => x.Rank).Select(x => x.w)];
    }

    /// <summary>The picked place after a step; it goes round.</summary>
    public static int Step(int at, int by, int count) => count == 0 ? -1 : ((at + by) % count + count) % count;

    /// <summary>The largest size of this shape that fits; never larger than the window itself.</summary>
    public static (double W, double H) Fit(double w, double h, double roomW, double roomH)
    {
        if (w <= 0 || h <= 0) return (roomW, roomH);
        var k = Math.Min(Math.Min(roomW / w, roomH / h), 1);
        return (w * k, h * k);
    }
}
