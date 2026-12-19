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

    [Fact]
    public void Move_rightward_lands_at_the_target_slot()
    {
        // Drag "a" onto slot 2: it takes that slot and "c" shifts along.
        Assert.Equal(["b", "c", "a", "d"], StartPins.Move(["a", "b", "c", "d"], "a", 2));
    }

    [Fact]
    public void Move_onto_the_last_slot_reaches_the_end()
    {
        Assert.Equal(["b", "c", "d", "a"], StartPins.Move(["a", "b", "c", "d"], "a", 3));
    }

    [Fact]
    public void Move_leftward_inserts_at_the_target_slot()
    {
        Assert.Equal(["a", "d", "b", "c"], StartPins.Move(["a", "b", "c", "d"], "d", 1));
    }

    [Fact]
    public void Move_is_case_insensitive_and_clamps_out_of_range()
    {
        Assert.Equal(["b", "c", "a"], StartPins.Move(["a", "b", "c"], "A", 99));
    }

    [Fact]
    public void Move_unknown_id_or_same_slot_is_unchanged()
    {
        Assert.Equal(["a", "b", "c"], StartPins.Move(["a", "b", "c"], "zzz", 0));
        Assert.Equal(["a", "b", "c"], StartPins.Move(["a", "b", "c"], "b", 1));
    }
}
