using NotWin.Core;

namespace NotWin.Notch.Dashboard;

/// <summary>
/// The Quick Notes checklist shared by the notch's Notes tile and the desktop Notes widget (2026-12-05): a change in
/// one place shows in the other. Every edit is one item (Add / SetText / Toggle / Remove) committed to the store at
/// once, keyed by <see cref="NoteItem.Id"/>, so an edit to one item never writes back a stale copy of the others (a
/// sync that changed a different item is preserved). <see cref="Changed"/> tells everyone but the sender (it passes
/// itself as <c>from</c>; a file change — e.g. a sync — passes null). The item text is never logged.
/// </summary>
public sealed class SharedNotes(NotesStore store)
{
    private List<NoteItem> _items = [.. store.Load()];

    public IReadOnlyList<NoteItem> Items => _items;

    /// <summary>Raised with whoever made the change (null: the file changed, e.g. a sync from another PC).</summary>
    public event Action<object?>? Changed;

    /// <summary>Appends a new open item and returns it; blank text is ignored (no empty rows) and returns null.</summary>
    public NoteItem? Add(string text, object? from)
    {
        text = text.Trim();
        if (text.Length == 0) return null;
        var item = new NoteItem(NotesFormat.NewId(), text, false);
        _items = [.. _items, item];
        Commit(from);
        return item;
    }

    /// <summary>Changes an item's text; blank text removes the item. Unknown id or no change does nothing.</summary>
    public void SetText(string id, string text, object? from)
    {
        var i = IndexOf(id);
        if (i < 0) return;
        text = text.Trim();
        if (text.Length == 0) { RemoveAt(i, from); return; }
        if (_items[i].Text == text) return;
        var next = new List<NoteItem>(_items);
        next[i] = _items[i] with { Text = text };
        _items = next;
        Commit(from);
    }

    /// <summary>Flips an item's done dot. Unknown id does nothing.</summary>
    public void Toggle(string id, object? from)
    {
        var i = IndexOf(id);
        if (i < 0) return;
        var next = new List<NoteItem>(_items);
        next[i] = _items[i] with { Done = !_items[i].Done };
        _items = next;
        Commit(from);
    }

    /// <summary>Removes an item. Unknown id does nothing.</summary>
    public void Remove(string id, object? from)
    {
        var i = IndexOf(id);
        if (i >= 0) RemoveAt(i, from);
    }

    /// <summary>Re-reads the file (after a sync pulled a newer copy).</summary>
    public void Reload()
    {
        _items = [.. store.Load()];
        Changed?.Invoke(null);
    }

    private void RemoveAt(int i, object? from)
    {
        var next = new List<NoteItem>(_items);
        next.RemoveAt(i);
        _items = next;
        Commit(from);
    }

    private int IndexOf(string id)
    {
        for (var k = 0; k < _items.Count; k++)
            if (_items[k].Id == id) return k;
        return -1;
    }

    private void Commit(object? from)
    {
        try { store.Save(_items); }
        catch (Exception e) { Log.Error($"saving notes failed (count={_items.Count})", e); }
        Changed?.Invoke(from);
    }
}
