using NotWin.Core.Launcher;

namespace NotWin.Core.Tests.Launcher;

public class SmartSearchTests
{
    private static LaunchKind? Find(string path) => path switch { @"C:\Users" or @"C:\" => LaunchKind.Folder, @"D:\a b\x.txt" => LaunchKind.File, _ => null };

    [Theory]
    [InlineData("github.com", "https://github.com", "github.com")]
    [InlineData(" news.bbc.co.uk/world?x=1 ", "https://news.bbc.co.uk/world?x=1", "news.bbc.co.uk/world?x=1")]
    [InlineData("http://my-box.lan:8080/a", "http://my-box.lan:8080/a", "my-box.lan:8080/a")]
    public void Address_IsOpenedAsTyped(string typed, string target, string name)
    {
        var i = TypedPlace.For(typed, Find)!;
        Assert.Equal((LaunchKind.Address, target, name), (i.Kind, i.Target, i.Name));
    }

    [Theory]
    [InlineData("notes.txt")] [InlineData("read.me.md")] [InlineData("run.sh")] [InlineData("3.5")] [InlineData("12.com x")] [InlineData("-a.com")]
    [InlineData("javascript:alert(1)")] [InlineData("file:///C:/x")] [InlineData("ms-settings:display")] [InlineData(@"\\server\share")] [InlineData(@"C:\nothing")] [InlineData(@"C:\a|b")] [InlineData("")] [InlineData(null)]
    public void OrdinaryWords_AreNoPlace(string? typed) => Assert.Null(TypedPlace.For(typed, Find));

    [Theory]
    [InlineData(@"C:\Users\", @"C:\Users", LaunchKind.Folder)] [InlineData("c:/", @"c:\", null)] [InlineData(@"C:\", @"C:\", LaunchKind.Folder)] [InlineData("\"D:\\a b\\x.txt\"", @"D:\a b\x.txt", LaunchKind.File)]
    public void Path_IsFound(string typed, string target, LaunchKind? kind)
    {
        var i = TypedPlace.For(typed, Find);
        Assert.Equal(kind, i?.Kind);
        if (kind is not null) Assert.Equal(target, i!.Target);
    }

    [Theory]
    [InlineData("spo", "Spotify", "tify")] [InlineData("Spotify", "Spotify", "")] [InlineData("tify", "Spotify", "")] [InlineData("", "Spotify", "")] [InlineData(" s", " sx", "")]
    public void Rest_OnlyFromTheBeginning(string typed, string name, string rest) => Assert.Equal(rest, Typing.Rest(typed, name));

    [Theory]
    [InlineData("spot", "Store Spot", 6, 4)] [InlineData("cafe", "Le Café", 3, 4)] [InlineData("an", "Banana and", 7, 2)] [InlineData("otif", "Spotify", 2, 4)] [InlineData("vsc", "Visual Studio Code", 0, 0)] [InlineData(" ", "x", 0, 0)]
    public void Match_PrefersTheStartOfAWord(string typed, string name, int start, int length) => Assert.Equal((start, length), Typing.Match(typed, name));

    [Fact]
    public void Commands_ComeAfterApps_UnlessTypedInFull()
    {
        var app = new LaunchItem("a", "Clock", LaunchKind.App, "a", []);
        var all = Commands.All.Append(app).ToList();
        Assert.Equal(["Clock", "Lock"], SearchRanker.Rank("loc", all, new Dictionary<string, LaunchUsage>()).Select(i => i.Name));
        Assert.Equal(["Lock", "Clock"], SearchRanker.Rank("lock", all, new Dictionary<string, LaunchUsage>()).Select(i => i.Name));
        Assert.Equal(["Switch dark and light"], SearchRanker.Rank("dark mode", all, new Dictionary<string, LaunchUsage>()).Select(i => i.Name));
        Assert.Equal(["restart", "shutdown"], Commands.All.Where(c => Commands.Asks(c.Target)).Select(c => c.Target));
        Assert.True(SearchScope.Settings.Has(LaunchKind.Command) && SearchScope.Files.Has(LaunchKind.Folder) && !SearchScope.Apps.Has(LaunchKind.Address));
    }
}
