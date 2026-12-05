using System.Text;
using NotWin.Core;

namespace NotWin.Core.Tests;

public sealed class NotesStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nsshell-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var store = new NotesStore(_dir);
        IReadOnlyList<NoteItem> items = new[]
        {
            new NoteItem("a1", "Buy milk ✓", false),
            new NoteItem("b2", "Call Ana — 10:00", true),
            new NoteItem("c3", "ünïcode", false),
        };
        store.Save(items);
        Assert.Equal(items, store.Load());

        IReadOnlyList<NoteItem> second = new[] { new NoteItem("d4", "second", false) };
        store.Save(second);
        Assert.Equal(second, store.Load());
        Assert.Single(Directory.GetFiles(_dir)); // no temp files left behind
    }

    [Fact]
    public void Load_Missing_Empty() => Assert.Empty(new NotesStore(_dir).Load());

    [Fact]
    public void Load_LegacyPlainText_Migrates_Each_Line_To_An_Open_Item()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "notes.txt"), "milk\r\neggs\n\nbread", new UTF8Encoding(false));

        var items = new NotesStore(_dir).Load();

        Assert.Equal(new[] { "milk", "eggs", "bread" }, items.Select(i => i.Text));
        Assert.All(items, i => Assert.False(i.Done));
        Assert.All(items, i => Assert.False(string.IsNullOrWhiteSpace(i.Id)));
    }

    [Fact]
    public void Save_Empty_List_Then_Load_Is_Empty()
    {
        var store = new NotesStore(_dir);
        store.Save(Array.Empty<NoteItem>());
        Assert.Empty(store.Load());
    }
}
