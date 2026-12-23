using System.Globalization;

namespace NotWin.Core.Launcher;

/// <summary>How what is typed shows in a name: the rest of it after the caret, and the letters that matched.</summary>
public static class Typing
{
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    /// <summary>What is still missing of <paramref name="name"/>; empty when it does not begin with what was typed.</summary>
    public static string Rest(string query, string name) =>
        query.Length > 0 && query.Length < name.Length && !char.IsWhiteSpace(query[0]) && name.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? name[query.Length..] : "";

    /// <summary>Where the typed words stand in the name: at the start of a word if they do, else anywhere. Length 0: nowhere.</summary>
    public static (int Start, int Length) Match(string query, string name)
    {
        var q = query.Trim();
        if (q.Length == 0) return (0, 0);
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        (int, int) first = (0, 0);
        for (var from = 0; from < name.Length;)
        {
            var at = compare.IndexOf(name.AsSpan(from), q, Loose, out var length);
            if (at < 0 || length == 0) break;
            at += from;
            if (at == 0 || !char.IsLetterOrDigit(name[at - 1])) return (at, length);
            if (first.Item2 == 0) first = (at, length);
            from = at + 1;
        }
        return first;
    }
}

/// <summary>What Search lists.</summary>
public enum SearchScope { All, Apps, Settings, Files }

public static class SearchScopes
{
    public static bool Has(this SearchScope scope, LaunchKind kind) => scope switch
    {
        SearchScope.Apps => kind == LaunchKind.App,
        SearchScope.Settings => kind is LaunchKind.Setting or LaunchKind.Command,
        SearchScope.Files => kind is LaunchKind.File or LaunchKind.Folder,
        _ => true,
    };
}
