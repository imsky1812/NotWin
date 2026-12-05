using NotWin.Core.Widgets;

namespace NotWin.Core.Tests.Widgets;

/// <summary>The URL-folder bookmark model (user 2026-12-05): storing, parsing, normalizing and removing web shortcuts.</summary>
public sealed class BookmarksTests
{
    [Fact]
    public void Normalize_AddsHttpsAndValidatesHost()
    {
        Assert.Equal("https://example.com/", Bookmarks.Normalize("example.com"));
        Assert.Equal("https://example.com/", Bookmarks.Normalize("https://example.com/"));
        Assert.Equal("http://example.com/", Bookmarks.Normalize("http://example.com"));
        Assert.Null(Bookmarks.Normalize(""));
        Assert.Null(Bookmarks.Normalize("   "));
        Assert.Null(Bookmarks.Normalize("not a url"));     // space, no dotted host
        Assert.Null(Bookmarks.Normalize("ftp://example.com")); // not http(s)
        Assert.Null(Bookmarks.Normalize("localhost"));     // no dot in host
    }

    [Fact]
    public void Host_DropsWww()
    {
        Assert.Equal("example.com", Bookmarks.Host("https://www.example.com/path"));
        Assert.Equal("news.example.com", Bookmarks.Host("https://news.example.com/"));
    }

    [Fact]
    public void Add_StoresNameAndNormalizedUrl()
    {
        var links = Bookmarks.Add(null, "Example", "example.com");
        Assert.Single(links);
        Assert.True(Bookmarks.TryParse(links[0], out var b));
        Assert.Equal("Example", b.Name);
        Assert.Equal("https://example.com/", b.Url);
    }

    [Fact]
    public void Add_IgnoresInvalidUrl()
    {
        var before = Bookmarks.Add(null, "x", "example.com");
        Assert.Equal(before, Bookmarks.Add(before, "bad", "not a url")); // unchanged
    }

    [Fact]
    public void Parse_EmptyNameDefaultsToHost_AndSkipsBad()
    {
        var links = new List<string> { "\thttps://github.com/", "My Site\thttps://example.com/", "   ", "junk" };
        var parsed = Bookmarks.Parse(links);
        Assert.Equal(2, parsed.Count);
        Assert.Equal("github.com", parsed[0].Name); // empty name -> host
        Assert.Equal("My Site", parsed[1].Name);
    }

    [Fact]
    public void Remove_DropsExactEntryOnly()
    {
        var links = Bookmarks.Add(Bookmarks.Add(null, "A", "a.com"), "B", "b.com");
        var raw = links[0];
        var after = Bookmarks.Remove(links, raw);
        Assert.Single(after);
        Assert.True(Bookmarks.TryParse(after[0], out var b));
        Assert.Equal("B", b.Name);
    }

    [Fact]
    public void Add_StripsTabsFromName()
    {
        var links = Bookmarks.Add(null, "a\tb", "example.com");
        Assert.True(Bookmarks.TryParse(links[0], out var b));
        Assert.Equal("a b", b.Name);
    }
}
