using NotWin.Core.Launcher;

namespace NotWin.Core.Tests.Launcher;

public class StartPinsTests
{
    [Fact]
    public void Parse_trims_drops_blanks_and_dedupes_case_insensitively()
    {
        var pins = StartPins.Parse(["  Spotify  ", "", "  ", "spotify", "C:\\a.exe"]);
        Assert.Equal(["Spotify", "C:\\a.exe"], pins);
    }

    [Fact]
    public void Parse_null_is_empty()
    {
        Assert.Empty(StartPins.Parse(null));
    }

    [Fact]
    public void Add_appends_when_absent()
    {
        var pins = StartPins.Add(["Spotify"], "Outlook");
        Assert.Equal(["Spotify", "Outlook"], pins);
    }

    [Fact]
    public void Add_ignores_blank()
    {
        Assert.Equal(["Spotify"], StartPins.Add(["Spotify"], "   "));
    }

    [Fact]
    public void Add_is_case_insensitive_no_duplicate()
    {
        Assert.Equal(["Spotify"], StartPins.Add(["Spotify"], "spotify"));
    }

    [Fact]
    public void Remove_is_case_insensitive()
    {
        Assert.Equal(["Outlook"], StartPins.Remove(["Spotify", "Outlook"], "SPOTIFY"));
    }

    [Fact]
    public void Contains_matches_case_insensitively_and_rejects_blank()
    {
        Assert.True(StartPins.Contains(["Spotify"], "spotify"));
        Assert.False(StartPins.Contains(["Spotify"], "Outlook"));
        Assert.False(StartPins.Contains(["Spotify"], "  "));
    }

    [Fact]
    public void Order_is_preserved()
    {
        var pins = StartPins.Add(StartPins.Add(["a"], "b"), "c");
        Assert.Equal(["a", "b", "c"], pins);
    }
}
