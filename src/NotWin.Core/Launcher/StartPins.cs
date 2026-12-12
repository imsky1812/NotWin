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
