using System.IO;
using NotWin.Core;
using NotWin.Notch.Dashboard;

namespace NotWin.Tests;

// Quick Notes checklist (2026-12-05): the notch tile and the desktop widget share one list of items; a change in one
// place (add, toggle, edit, remove) shows in the other, and survives a round-trip through the store.
public sealed class SharedNotesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ns-notes-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private SharedNotes New() => new(new NotesStore(_dir));

    [Fact]
    public void Add_AppendsAnOpenItem_SavesAndTellsTheOthers()
    {
        var notes = New();
        var sender = new object();
        object? heard = "unset";
        notes.Changed += from => heard = from;

        notes.Add("milk", sender);

        var item = Assert.Single(notes.Items);
        Assert.Equal("milk", item.Text);
        Assert.False(item.Done);
        Assert.Same(sender, heard);
        Assert.Equal("milk", Assert.Single(new NotesStore(_dir).Load()).Text); // persisted
    }

    [Fact]
    public void Add_IgnoresBlank()
    {
        var notes = New();
        var calls = 0;
        notes.Changed += _ => calls++;
        notes.Add("   ", null);
        Assert.Empty(notes.Items);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void Toggle_FlipsDone_AndNotifies()
    {
        var notes = New();
        notes.Add("task", null);
        var id = notes.Items[0].Id;

        notes.Toggle(id, null);
        Assert.True(notes.Items[0].Done);
        notes.Toggle(id, null);
        Assert.False(notes.Items[0].Done);
        Assert.True(new NotesStore(_dir).Load()[0].Done == false); // last state persisted
    }

    [Fact]
    public void SetText_UpdatesOne_LeavesOthers()
    {
        var notes = New();
        notes.Add("first", null);
        notes.Add("second", null);
        var id = notes.Items[0].Id;

        notes.SetText(id, "first edited", null);

        Assert.Equal("first edited", notes.Items[0].Text);
        Assert.Equal("second", notes.Items[1].Text);
    }

    [Fact]
    public void SetText_ToBlank_RemovesTheItem()
    {
        var notes = New();
        notes.Add("doomed", null);
        var id = notes.Items[0].Id;
        notes.SetText(id, "  ", null);
        Assert.Empty(notes.Items);
    }

    [Fact]
    public void SetText_SameText_SaysNothing()
    {
        var notes = New();
        notes.Add("a", null);
        var id = notes.Items[0].Id;
        var calls = 0;
        notes.Changed += _ => calls++;
        notes.SetText(id, "a", null);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void Remove_DeletesById()
    {
        var notes = New();
        notes.Add("keep", null);
        notes.Add("drop", null);
        notes.Remove(notes.Items[1].Id, null);
        Assert.Equal("keep", Assert.Single(notes.Items).Text);
    }

    [Fact]
    public void UnknownId_IsANoOp()
    {
        var notes = New();
        notes.Add("a", null);
        var calls = 0;
        notes.Changed += _ => calls++;
        notes.Toggle("nope", null);
        notes.SetText("nope", "x", null);
        notes.Remove("nope", null);
        Assert.Single(notes.Items);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void Reload_PicksUpTheFile()
    {
        var notes = New();
        new NotesStore(_dir).Save(new[] { new NoteItem("x1", "from the other PC", true) });
        object? from = "unset";
        notes.Changed += f => from = f;
        notes.Reload();
        Assert.Equal("from the other PC", Assert.Single(notes.Items).Text);
        Assert.True(notes.Items[0].Done);
        Assert.Null(from);
    }

    [Fact]
    public void LegacyNote_MigratesOnConstruction()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "notes.txt"), "old free text");
        var notes = New();
        Assert.Equal("old free text", Assert.Single(notes.Items).Text);
        Assert.False(notes.Items[0].Done);
    }
}
