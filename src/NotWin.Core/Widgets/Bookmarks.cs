namespace NotWin.Core.Widgets;

/// <summary>A saved URL shortcut: a display name and the http(s) URL it opens.</summary>
public sealed record Bookmark(string Name, string Url);

/// <summary>
/// The bookmarks of a URL folder (user 2026-12-05): a Chrome-like folder of web shortcuts. Each is stored in
/// <see cref="WidgetConfig.Links"/> as one <c>"name\turl"</c> string — a tab never occurs in a URL and is stripped from
/// names, so the saved layout stays plain. URLs are normalized (a bare <c>example.com</c> becomes <c>https://…</c>) and
/// only http/https with a dotted host are kept; anything else is dropped. Removal matches the exact stored string, so
/// duplicate shortcuts to the same site are allowed and removed individually.
/// </summary>
public static class Bookmarks
{
    private const char Sep = '\t';

    /// <summary>Parses one stored entry; false when it is blank or not a valid web URL.</summary>
    public static bool TryParse(string? raw, out Bookmark bookmark)
    {
        bookmark = new Bookmark("", "");
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var i = raw.IndexOf(Sep);
        var name = i < 0 ? "" : raw[..i].Trim();
        var urlPart = i < 0 ? raw.Trim() : raw[(i + 1)..].Trim();
        if (Normalize(urlPart) is not { } url) return false;
        bookmark = new Bookmark(name.Length == 0 ? Host(url) : name, url);
        return true;
    }

    /// <summary>The valid bookmarks in the stored list, in order (malformed entries skipped).</summary>
    public static IReadOnlyList<Bookmark> Parse(IReadOnlyList<string>? links)
    {
        if (links is null) return [];
        var list = new List<Bookmark>();
        foreach (var raw in links)
            if (TryParse(raw, out var b)) list.Add(b);
        return list;
    }

    /// <summary>Appends a bookmark, returning the new stored list, or the list unchanged when the URL is not valid.</summary>
    public static IReadOnlyList<string> Add(IReadOnlyList<string>? links, string? name, string? url)
    {
        if (Normalize(url) is not { } normalized) return links ?? [];
        var clean = (name ?? "").Replace(Sep, ' ').Trim();
        return [.. links ?? [], $"{clean}{Sep}{normalized}"];
    }

    /// <summary>Removes the first stored entry equal to <paramref name="raw"/>.</summary>
    public static IReadOnlyList<string> Remove(IReadOnlyList<string>? links, string raw)
    {
        var l = links?.ToList() ?? [];
        var i = l.IndexOf(raw);
        if (i >= 0) l.RemoveAt(i);
        return l;
    }

    /// <summary>The stored form of a bookmark, so the widget can tag a tile for exact removal.</summary>
    public static string Format(string? name, string url) => $"{(name ?? "").Replace(Sep, ' ').Trim()}{Sep}{url}";

    /// <summary>Adds https:// when no scheme is given; null for anything that cannot be an http(s) URL with a dotted host.</summary>
    public static string? Normalize(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var s = url.Trim();
        if (!s.Contains("://", StringComparison.Ordinal)) s = "https://" + s;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var u)) return null;
        if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return null;
        if (string.IsNullOrEmpty(u.Host) || !u.Host.Contains('.')) return null;
        return u.ToString();
    }

    /// <summary>The host without a leading <c>www.</c> — the default name and the favicon lookup key.</summary>
    public static string Host(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || string.IsNullOrEmpty(u.Host)) return url;
        return u.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.Host[4..] : u.Host;
    }
}
