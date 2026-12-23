using System.Text.RegularExpressions;

namespace NotWin.Core.Launcher;

/// <summary>A web address or a place on this PC typed out in full: it is opened as it stands. Nothing is looked up on the web.</summary>
public static partial class TypedPlace
{
    // Only endings that are not also common file types: "notes.md" and "run.sh" are files.
    private const string Endings = "com|org|net|io|dev|app|in|co|uk|edu|gov|ai|me|tv|info|xyz|gg|de|fr|eu|us|ca|au|jp|tech|site|online|store|blog|news|so|to|be|nl|ch|it|es";

    [GeneratedRegex(@"^(?:(https?)://)?((?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,24})(:\d{1,5})?([/?#]\S*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Address();

    [GeneratedRegex(@"\.(?:" + Endings + ")$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Known();

    /// <param name="find">What stands at a full path: a file, a folder, or null.</param>
    public static LaunchItem? For(string? query, Func<string, LaunchKind?> find)
    {
        var q = query?.Trim() ?? "";
        if (q.Length < 3) return null;
        if (Address().Match(q) is { Success: true } m && (m.Groups[1].Success || Known().IsMatch(m.Groups[2].Value)))
        {
            var url = m.Groups[1].Success ? q : "https://" + q;
            return new("go:" + url, m.Groups[1].Success ? q[(m.Groups[1].Length + 3)..] : q, LaunchKind.Address, url, []);
        }
        var path = Environment.ExpandEnvironmentVariables(q.Trim('"')).Replace('/', '\\');
        // Only a drive of this PC: a server that is off would hold up the typing.
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' || path.IndexOfAny(['<', '>', '|', '?', '*', '"']) >= 0) return null;
        if (path.Length > 3) path = path.TrimEnd('\\');
        if (find(path) is not { } kind) return null;
        return new(path, Path.GetFileName(path) is { Length: > 0 } name ? name : path, kind, path, []);
    }
}
