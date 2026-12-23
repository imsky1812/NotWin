using System.Text;

namespace NotWin.Core.Texts;

/// <summary>How a text file is written: its letters and its line ends. Both are kept when it is saved again.</summary>
public sealed record TextForm(string Code, string LineEnd)
{
    public static TextForm New { get; } = new("UTF-8", "\r\n");
    public string Ends => LineEnd switch { "\n" => "Unix (LF)", "\r" => "Macintosh (CR)", _ => "Windows (CRLF)" };
    public static IReadOnlyList<string> Codes { get; } = ["UTF-8", "UTF-8 with BOM", "UTF-16 LE", "UTF-16 BE", "ANSI"];
}

public static class TextFile
{
    static TextFile() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static Encoding Ansi => Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.ANSICodePage is > 0 and not 65001 and var p ? p : 1252);

    private static Encoding Of(string code) => code switch
    {
        "UTF-8 with BOM" => new UTF8Encoding(true), "UTF-16 LE" => new UnicodeEncoding(false, true), "UTF-16 BE" => new UnicodeEncoding(true, true), "ANSI" => Ansi, _ => new UTF8Encoding(false),
    };

    /// <summary>The text with \r\n line ends, and how it was written.</summary>
    public static (string Text, TextForm Form) Read(byte[] b)
    {
        var (code, skip) = b switch
        {
            [0xEF, 0xBB, 0xBF, ..] => ("UTF-8 with BOM", 3), [0xFF, 0xFE, ..] => ("UTF-16 LE", 2), [0xFE, 0xFF, ..] => ("UTF-16 BE", 2), _ => ("UTF-8", 0),
        };
        string text;
        if (skip > 0) text = Of(code).GetString(b, skip, b.Length - skip);
        else
            try { text = new UTF8Encoding(false, true).GetString(b); }
            catch (DecoderFallbackException) { code = "ANSI"; text = Ansi.GetString(b); }
        var crlf = Count(text, "\r\n");
        var lf = text.Count(c => c == '\n') - crlf;
        var cr = text.Count(c => c == '\r') - crlf;
        var end = crlf + lf + cr == 0 || crlf >= lf && crlf >= cr ? "\r\n" : lf >= cr ? "\n" : "\r";
        return (Ends(text, "\r\n"), new(code, end));
    }

    public static byte[] Write(string text, TextForm form)
    {
        var e = Of(form.Code);
        return [.. e.GetPreamble(), .. e.GetBytes(Ends(text, form.LineEnd))];
    }

    /// <summary>True when every letter survives in this coding (ANSI has few).</summary>
    public static bool Fits(string text, TextForm form)
    {
        if (form.Code != "ANSI") return true;
        return Ansi.GetString(Ansi.GetBytes(text)) == text;
    }

    private static string Ends(string t, string end)
    {
        t = t.Replace("\r\n", "\n").Replace('\r', '\n');
        return end == "\n" ? t : t.Replace("\n", end);
    }

    private static int Count(string t, string what)
    {
        var n = 0;
        for (var i = t.IndexOf(what, StringComparison.Ordinal); i >= 0; i = t.IndexOf(what, i + what.Length, StringComparison.Ordinal)) n++;
        return n;
    }
}

public static class TextFacts
{
    public static int Words(string t)
    {
        var (n, inside) = (0, false);
        foreach (var c in t)
        {
            var letter = char.IsLetterOrDigit(c) || inside && c is '\'' or '’' or '-';
            if (letter && !inside) n++;
            inside = letter;
        }
        return n;
    }

    public static (int Line, int Column) At(string t, int caret)
    {
        var (line, start) = (1, 0);
        for (var i = 0; i < Math.Min(caret, t.Length); i++) if (t[i] == '\n') { line++; start = i + 1; }
        return (line, caret - start + 1);
    }

    /// <summary>The first line with something on it, for the tab of a note never saved.</summary>
    public static string Title(string t)
    {
        var line = t.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
        return line.Length > 40 ? line[..40].TrimEnd() + "…" : line;
    }

    /// <summary>Every place the words stand; none for an empty search.</summary>
    public static IReadOnlyList<int> Find(string t, string what, bool sameCase, bool wholeWord = false)
    {
        var all = new List<int>();
        if (what.Length == 0) return all;
        var how = sameCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        for (var i = t.IndexOf(what, how); i >= 0 && all.Count < 100_000; i = t.IndexOf(what, i + what.Length, how))
            if (!wholeWord || (i == 0 || !char.IsLetterOrDigit(t[i - 1])) && (i + what.Length >= t.Length || !char.IsLetterOrDigit(t[i + what.Length]))) all.Add(i);
        return all;
    }

    public static string Replace(string t, string what, string with, bool sameCase, bool wholeWord = false)
    {
        var s = new StringBuilder();
        var from = 0;
        foreach (var i in Find(t, what, sameCase, wholeWord)) { s.Append(t, from, i - from).Append(with); from = i + what.Length; }
        return s.Append(t, from, t.Length - from).ToString();
    }
}
