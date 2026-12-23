using System.Globalization;
using System.Text.RegularExpressions;

namespace NotWin.Core.Viewer;

public sealed record Subtitle(TimeSpan From, TimeSpan To, string Text);

/// <summary>.srt and .vtt files.</summary>
public static partial class Subtitles
{
    [GeneratedRegex(@"(?:(\d+):)?(\d{1,2}):(\d{2})[,.](\d{1,3})\s*-->\s*(?:(\d+):)?(\d{1,2}):(\d{2})[,.](\d{1,3})", RegexOptions.CultureInvariant)]
    private static partial Regex Times();

    [GeneratedRegex(@"<[^>]{0,60}>|\{\\[^}]{0,60}\}")]
    private static partial Regex Marks();

    public static IReadOnlyList<Subtitle> Read(string text)
    {
        var all = new List<Subtitle>();
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (Times().Match(lines[i]) is not { Success: true } m) continue;
            var words = new List<string>();
            while (++i < lines.Length && lines[i].Trim().Length > 0) words.Add(Marks().Replace(lines[i], "").Trim());
            if (words.Count > 0) all.Add(new(Time(m, 1), Time(m, 5), string.Join('\n', words)));
        }
        return [.. all.OrderBy(s => s.From)];
    }

    public static string At(IReadOnlyList<Subtitle> all, TimeSpan now) => string.Join('\n', all.Where(s => s.From <= now && now < s.To).Select(s => s.Text));

    private static TimeSpan Time(Match m, int g)
    {
        int N(int i) => int.TryParse(m.Groups[i].Value, CultureInfo.InvariantCulture, out var v) ? Math.Min(v, 9999) : 0;
        return new TimeSpan(0, N(g), N(g + 1), N(g + 2), int.Parse(m.Groups[g + 3].Value.PadRight(3, '0'), CultureInfo.InvariantCulture));
    }
}

/// <summary>What the viewer opens, and how it says a time.</summary>
public static class ViewerFiles
{
    public static IReadOnlyList<string> Photos { get; } = [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp", ".heic", ".heif", ".avif", ".tif", ".tiff", ".ico", ".jfif"];
    public static IReadOnlyList<string> Videos { get; } = [".mp4", ".m4v", ".mov", ".mkv", ".webm", ".avi", ".wmv", ".mpg", ".mpeg", ".3gp", ".ts"];
    public static bool IsPhoto(string path) => Photos.Contains(Path.GetExtension(path).ToLowerInvariant());
    public static bool IsVideo(string path) => Videos.Contains(Path.GetExtension(path).ToLowerInvariant());

    public static string Clock(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
}
