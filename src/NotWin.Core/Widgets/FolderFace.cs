using System.Globalization;

namespace NotWin.Core.Widgets;

/// <summary>
/// The app folder's face, "Peek + name" (user 2026-11-27, after Nothing OS folders): the apps inside as icons, the
/// folder's name and how many apps it holds.
/// </summary>
public static class FolderFace
{
    public const int MaxName = 24;

    /// <summary>
    /// Icons shown and the count behind a "+N" circle: a 1×1 folder has room for four circles (user 2026-12-22), a 2×2 for six; when
    /// there are more apps, the last circle becomes "+N".
    /// </summary>
    public static (int Shown, int More) Slots(int apps, bool big)
    {
        var room = big ? 6 : 4;
        return apps <= room ? (apps, 0) : (room - 1, apps - (room - 1));
    }

    /// <summary>
    /// Where each of <paramref name="chips"/> sits, in steps from the middle of the chip area (user 2026-12-22): rows of
    /// two (1×1) or three (2×2), every row and the whole block centred, so a folder with few apps is not lopsided.
    /// </summary>
    public static IReadOnlyList<(double X, double Y)> Places(int chips, bool big)
    {
        var across = big ? 3 : 2;
        var rows = (chips + across - 1) / across;
        return [.. Enumerable.Range(0, chips).Select(i =>
        {
            var (row, inRow) = (i / across, Math.Min(across, chips - i / across * across));
            return (i % across - (inRow - 1) / 2.0, row - (rows - 1) / 2.0);
        })];
    }

    public static string CountLabel(int apps) => apps switch
    {
        0 => "ADD APPS",
        1 => "1 APP",
        _ => apps.ToString(CultureInfo.InvariantCulture) + " APPS",
    };

    /// <summary>The name shown (upper case, at most <see cref="MaxName"/> characters); "FOLDER" until one is set.</summary>
    public static string Name(string? title)
    {
        var t = title?.Trim();
        if (string.IsNullOrEmpty(t)) return "FOLDER";
        t = t.ToUpperInvariant();
        return t.Length > MaxName ? t[..MaxName] : t;
    }
}
