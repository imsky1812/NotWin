namespace NotWin.Core.Files;

public enum FileView { List, Gallery }

public enum TileShape { Heading, Folder, Row, Photo, Card }

/// <param name="Index">The entry it shows; -1 for a heading.</param>
public readonly record struct FileTile(TileShape Shape, int Index, string Text, double X, double Y, double W, double H)
{
    public double Bottom => Y + H;
    public double Right => X + W;
}

public enum Step { Left, Right, Up, Down }

/// <summary>
/// Where every heading, folder, row and photo of a folder sits (mockup 2026-12-23). The window draws only the tiles in
/// view and asks here for clicks, the rubber band and the arrow keys.
/// </summary>
public sealed class FileLayout
{
    public const double RowHeight = 48, HeadingHeight = 32, FolderGap = 18, FolderMin = 142, FolderText = 52, PhotoGap = 8, PhotoRow = 232, CardWidth = 136, CardHeight = 156;

    /// <summary>More folders than this are rows in the list: a screen of big cards would push the files away.</summary>
    public const int FolderCards = 12;

    public IReadOnlyList<FileTile> Tiles { get; }
    public double Height { get; }

    private readonly double[] _maxBottom; // the lowest edge up to each tile, so a search by height can stop early

    private FileLayout(List<FileTile> tiles, double height)
    {
        Tiles = tiles;
        Height = height;
        _maxBottom = new double[tiles.Count];
        var low = 0.0;
        for (var i = 0; i < tiles.Count; i++) _maxBottom[i] = low = Math.Max(low, tiles[i].Bottom);
    }

    /// <param name="entries">Sorted, folders first.</param>
    /// <param name="aspect">Width over height of a photo; anything not known yet is 1.5.</param>
    public static FileLayout Build(IReadOnlyList<FileEntry> entries, FileView view, bool byDate, double width, DateTime now, Func<FileEntry, double>? aspect = null)
    {
        width = Math.Max(width, 200);
        var tiles = new List<FileTile>(entries.Count + 8);
        double y = 0;
        var folders = 0;
        while (folders < entries.Count && entries[folders].IsFolder) folders++;
        var first = 0;
        if (folders > 0 && (view == FileView.Gallery || folders <= FolderCards))
        {
            var cols = Math.Max(2, (int)((width + FolderGap) / (FolderMin + FolderGap)));
            var w = (width - FolderGap * (cols - 1)) / cols;
            var h = w * 108 / 150 + FolderText;
            for (var i = 0; i < folders; i++) tiles.Add(new(TileShape.Folder, i, "", i % cols * (w + FolderGap), y + i / cols * (h + 14), w, h));
            y += ((folders - 1) / cols + 1) * (h + 14);
            first = folders;
        }
        if (view == FileView.List)
        {
            string? group = null;
            for (var i = first; i < entries.Count; i++)
            {
                if (byDate && !entries[i].IsFolder && FileOrder.Group(entries[i].Modified, now) is var g && g != group)
                {
                    tiles.Add(new(TileShape.Heading, -1, group = g, 0, y, width, HeadingHeight));
                    y += HeadingHeight;
                }
                tiles.Add(new(TileShape.Row, i, "", 0, y, width, RowHeight));
                y += RowHeight;
            }
            return new(tiles, y);
        }

        var photos = Enumerable.Range(first, entries.Count - first).Where(i => entries[i].IsPhoto || entries[i].IsVideo).ToList();
        var others = Enumerable.Range(first, entries.Count - first).Where(i => !entries[i].IsPhoto && !entries[i].IsVideo).ToList();
        for (var at = 0; at < photos.Count;)
        {
            // Fill a row to the width, then shrink it to fit. The last one keeps the normal height.
            double sum = 0;
            var end = at;
            while (end < photos.Count && sum * PhotoRow + PhotoGap * Math.Max(0, end - at - 1) < width)
                sum += Math.Clamp(aspect?.Invoke(entries[photos[end++]]) ?? 1.5, 0.5, 3);
            var h = (width - PhotoGap * (end - at - 1)) / sum;
            if (h > PhotoRow) h = PhotoRow;
            double x = 0;
            for (; at < end; at++)
            {
                var w = Math.Clamp(aspect?.Invoke(entries[photos[at]]) ?? 1.5, 0.5, 3) * h;
                tiles.Add(new(TileShape.Photo, photos[at], "", x, y, w, h));
                x += w + PhotoGap;
            }
            y += h + PhotoGap;
        }
        if (others.Count > 0)
        {
            if (photos.Count > 0)
            {
                tiles.Add(new(TileShape.Heading, -1, "Other files", 0, y + 6, width, HeadingHeight));
                y += HeadingHeight + 12;
            }
            var cols = Math.Max(1, (int)((width + PhotoGap) / (CardWidth + PhotoGap)));
            var w = (width - PhotoGap * (cols - 1)) / cols;
            for (var i = 0; i < others.Count; i++)
                tiles.Add(new(TileShape.Card, others[i], "", i % cols * (w + PhotoGap), y + i / cols * (CardHeight + PhotoGap), w, CardHeight));
            y += ((others.Count - 1) / cols + 1) * (CardHeight + PhotoGap);
        }
        return new(tiles, y);
    }

    /// <summary>The tiles touching this part of the page, top to bottom.</summary>
    public IEnumerable<FileTile> In(double left, double top, double right, double bottom)
    {
        var at = Array.BinarySearch(_maxBottom, top);
        if (at < 0) at = ~at;
        while (at > 0 && _maxBottom[at - 1] >= top) at--;
        for (; at < Tiles.Count && Tiles[at].Y <= bottom; at++)
            if (Tiles[at] is var t && t.Bottom >= top && t.X <= right && t.Right >= left) yield return t;
    }

    public FileTile? At(double x, double y)
    {
        foreach (var t in In(x, y, x, y)) if (t.Index >= 0) return t;
        return null;
    }

    public FileTile? Of(int index)
    {
        foreach (var t in Tiles) if (t.Index == index) return t;
        return null;
    }

    /// <summary>The entry an arrow key goes to from <paramref name="index"/>.</summary>
    public int Move(int index, Step step)
    {
        if (Of(index) is not { } from) return Tiles.FirstOrDefault(t => t.Index >= 0) is { W: > 0 } first ? first.Index : -1;
        var order = Tiles.Where(t => t.Index >= 0).ToList();
        if (step is Step.Left or Step.Right)
        {
            var next = order.FindIndex(t => t.Index == index) + (step == Step.Right ? 1 : -1);
            return next < 0 || next >= order.Count ? index : order[next].Index;
        }
        double cx = from.X + from.W / 2;
        var down = step == Step.Down;
        var beyond = order.Where(t => down ? t.Y >= from.Bottom - 0.5 : t.Bottom <= from.Y + 0.5).ToList();
        if (beyond.Count == 0) return index;
        var row = down ? beyond.Min(t => t.Y) : beyond.Max(t => t.Y);
        return beyond.Where(t => Math.Abs(t.Y - row) < 0.5).MinBy(t => cx >= t.X && cx <= t.Right ? 0 : Math.Min(Math.Abs(t.X - cx), Math.Abs(t.Right - cx))).Index;
    }
}

/// <summary>Which entries are selected, with Explorer's click, Ctrl and Shift rules. Kept by path, so a refresh keeps it.</summary>
public sealed class FileSelection
{
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);

    public int Count => _paths.Count;
    public string? Anchor { get; private set; }

    /// <summary>The entry the keyboard is on.</summary>
    public string? Focus { get; private set; }

    public bool Has(string path) => _paths.Contains(path);

    public void Clear() { _paths.Clear(); Anchor = Focus = null; }

    public void Click(IReadOnlyList<FileEntry> all, int index, bool ctrl, bool shift)
    {
        var path = all[index].Path;
        if (shift && Anchor is not null && IndexOf(all, Anchor) is >= 0 and var from)
        {
            if (!ctrl) _paths.Clear();
            for (var i = Math.Min(from, index); i <= Math.Max(from, index); i++) _paths.Add(all[i].Path);
            Focus = path;
            return;
        }
        if (ctrl) { if (!_paths.Remove(path)) _paths.Add(path); }
        else { _paths.Clear(); _paths.Add(path); }
        Anchor = Focus = path;
    }

    public void Set(IEnumerable<string> paths)
    {
        _paths.Clear();
        foreach (var p in paths) { _paths.Add(p); Anchor ??= p; Focus = p; }
        if (Anchor is null || !_paths.Contains(Anchor)) Anchor = Focus;
    }

    /// <summary>Drops what is no longer there.</summary>
    public void Keep(IReadOnlyList<FileEntry> all)
    {
        _paths.IntersectWith(all.Select(e => e.Path));
        if (Focus is not null && IndexOf(all, Focus) < 0) Focus = null;
        if (Anchor is not null && IndexOf(all, Anchor) < 0) Anchor = null;
    }

    public List<FileEntry> Of(IReadOnlyList<FileEntry> all) => [.. all.Where(e => _paths.Contains(e.Path))];

    public static int IndexOf(IReadOnlyList<FileEntry> all, string path)
    {
        for (var i = 0; i < all.Count; i++) if (string.Equals(all[i].Path, path, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
}
