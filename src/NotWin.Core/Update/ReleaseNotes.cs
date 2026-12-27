namespace NotWin.Core.Update;

/// <summary>
/// Turns a GitHub release's Markdown <c>body</c> into short display lines for the update window (2026-12-04):
/// headings become plain text, <c>-</c>/<c>*</c> bullets become "• …", blank lines are dropped, and the trailing
/// "Download … below" installer boilerplate is removed. No Markdown dependency — the notes are short bullet lists.
/// </summary>
public static partial class ReleaseNotes
{
    public static IReadOnlyList<string> ToLines(string? body)
    {
        var lines = new List<string>();
        if (string.IsNullOrWhiteSpace(body)) return lines;
        foreach (var raw in body.Replace("\r\n", "\n").Split('\n'))
        {
            var line = Link().Replace(raw.Trim(), "$1").Replace("**", "");
            if (line.Length == 0) continue;
            if (line.StartsWith("Download", StringComparison.Ordinal)) continue; // installer boilerplate
            if (line.StartsWith("NotWin will offer this update", StringComparison.Ordinal)) continue;
            if (line.StartsWith('#') && line.Contains("Code signing", StringComparison.Ordinal)) break; // for the page on GitHub
            if (line.StartsWith('#')) { lines.Add(line.TrimStart('#').Trim()); continue; }
            if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
            {
                lines.Add("• " + line[2..].Trim());
                continue;
            }
            lines.Add(line);
        }
        return lines;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\[([^\]]+)\]\([^)]*\)")]
    private static partial System.Text.RegularExpressions.Regex Link();
}
