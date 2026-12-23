using System.Text.Json;

namespace NotWin.Core.Files;

public sealed record FolderLook(FileView View, FileSort Sort, bool Descending);

/// <summary>What the explorer remembers (<c>files.json</c>): pinned folders, each folder's view, the last file opened.</summary>
public sealed record FilesState
{
    public IReadOnlyList<string> Pinned { get; init; } = [];
    public IReadOnlyDictionary<string, FolderLook> Looks { get; init; } = new Dictionary<string, FolderLook>();
    public bool Preview { get; init; } = true;
    public bool ShowHidden { get; init; }
    public bool FullNames { get; init; }
    public string? LastFile { get; init; }
    public DateTime LastOpened { get; init; }
    public double Width { get; init; } = 1300;
    public double Height { get; init; } = 820;

    private const int MaxLooks = 300;

    public FilesState WithLook(string folder, FolderLook look)
    {
        var looks = Looks.Where(p => !Places.Same(p.Key, folder)).TakeLast(MaxLooks - 1).ToDictionary(p => p.Key, p => p.Value);
        looks[folder] = look;
        return this with { Looks = looks };
    }

    /// <summary>How to show a folder nobody has set up: photos as a gallery, Downloads newest first, others by name.</summary>
    public FolderLook LookOf(string folder, IReadOnlyList<FileEntry> entries, string? downloads)
    {
        foreach (var (k, v) in Looks) if (Places.Same(k, folder)) return v;
        var files = entries.Count(e => !e.IsFolder);
        if (files >= 4 && entries.Count(e => e.IsPhoto) * 10 >= files * 8) return new(FileView.Gallery, FileSort.Date, true);
        return downloads is not null && Places.Same(folder, downloads) ? new(FileView.List, FileSort.Date, true) : new(FileView.List, FileSort.Name, false);
    }
}

public sealed class FilesStateStore(string directory)
{
    private const string FileName = "files.json";

    public FilesState Load()
    {
        try
        {
            var path = Path.Combine(directory, FileName);
            if (!File.Exists(path)) return new();
            var s = JsonSerializer.Deserialize<FilesState>(File.ReadAllText(path), JsonFile.Options) ?? new();
            return s with { Pinned = s.Pinned ?? [], Looks = s.Looks ?? new Dictionary<string, FolderLook>() };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save(FilesState state)
    {
        try { JsonFile.WriteAtomic(directory, FileName, state); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

public enum ClashChoice { Replace, KeepBoth, Skip }

/// <param name="Inside">A folder: how many files in it are already in the folder of the same name; -1: not known (on a phone).</param>
public sealed record Clash(string Source, string Target, bool IsFolder, bool SourceIsNewer, int Inside);

/// <summary>What one copy or move will do, settled before it starts.</summary>
public sealed record TransferItem(string Source, string NewName, bool Replaces);

/// <summary>What is where: the PC's own disks, or a phone's.</summary>
public sealed record DiskLook(Func<string, bool> Exists, Func<string, bool> IsFolder, Func<string, DateTime> Changed)
{
    public static DiskLook Own { get; } = new(Path.Exists, Directory.Exists, File.GetLastWriteTimeUtc);
}

public static class Transfers
{
    /// <summary>Why these can't go there; null when they can.</summary>
    public static string? Refusal(IReadOnlyList<string> sources, string folder, bool move, Func<string, bool> isFolder)
    {
        foreach (var s in sources)
            if (isFolder(s) && Places.Within(folder, s)) return "A folder can't go inside itself.";
        return move && sources.All(s => Path.GetDirectoryName(s) is { } d && Places.Same(d, folder)) ? "It's already here." : null;
    }

    /// <summary>The files and folders whose name is taken in <paramref name="folder"/>. A copy into its own folder is no clash: it gets a new name.</summary>
    public static List<Clash> Clashes(IReadOnlyList<string> sources, string folder, DiskLook? look = null)
    {
        look ??= DiskLook.Own;
        var clashes = new List<Clash>();
        foreach (var s in sources)
        {
            var target = Path.Combine(folder, Path.GetFileName(s.TrimEnd('\\')));
            if (Places.Same(s, target)) continue;
            if (!look.Exists(target)) continue;
            if (look.IsFolder(s) && look.IsFolder(target)) clashes.Add(new(s, target, true, false, Places.IsPhone(s) || Places.IsPhone(target) ? -1 : CountInside(s, target)));
            else clashes.Add(new(s, target, false, look.Changed(s) > look.Changed(target), 0));
        }
        return clashes;
    }

    private static int CountInside(string from, string to)
    {
        var n = 0;
        try
        {
            foreach (var f in Directory.EnumerateFiles(from, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                if (File.Exists(Path.Combine(to, Path.GetRelativePath(from, f)))) n++;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return n;
    }

    public static List<TransferItem> Plan(IReadOnlyList<string> sources, string folder, IReadOnlyDictionary<string, ClashChoice> choices, DiskLook? look = null)
    {
        look ??= DiskLook.Own;
        var plan = new List<TransferItem>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool Taken(string n) => used.Contains(n) || look.Exists(Path.Combine(folder, n));
        foreach (var s in sources)
        {
            var name = Path.GetFileName(s.TrimEnd('\\'));
            var own = Places.Same(s, Path.Combine(folder, name));
            ClashChoice? choice = choices.TryGetValue(s, out var c) ? c : null;
            if (choice == ClashChoice.Skip) continue;
            var replaces = choice == ClashChoice.Replace;
            // Two sources of the same name from different folders: the second one gets a name of its own.
            if (own || choice == ClashChoice.KeepBoth || used.Contains(name)) { name = FileNames.Free(name, look.IsFolder(s), Taken); replaces = false; }
            used.Add(name);
            plan.Add(new(s, name, replaces));
        }
        return plan;
    }
}
