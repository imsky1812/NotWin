using System.Globalization;

namespace NotWin.Core.Files;

/// <summary>One file or folder as the file explorer shows it. Names and paths are never logged.</summary>
/// <param name="CloudOnly">Its content is not on this PC: reading it would download it.</param>
/// <param name="From">The Recycle Bin: the folder it was deleted from.</param>
public sealed record FileEntry(
    string Path, string Name, bool IsFolder, long Size, DateTime Modified, DateTime Created,
    bool Hidden = false, bool CloudOnly = false, string? From = null)
{
    private static readonly HashSet<string> PhotoTypes = new(StringComparer.OrdinalIgnoreCase)
        { "JPG", "JPEG", "PNG", "BMP", "GIF", "WEBP", "TIF", "TIFF", "HEIC", "AVIF", "JFIF" };
    private static readonly HashSet<string> VideoTypes = new(StringComparer.OrdinalIgnoreCase) { "MP4", "MOV", "MKV", "AVI", "WMV", "WEBM", "M4V" };
    private static readonly HashSet<string> SoundTypes = new(StringComparer.OrdinalIgnoreCase) { "MP3", "WAV", "FLAC", "M4A", "AAC", "OGG", "WMA" };
    private static readonly HashSet<string> TextTypes = new(StringComparer.OrdinalIgnoreCase)
        { "TXT", "MD", "LOG", "JSON", "XML", "YML", "YAML", "INI", "CFG", "CSV", "CS", "XAML", "JS", "TS", "PY", "HTML", "CSS", "PS1", "BAT", "CMD", "SH", "SQL", "C", "CPP", "H", "RS", "GO", "JAVA", "TOML" };

    /// <summary>The ending without its dot, upper case; "" for folders and names without one.</summary>
    public string Type => IsFolder ? "" : System.IO.Path.GetExtension(Name).TrimStart('.').ToUpperInvariant();

    /// <summary>On a phone: reading it means fetching it first.</summary>
    public bool OnPhone => Places.IsPhone(Path);

    /// <summary>Four letters at most, for the page icon.</summary>
    public string Tag => Type.Length is 0 or > 4 ? "FILE" : Type;

    /// <summary>The name as shown: its type has a column of its own. A name that is only an ending (.gitignore) stays whole.</summary>
    public string Title => IsFolder || Type.Length == 0 || System.IO.Path.GetFileNameWithoutExtension(Name).Length == 0
        ? Name : System.IO.Path.GetFileNameWithoutExtension(Name);

    public bool IsPhoto => !IsFolder && PhotoTypes.Contains(Type);
    public bool IsVideo => !IsFolder && VideoTypes.Contains(Type);
    public bool IsSound => !IsFolder && SoundTypes.Contains(Type);
    public bool IsText => !IsFolder && TextTypes.Contains(Type);
}

/// <summary>How dates and sizes read in the explorer.</summary>
public static class FileText
{
    public static string When(DateTime t, DateTime now)
    {
        var time = t.ToString("H:mm", CultureInfo.InvariantCulture);
        if (t.Date == now.Date) return "Today, " + time;
        if (t.Date == now.Date.AddDays(-1)) return "Yesterday, " + time;
        return Day(t, now);
    }

    public static string Day(DateTime t, DateTime now)
    {
        if (t.Year < 1980) return "";
        if (t.Date == now.Date) return "Today";
        if (t.Date == now.Date.AddDays(-1)) return "Yesterday";
        return t.ToString(t.Year == now.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);
    }

    public static string Size(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        double v = bytes;
        string[] units = ["B", "KB", "MB", "GB", "TB", "PB"];
        var u = 0;
        while (v >= 999.5 && u < units.Length - 1) { v /= 1024; u++; }
        return v.ToString(v < 9.95 ? "0.#" : v < 99.5 && u > 1 ? "0.#" : "0", CultureInfo.InvariantCulture) + " " + units[u];
    }

    public static string Items(int n) => n == 1 ? "1 item" : n.ToString("N0", CultureInfo.InvariantCulture) + " items";

    /// <summary>"12 s left", "3 min left"; "" while nothing can be said yet.</summary>
    public static string Left(double seconds) => !double.IsFinite(seconds) || seconds <= 0 ? ""
        : seconds < 60 ? $"{Math.Max(1, (int)Math.Round(seconds))} s left"
        : seconds < 3600 ? $"{(int)Math.Round(seconds / 60)} min left" : $"{(seconds / 3600).ToString("0.#", CultureInfo.InvariantCulture)} h left";
}
