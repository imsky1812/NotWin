using NotWin.Core;

namespace NotWin.Core.Tests;

public sealed class NotesFormatTests
{
    [Fact]
    public void Null_or_whitespace_gives_no_items()
    {
        Assert.Empty(NotesFormat.Parse(null));
        Assert.Empty(NotesFormat.Parse(""));
        Assert.Empty(NotesFormat.Parse("   \n  "));
    }

    [Fact]
    public void Legacy_plaintext_migrates_each_nonempty_line_to_an_open_item()
    {
        var items = NotesFormat.Parse("milk\r\neggs\n\nbread");
        Assert.Equal(3, items.Count);
        Assert.Equal(new[] { "milk", "eggs", "bread" }, items.Select(i => i.Text));
        Assert.All(items, i => Assert.False(i.Done));
        Assert.All(items, i => Assert.False(string.IsNullOrWhiteSpace(i.Id)));
        Assert.Equal(3, items.Select(i => i.Id).Distinct().Count()); // ids are unique
    }

    [Fact]
    public void Legacy_single_line_becomes_one_item()
    {
        var items = NotesFormat.Parse("milk, eggs");
        Assert.Single(items);
        Assert.Equal("milk, eggs", items[0].Text);
        Assert.False(items[0].Done);
    }

    [Fact]
    public void Json_round_trips_text_done_and_id()
    {
        IReadOnlyList<NoteItem> items = new[]
        {
            new NoteItem("a1", "ship release", false),
            new NoteItem("b2", "add widget", true),
        };
        var back = NotesFormat.Parse(NotesFormat.Serialize(items));
        Assert.Equal(items, back);
    }

    [Fact]
    public void Serialize_empty_list_parses_back_to_empty()
    {
        Assert.Empty(NotesFormat.Parse(NotesFormat.Serialize(Array.Empty<NoteItem>())));
    }

    [Fact]
    public void Json_missing_id_gets_one_assigned()
    {
        var items = NotesFormat.Parse("""[{"text":"no id here","done":true}]""");
        Assert.Single(items);
        Assert.Equal("no id here", items[0].Text);
        Assert.True(items[0].Done);
        Assert.False(string.IsNullOrWhiteSpace(items[0].Id));
    }
}
