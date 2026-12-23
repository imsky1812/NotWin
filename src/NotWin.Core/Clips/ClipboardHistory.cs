namespace NotWin.Core.Clips;

/// <summary>
/// One clipboard history entry: text, or an image kept as a PNG named by <see cref="ImageId"/> (a content hash) with
/// its pixel size. Images were added at the user's request (2026-11-19: screenshots taken by hand should show).
/// </summary>
public sealed record ClipItem(string? Text, string? ImageId, int Width = 0, int Height = 0)
{
    public bool IsImage => ImageId is not null;

    /// <summary>Copied files, by path.</summary>
    public IReadOnlyList<string>? Files { get; init; }

    /// <summary>The same text with its looks, as the copying app gave it.</summary>
    public string? Html { get; init; }
    public string? Rtf { get; init; }

    /// <summary>Stays through the caps, "clear" and a restart of the PC.</summary>
    public bool Pinned { get; init; }
    public DateTime? At { get; init; }

    public static ClipItem OfFiles(IReadOnlyList<string> files) => new(null, null) { Files = files };

    /// <summary>The same copy, whatever its looks, pin or time.</summary>
    public bool Same(ClipItem o) => IsImage || o.IsImage ? ImageId == o.ImageId
        : Files is not null || o.Files is not null ? Files is not null && o.Files is not null && Files.SequenceEqual(o.Files, StringComparer.OrdinalIgnoreCase) : Text == o.Text;

    public static ClipItem OfText(string text) => new(text, null);

    public static ClipItem OfImage(string id, int width, int height) => new(null, id, width, height);
}

/// <summary>
/// The notch's clipboard history (spec §6.4, §7 + images): newest first, a repeat moves to the top, capped at 50
/// entries and 20 images. Blank text and text over 10,000 characters are not kept. Image entries that leave the
/// history are reported through <see cref="TakeDropped"/> so the app can delete their files.
/// </summary>
public sealed class ClipboardHistory(int cap = 50, int imageCap = 20)
{
    public const int MaxLength = 10_000, MaxLooks = 200_000, MaxFiles = 1000;
    private readonly List<ClipItem> _items = [];
    private readonly List<ClipItem> _dropped = [];

    public int Cap => cap;
    public Func<DateTime> Now { get; init; } = () => DateTime.UtcNow;
    public IReadOnlyList<ClipItem> Items => _items;

    /// <summary>Adds text at the top; false when it is ignored (blank or too long).</summary>
    public bool Add(string text) => Add(ClipItem.OfText(text));

    public bool Add(ClipItem item)
    {
        if (item.Files is { } files)
        {
            if (files.Count is 0 or > MaxFiles) return false;
        }
        else if (string.IsNullOrWhiteSpace(item.Text) || item.Text.Length > MaxLength) return false;
        if (item.Html?.Length > MaxLooks) item = item with { Html = null };
        if (item.Rtf?.Length > MaxLooks) item = item with { Rtf = null };
        Put(item);
        return true;
    }

    /// <summary>Adds an image (already saved as <paramref name="id"/>.png) at the top; a repeat moves up.</summary>
    public bool AddImage(string id, int width, int height)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        Put(ClipItem.OfImage(id, width, height));
        return true;
    }

    private void Put(ClipItem item)
    {
        var pinned = item.Pinned || _items.Any(i => i.Pinned && i.Same(item));
        _items.RemoveAll(i => i.Same(item));
        _items.Insert(0, item with { Pinned = pinned, At = item.At ?? Now() });
        while (_items.Count(i => i.IsImage && !i.Pinned) > imageCap) Drop(_items.FindLastIndex(i => i.IsImage && !i.Pinned));
        while (_items.Count(i => !i.Pinned) > cap) Drop(_items.FindLastIndex(i => !i.Pinned));
    }

    public void Remove(int index)
    {
        if (index >= 0 && index < _items.Count) Drop(index);
    }

    public void Pin(ClipItem item, bool on)
    {
        var at = _items.FindIndex(i => i.Same(item));
        if (at >= 0) _items[at] = _items[at] with { Pinned = on };
    }

    public void Remove(ClipItem item) => Remove(_items.FindIndex(i => i.Same(item)));

    /// <summary>All but what is pinned.</summary>
    public void Clear()
    {
        for (var i = _items.Count - 1; i >= 0; i--)
            if (!_items[i].Pinned) Drop(i);
    }

    /// <summary>Image entries removed since the last call (their files can go).</summary>
    public IReadOnlyList<ClipItem> TakeDropped()
    {
        var d = _dropped.ToList();
        _dropped.Clear();
        return d;
    }

    private void Drop(int index)
    {
        if (_items[index].IsImage) _dropped.Add(_items[index]);
        _items.RemoveAt(index);
    }

    /// <summary>From a saved list (newest first); blanks and repeats dropped, caps applied.</summary>
    public static ClipboardHistory From(IEnumerable<ClipItem>? saved, int cap = 50, int imageCap = 20)
    {
        var h = new ClipboardHistory(cap, imageCap);
        if (saved is null) return h;
        foreach (var item in saved.Reverse())
        {
            if (item.IsImage) { if (!string.IsNullOrWhiteSpace(item.ImageId)) h.Put(item); }
            else h.Add(item);
        }
        h._dropped.Clear(); // loading never deletes files
        return h;
    }
}

/// <summary>Which clipboard contents may be recorded.</summary>
public static class ClipboardRules
{
    /// <summary>
    /// False when the copy is marked private: password managers and other apps set
    /// "ExcludeClipboardContentFromMonitorProcessing" or "Clipboard Viewer Ignore", or "CanIncludeInClipboardHistory" = 0
    /// (the same markers Windows' own clipboard history honours).
    /// </summary>
    public static bool ShouldRecord(IReadOnlyCollection<string> formatNames, uint? canIncludeInHistory)
    {
        foreach (var f in formatNames)
            if (string.Equals(f, "ExcludeClipboardContentFromMonitorProcessing", StringComparison.OrdinalIgnoreCase)
                || string.Equals(f, "Clipboard Viewer Ignore", StringComparison.OrdinalIgnoreCase))
                return false;
        return canIncludeInHistory != 0;
    }
}
