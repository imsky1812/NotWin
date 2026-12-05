using System.IO;

namespace NotWin.Core.Widgets;

/// <summary>
/// The file and folder shortcuts in a Files widget (user 2026-12-05): each entry is a full filesystem path, opened as
/// the desktop would open it — a file in its default app, a folder in Explorer. Pure path bookkeeping; whether a path
/// still exists and what icon it has are the widget's job. Paths are never logged.
/// </summary>
public static class Shortcuts
{
    /// <summary>The stored paths, trimmed, with blanks dropped.</summary>
    public static IReadOnlyList<string> Parse(IReadOnlyList<string>? raw) =>
        raw is null ? [] : raw.Select(p => (p ?? "").Trim()).Where(p => p.Length > 0).ToList();

    /// <summary>Appends a path (trimmed) unless it is blank or already present (case-insensitive); returns a new list.</summary>
    public static IReadOnlyList<string> Add(IReadOnlyList<string>? paths, string path)
    {
        var list = Parse(paths).ToList();
        var p = (path ?? "").Trim();
        if (p.Length > 0 && !list.Any(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase))) list.Add(p);
        return list;
    }

    /// <summary>Removes a path (case-insensitive match); returns a new list.</summary>
    public static IReadOnlyList<string> Remove(IReadOnlyList<string>? paths, string path)
    {
        var p = (path ?? "").Trim();
        return Parse(paths).Where(x => !string.Equals(x, p, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>The label for a path: the file or folder name; a drive root shows as its letter (e.g. "C:").</summary>
    public static string DisplayName(string path)
    {
        var p = (path ?? "").Trim();
        if (p.Length == 0) return "";
        var trimmed = p.TrimEnd('\\', '/');
        var name = Path.GetFileName(trimmed);
        return name.Length > 0 ? name : trimmed; // a drive root ("C:\") has no file-name part
    }
}
