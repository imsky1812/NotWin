namespace NotWin.Core.Clips;

public enum ClipKind { Text, Image, Link, File, Colour }

/// <summary>How a copy is shown.</summary>
public static class ClipFace
{
    /// <summary>The colour when the whole text is one ("#D71921", "#fff"); null otherwise.</summary>
    public static (byte R, byte G, byte B)? Color(string? text)
    {
        var t = text?.Trim() ?? "";
        if (t.Length is not (4 or 7) || t[0] != '#' || !t.Skip(1).All(char.IsAsciiHexDigit)) return null;
        var hex = t.Length == 7 ? t[1..] : string.Concat(t.Skip(1).Select(c => new string(c, 2)));
        var v = Convert.FromHexString(hex);
        return (v[0], v[1], v[2]);
    }

    /// <summary>The address when the whole text is a link to a site; null otherwise.</summary>
    public static Uri? Link(string? text)
    {
        var t = text?.Trim() ?? "";
        if (t.Length is 0 or > 2000 || t.Any(char.IsWhiteSpace)) return null;
        if (t.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) t = "https://" + t;
        return Uri.TryCreate(t, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && u.Host.Contains('.') ? u : null;
    }

    public static ClipKind Kind(ClipItem i) => i.IsImage ? ClipKind.Image : i.Files is not null ? ClipKind.File
        : Color(i.Text) is not null ? ClipKind.Colour : Link(i.Text) is not null ? ClipKind.Link : ClipKind.Text;

    /// <summary>Looks like code or a command: shown in the fixed-width letters.</summary>
    public static bool IsCode(string text) => text.Length < 2000 && (text.Contains(" --") || text.Contains("();") || text.Contains("=>") || text.Contains("</") || text.Contains(" = ") && text.Contains(';') || text.StartsWith("git ") || text.StartsWith("npm ") || text.StartsWith('{'));

    /// <summary>"just now", "9 min", "1 h", "3 d".</summary>
    public static string Age(DateTime? at, DateTime now)
    {
        if (at is not { } t) return "";
        var s = now - t;
        return s.TotalSeconds < 60 ? "just now" : s.TotalMinutes < 60 ? $"{(int)s.TotalMinutes} min" : s.TotalHours < 24 ? $"{(int)s.TotalHours} h" : $"{(int)s.TotalDays} d";
    }

    /// <summary>What a search finds: text, addresses, file names, an image by its size.</summary>
    public static bool Matches(ClipItem i, string query)
    {
        var q = query.Trim();
        return q.Length == 0 || (i.Files is { } f ? string.Join('\n', f.Select(System.IO.Path.GetFileName)) : i.IsImage ? $"image picture {i.Width} x {i.Height}" : i.Text ?? "").Contains(q, StringComparison.CurrentCultureIgnoreCase);
    }

    /// <summary>The order the panel shows: the six newest, then what is pinned, then the rest.</summary>
    public static IReadOnlyList<ClipItem> Ordered(IEnumerable<ClipItem> items)
    {
        var all = items.ToList();
        var loose = all.Where(i => !i.Pinned).ToList();
        return [.. loose.Take(6), .. all.Where(i => i.Pinned), .. loose.Skip(6)];
    }

    /// <summary>The text on one line, runs of blanks and line breaks as single spaces; at most 300 characters.</summary>
    public static string OneLine(string? text)
    {
        var t = text ?? "";
        if (t.Length > 1200) t = t[..1200];
        t = string.Join(' ', t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return t.Length > 300 ? t[..300] : t;
    }
}
