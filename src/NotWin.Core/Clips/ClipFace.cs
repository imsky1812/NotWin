namespace NotWin.Core.Clips;

/// <summary>How the notch shows a copied text.</summary>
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

    /// <summary>The text on one line, runs of blanks and line breaks as single spaces; at most 300 characters.</summary>
    public static string OneLine(string? text)
    {
        var t = text ?? "";
        if (t.Length > 1200) t = t[..1200];
        t = string.Join(' ', t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return t.Length > 300 ? t[..300] : t;
    }
}
