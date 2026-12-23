namespace NotWin.Core.Panel;

/// <summary>Which round switches the quick settings show, and in what order.</summary>
public static class QuickSwitches
{
    public static IReadOnlyList<string> All { get; } = ["dark", "nightlight", "awake", "mic", "notifs", "saver", "camera"];
    private static readonly string[] Usual = ["dark", "nightlight", "awake", "mic", "notifs"];

    /// <summary>The saved choice without unknown or repeated ones; nothing saved, or nothing left of it: the usual five.</summary>
    public static IReadOnlyList<string> Shown(IReadOnlyList<string>? saved)
    {
        var kept = (saved ?? []).Where(All.Contains).Distinct().ToList();
        return kept.Count > 0 ? kept : Usual;
    }

    /// <summary>Adds it at the end or takes it away; the last one stays.</summary>
    public static IReadOnlyList<string> Flip(IReadOnlyList<string>? saved, string id)
    {
        var now = Shown(saved);
        if (!now.Contains(id)) return All.Contains(id) ? [.. now, id] : now;
        return now.Count == 1 ? now : [.. now.Where(x => x != id)];
    }
}

/// <summary>Windows turns its energy saver on by itself below a charge the user set; the switch moves that charge.</summary>
public static class SaverRule
{
    public const int Always = 100;

    /// <summary>What to go back to when it is switched off: the user's own charge, or a little below the battery's when that alone would keep it on.</summary>
    public static int Off(int usual, int battery) => battery > usual ? usual : Math.Max(0, battery - 5);
}
