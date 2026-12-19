namespace NotWin.Core.Launcher;

/// <summary>
/// The apps the user pinned to Start: an ordered list of <see cref="LaunchItem"/> ids (an AUMID or an exe path), with
/// no blanks and no case-insensitive duplicates, newest last. Pure — persistence lives in <see cref="StartPinsStore"/>
/// and resolving an id back to an app is <see cref="AppIndex"/>'s job. Mirrors the Files widget's path model.
/// </summary>
public static class StartPins
{
    /// <summary>Trims, drops blanks and removes case-insensitive duplicates, keeping the first of each and the order.</summary>
    public static IReadOnlyList<string> Parse(IReadOnlyList<string>? raw) =>
        raw is null ? [] : Dedupe(raw.Select(p => (p ?? "").Trim()).Where(p => p.Length > 0));

    /// <summary>Appends the id if it is non-blank and not already pinned (case-insensitive). Order is preserved.</summary>
    public static IReadOnlyList<string> Add(IReadOnlyList<string>? pins, string id)
    {
        var list = Parse(pins).ToList();
        var p = (id ?? "").Trim();
        if (p.Length > 0 && !list.Any(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase))) list.Add(p);
        return list;
    }

    /// <summary>Removes the id (case-insensitive); the rest keep their order.</summary>
    public static IReadOnlyList<string> Remove(IReadOnlyList<string>? pins, string id)
    {
        var p = (id ?? "").Trim();
        return Parse(pins).Where(x => !string.Equals(x, p, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>Moves a pinned id so it lands at <paramref name="targetIndex"/> (the destination slot, clamped into
    /// range), every other pin keeping its order. The id takes that slot and the pin that was there shifts along, so a
    /// drag onto the last slot reaches the end. Returns the list unchanged when the id is not pinned.</summary>
    public static IReadOnlyList<string> Move(IReadOnlyList<string>? pins, string id, int targetIndex)
    {
        var list = Parse(pins).ToList();
        var p = (id ?? "").Trim();
        var from = list.FindIndex(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase));
        if (from < 0) return list;
        var moved = list[from];
        list.RemoveAt(from);
        list.Insert(Math.Clamp(targetIndex, 0, list.Count), moved);
        return list;
    }

    /// <summary>True when the id (trimmed, non-blank) is currently pinned, ignoring case.</summary>
    public static bool Contains(IReadOnlyList<string>? pins, string id)
    {
        var p = (id ?? "").Trim();
        return p.Length > 0 && Parse(pins).Any(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase));
    }

    private static IReadOnlyList<string> Dedupe(IEnumerable<string> items)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        foreach (var it in items)
            if (seen.Add(it)) list.Add(it);
        return list;
    }
}
