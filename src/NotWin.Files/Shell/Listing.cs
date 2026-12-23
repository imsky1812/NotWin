using System.Data.OleDb;
using System.IO;
using System.Runtime.InteropServices;
using NotWin.Core.Files;

namespace NotWin.Files.Shell;

/// <param name="Problem">Why there is nothing to show, for the page.</param>
internal sealed record Listed(List<FileEntry> Entries, string? Problem = null);

/// <summary>What a folder card shows: how many things are inside, and up to two of them peeking out.</summary>
internal sealed record Peek(int Count, IReadOnlyList<FileEntry> Files);

/// <summary>Reading folders, off the UI thread. Never opens a file.</summary>
internal static class Listing
{
    private const FileAttributes RecallOnAccess = (FileAttributes)0x400000, RecallOnOpen = (FileAttributes)0x40000;

    public static FileEntry Entry(FileSystemInfo f) => new(
        f.FullName, f.Name, f.Attributes.HasFlag(FileAttributes.Directory), f is FileInfo file ? file.Length : 0, f.LastWriteTime, f.CreationTime,
        f.Attributes.HasFlag(FileAttributes.Hidden), (f.Attributes & (RecallOnAccess | RecallOnOpen | FileAttributes.Offline)) != 0);

    public static FileEntry? One(string path)
    {
        try
        {
            FileSystemInfo f = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
            return f.Exists ? Entry(f) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    public static Listed Read(string location, bool hidden)
    {
        if (location == Places.Bin) return new(RecycleBin.Read());
        if (location == Places.Network) return Network();
        if (Places.IsPhone(location)) return OnPhone(location, hidden);
        try
        {
            if (location.StartsWith(@"\\", StringComparison.Ordinal) && location.Trim('\\').IndexOf('\\') < 0) return new(Shares(location));
            var all = new List<FileEntry>();
            foreach (var f in new DirectoryInfo(location).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }))
            {
                // Hidden and system together is Windows' own bookkeeping (desktop.ini, System Volume Information).
                var a = f.Attributes;
                if (a.HasFlag(FileAttributes.Hidden) && (!hidden || a.HasFlag(FileAttributes.System))) continue;
                try { all.Add(Entry(f)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // gone since it was listed
            }
            return new(all);
        }
        catch (UnauthorizedAccessException) { return new([], "You don't have permission to open this folder."); }
        catch (DirectoryNotFoundException) { return new([], "This folder isn't there any more."); }
        catch (Exception e) when (e is IOException or ArgumentException or COMException) { return new([], "This place can't be reached right now."); }
    }

    public const string PhoneIsLocked = "Unlock the phone, then choose “File transfer” in its USB notification. Its files show up here by themselves.";
    public const string PhoneIsGone = "The phone isn't connected any more.";

    private static Listed OnPhone(string location, bool hidden)
    {
        try
        {
            var all = Com.Sta(() => Phones.List(location)).GetAwaiter().GetResult();
            if (!hidden) all.RemoveAll(e => e.Hidden);
            return new(all, all.Count == 0 && Places.IsWholePhone(location) ? PhoneIsLocked : null);
        }
        catch (Exception e) when (Phones.Gone(e)) { Phones.Forget(); return new([], PhoneIsGone); }
    }

    private static Listed Network()
    {
        var all = new List<FileEntry>();
        foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Network))
            all.Add(new(d.RootDirectory.FullName, $"Drive {d.Name[..2]}", true, 0, default, default));
        try { all.AddRange(Children("shell:NetworkPlacesFolder").Where(e => e.Path.StartsWith(@"\\", StringComparison.Ordinal))); }
        catch (Exception e) when (e is COMException or IOException or ArgumentException) { }
        return new(all, all.Count == 0 ? @"No other computers found. Press Ctrl L and type an address like \\computer." : null);
    }

    private static List<FileEntry> Shares(string server) => [.. Children(server.TrimEnd('\\')).Where(e => e.IsFolder)];

    // Places without a real folder behind them, listed by the shell.
    private static List<FileEntry> Children(string parsingName)
    {
        var all = new List<FileEntry>();
        foreach (var item in Com.Children(Com.Item(parsingName)))
        {
            var folder = (item.GetAttributes(0x20000000) & 0x20000000) != 0;
            all.Add(new(item.GetDisplayName(Com.AbsoluteParsing), item.GetDisplayName(Com.NormalDisplay), folder, 0, default, default));
        }
        return all;
    }

    public static Peek Inside(string folder)
    {
        if (Places.IsPhone(folder)) return new(-1, []); // reading every folder over the cable would hold up the page
        try
        {
            var count = 0;
            var files = new List<FileEntry>();
            foreach (var f in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = FileAttributes.Hidden | FileAttributes.System }))
            {
                count++;
                if (f is FileInfo && files.Count < 400) files.Add(Entry(f));
            }
            return new(count, [.. files.OrderByDescending(f => f.IsPhoto).ThenByDescending(f => f.Modified).Take(2)]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(0, []); }
    }

    /// <summary>The newest photo in Pictures, two folders deep.</summary>
    public static FileEntry? LatestPhoto(string pictures)
    {
        try
        {
            return new DirectoryInfo(pictures).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true })
                .Take(20_000).Select(Entry).Where(e => e.IsPhoto && !e.CloudOnly).MaxBy(e => e.Modified);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public const int MaxFound = 2000;

    /// <summary>
    /// Everything whose name has <paramref name="text"/> in it. On Home (no folder): what Windows Search knows first, then
    /// the user's own folders, then the other drives. Hands results over in batches.
    /// </summary>
    public static void Search(string? folder, string text, bool hidden, Action<List<FileEntry>> found, CancellationToken stop)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var batch = new List<FileEntry>();
        var last = Environment.TickCount64;
        void Flush()
        {
            if (batch.Count > 0 && !stop.IsCancellationRequested) found(batch);
            batch = [];
            last = Environment.TickCount64;
        }
        void Add(FileEntry e)
        {
            if (seen.Count < MaxFound && seen.Add(e.Path)) batch.Add(e);
            if (batch.Count > 0 && Environment.TickCount64 - last > 150) Flush();
        }
        void Walk(string root, Func<string, bool>? skip = null)
        {
            var dirs = new Queue<string>([root]);
            while (dirs.TryDequeue(out var d) && seen.Count < MaxFound)
            {
                try
                {
                    foreach (var f in new DirectoryInfo(d).EnumerateFileSystemInfos("*", new EnumerationOptions
                        { AttributesToSkip = hidden ? FileAttributes.System : FileAttributes.Hidden | FileAttributes.System, IgnoreInaccessible = true }))
                    {
                        if (stop.IsCancellationRequested) return;
                        if (f.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)) Add(Entry(f));
                        if (f is DirectoryInfo && !f.Attributes.HasFlag(FileAttributes.ReparsePoint) && skip?.Invoke(f.FullName) != true) dirs.Enqueue(f.FullName);
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                if (batch.Count > 0 && Environment.TickCount64 - last > 150) Flush();
            }
        }
        if (folder is not null && Places.IsPhone(folder))
        {
            var dirs = new Queue<string>([folder]);
            while (dirs.TryDequeue(out var d) && seen.Count < MaxFound && !stop.IsCancellationRequested)
            {
                foreach (var e in OnPhone(d, hidden).Entries)
                {
                    if (e.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)) Add(e);
                    if (e.IsFolder) dirs.Enqueue(e.Path);
                }
                Flush();
            }
        }
        else if (folder is not null) Walk(folder);
        else
        {
            foreach (var p in Indexed(text, stop)) if (One(p) is { } e) Add(e);
            Flush();
            var mine = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            Walk(mine);
            foreach (var d in DriveInfo.GetDrives().Where(d => d is { DriveType: DriveType.Fixed or DriveType.Removable, IsReady: true }))
                Walk(d.RootDirectory.FullName, p => Places.Same(p, mine) || Places.Same(p, windows));
        }
        Flush();
    }

    private static List<string> Indexed(string text, CancellationToken stop)
    {
        var paths = new List<string>();
        try
        {
            using var c = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
            c.Open();
            using var q = c.CreateCommand();
            // The provider takes no parameters: quotes are doubled and LIKE's own characters bracketed.
            var safe = text.Replace("'", "''").Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
            q.CommandText = $"SELECT TOP 200 System.ItemPathDisplay FROM SystemIndex WHERE SCOPE='file:' AND System.FileName LIKE '%{safe}%' ORDER BY System.DateModified DESC";
            q.CommandTimeout = 5;
            using var r = q.ExecuteReader();
            while (r.Read() && !stop.IsCancellationRequested) if (r[0] is string p) paths.Add(p);
        }
        catch (Exception e) when (e is OleDbException or InvalidOperationException or COMException) { } // the walk finds them too
        return paths;
    }
}
