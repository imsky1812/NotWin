using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using NotWin.Core.Files;

namespace NotWin.Files.Shell;

/// <param name="Items">What was done, from where to where. For a recycled file "To" is its place in the bin.</param>
/// <param name="Replaced">Something that was there is gone: there is no way back.</param>
internal sealed record OpResult(IReadOnlyList<(string From, string To)> Items, int Failed, bool Stopped, bool Replaced);

/// <summary>
/// Everything that changes files. Windows does the work (IFileOperation), so locked files, admin rights, cloud folders
/// and long paths behave as in Explorer. Never logs a name.
/// </summary>
internal static class FileOps
{
    private const uint AllowUndo = 0x40, NoConfirmation = 0x10, NoConfirmNewFolder = 0x200, WantNukeWarning = 0x4000,
        ShowElevation = 0x40000, RecycleOnDelete = 0x80000, KeepNewer = 0;

    private const uint Base = NoConfirmNewFolder | ShowElevation | KeepNewer;
    private const int UserCancelled = unchecked((int)0x80270000), Cancelled = unchecked((int)0x800704C7);

    /// <summary>Copies or moves by a settled plan. Only what the user chose to replace is replaced without Windows asking.</summary>
    public static Task<OpResult> Transfer(FileJob job, IReadOnlyList<TransferItem> plan, string folder, bool move, nint owner) => Com.Sta(() =>
    {
        var results = new List<OpResult>();
        var phases = plan.GroupBy(p => p.Replaces).OrderBy(g => g.Key).ToList();
        for (var n = 0; n < phases.Count && !job.Cancelled; n++)
        {
            var phase = phases[n];
            var done = n;
            // For a file from a phone Windows may name the wrong file as the one it made ("a.jpg" for "a (2).jpg"), and undo
            // would then take the user's own. Only a name that was free before and is there afterwards is this copy.
            var free = phase.Where(p => Places.IsPhone(p.Source) && !Places.IsPhone(folder)).Select(p => (p.Source, To: Path.Combine(folder, p.NewName))).Where(p => !Path.Exists(p.To))
                .ToDictionary(p => p.Source, p => p.To, StringComparer.OrdinalIgnoreCase);
            var r = Run(job, owner, Base | AllowUndo | (phase.Key ? NoConfirmation : 0), op =>
            {
                var to = Com.Item(folder);
                foreach (var p in phase)
                {
                    if (move) op.MoveItem(Com.Item(p.Source), to, p.NewName, null);
                    else op.CopyItem(Com.Item(p.Source), to, p.NewName, null);
                }
            }, [.. phase.Select(p => p.Source)], s => (done + s) / phases.Count);
            results.Add(r with { Items = [.. r.Items.Select(i => !Places.IsPhone(i.From) ? i : (i.From, free.TryGetValue(i.From, out var to) && Path.Exists(to) ? to : ""))] });
        }
        return Join(results, plan.Any(p => p.Replaces));
    });

    /// <summary>One file from a phone, without a word on the screen.</summary>
    public static OpResult Fetch(FileJob job, string source, string folder) =>
        Run(job, 0, NoConfirmation | 0x4 | 0x400 /* silent, no error window */, op => op.CopyItem(Com.Item(source), Com.Item(folder), null, null), [source]);

    /// <summary>To the Recycle Bin. Windows asks when something can't go there and would be gone at once.</summary>
    public static Task<OpResult> Recycle(FileJob job, IReadOnlyList<string> paths, nint owner) => Com.Sta(() =>
        Run(job, owner, Base | AllowUndo | NoConfirmation | WantNukeWarning | RecycleOnDelete, op => { foreach (var p in paths) op.DeleteItem(Com.Item(p), null); }, paths));

    /// <summary>Gone at once; the window has asked first.</summary>
    public static Task<OpResult> DeleteForGood(FileJob job, IReadOnlyList<string> paths, nint owner) => Com.Sta(() =>
        Run(job, owner, Base | NoConfirmation, op => { foreach (var p in paths) op.DeleteItem(Com.Item(p), null); }, paths) with { Replaced = true });

    public static Task<OpResult> Rename(string path, string name, nint owner) => Com.Sta(() =>
        Run(new FileJob(""), owner, Base | AllowUndo, op => op.RenameItem(Com.Item(path), name, null), [path]));

    public static Task<OpResult> Create(string folder, string name, bool isFolder, nint owner) => Com.Sta(() =>
        Run(new FileJob(""), owner, Base | AllowUndo, op => op.NewItem(Com.Item(folder), isFolder ? 0x10u : 0x80u, name, null, null), []));

    /// <summary>Puts files back where they came from (undo, and restoring from the bin). Windows asks if a name is taken by now.</summary>
    public static Task<OpResult> PutBack(FileJob job, IReadOnlyList<(string Now, string Was)> items, nint owner) => Com.Sta(() =>
    {
        foreach (var dir in items.Select(i => Path.GetDirectoryName(i.Was)!).Distinct(StringComparer.OrdinalIgnoreCase)) Directory.CreateDirectory(dir);
        var result = Run(job, owner, Base, op =>
        {
            foreach (var (now, was) in items) op.MoveItem(Com.Item(now), Com.Item(Path.GetDirectoryName(was)!), Path.GetFileName(was), null);
        }, [.. items.Select(i => i.Now)]);
        foreach (var (now, _) in items) RecycleBin.Forget(now);
        return result;
    });

    private static OpResult Join(List<OpResult> r, bool replaced) =>
        new([.. r.SelectMany(x => x.Items)], r.Sum(x => x.Failed), r.Any(x => x.Stopped), replaced || r.Any(x => x.Replaced));

    private static OpResult Run(FileJob job, nint owner, uint flags, Action<IFileOperation> fill, IReadOnlyList<string> sources, Func<double, double>? share = null)
    {
        var op = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09"), true)!)!;
        try
        {
            var watch = new Watcher(job, sources, share ?? (s => s));
            op.SetOperationFlags(flags);
            op.SetProgressDialog(watch);
            if (owner != 0) op.SetOwnerWindow(owner);
            op.Advise(watch);
            fill(op);
            var hr = op.PerformOperations();
            var stopped = job.Cancelled || hr is UserCancelled or Cancelled || op.GetAnyOperationsAborted();
            if (hr < 0 && !stopped) Marshal.ThrowExceptionForHR(hr);
            return new(watch.Done, watch.Failed, stopped, watch.Replaced);
        }
        finally { Marshal.FinalReleaseComObject(op); }
    }

    /// <summary>Hears what Windows did to each file, and stands in for its progress window.</summary>
    private sealed class Watcher(FileJob job, IReadOnlyList<string> sources, Func<double, double> share) : IFileOperationProgressSink, IOperationsProgressDialog
    {
        private readonly HashSet<string> _sources = new(sources, StringComparer.OrdinalIgnoreCase); // not the files inside them
        private readonly Dictionary<string, string> _phone = sources.Where(Places.IsPhone).GroupBy(Id).ToDictionary(g => g.Key, g => g.First()); // these have no path to know them by
        public List<(string From, string To)> Done { get; } = [];
        public int Failed { get; private set; }
        public bool Replaced { get; private set; }

        private static string Id(string source) => Id(Com.Item(source));

        private static string Id(IShellItem item)
        {
            try { return item.GetDisplayName(Com.AbsoluteParsing); }
            catch (Exception e) when (e is COMException or ArgumentException) { return ""; } // moved away by now
        }

        private int Go() => job.Gate() ? 0 : UserCancelled;

        private int Before(IShellItem folder, IShellItem item, string? name)
        {
            if (Com.PathOf(folder) is { } to && (name ?? Path.GetFileName(Com.PathOf(item))) is { } n && Path.Exists(Path.Combine(to, n))) Replaced = true;
            return Go();
        }

        private int After(IShellItem item, IShellItem? made, int result, string? from = null)
        {
            from ??= _phone.Count > 0 && _phone.TryGetValue(Id(item), out var onPhone) ? onPhone : Com.PathOf(item);
            if (result < 0) { if (result is not (UserCancelled or Cancelled)) Failed++; }
            else if (from is not null && _sources.Contains(from)) Done.Add((from, Com.PathOf(made) ?? "")); // on a phone it has no path: nothing to undo
            return 0;
        }

        public int PreRenameItem(uint flags, IShellItem item, string? name) => Go();
        public int PostRenameItem(uint flags, IShellItem item, string? name, int result, IShellItem? made) => After(item, made, result, _sources.First());
        public int PreMoveItem(uint flags, IShellItem item, IShellItem folder, string? name) => Before(folder, item, name);
        public int PostMoveItem(uint flags, IShellItem item, IShellItem folder, string? name, int result, IShellItem? made) => After(item, made, result);
        public int PreCopyItem(uint flags, IShellItem item, IShellItem folder, string? name) => Before(folder, item, name);
        public int PostCopyItem(uint flags, IShellItem item, IShellItem folder, string? name, int result, IShellItem? made) => After(item, made, result);
        public int PreDeleteItem(uint flags, IShellItem item) => Go();

        public int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? made)
        {
            if (made is null && result >= 0) Replaced = true; // not in the bin: nothing to undo
            return After(item, made, result);
        }

        public int PreNewItem(uint flags, IShellItem folder, string? name) => Go();

        public int PostNewItem(uint flags, IShellItem folder, string? name, string? template, uint attributes, int result, IShellItem? made)
        {
            if (result < 0) Failed++;
            else if (Com.PathOf(made) is { } p) Done.Add(("", p));
            return 0;
        }

        public int StartOperations() => 0;
        public int FinishOperations(int result) => 0;
        public int UpdateProgress(uint total, uint done) => Go();
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;

        public int StartProgressDialog(nint owner, uint flags) => 0;
        public int StopProgressDialog() => 0;
        public int SetOperation(int action) => 0;
        public int SetMode(uint mode) => 0;

        public int UpdateProgress(ulong points, ulong pointsTotal, ulong size, ulong sizeTotal, ulong items, ulong itemsTotal)
        {
            var part = sizeTotal > 0 ? (double)size / sizeTotal : pointsTotal > 0 ? (double)points / pointsTotal : 0;
            job.Report(share(part), (long)size, (long)sizeTotal);
            return Go();
        }

        public int UpdateLocations(IShellItem? source, IShellItem? target, IShellItem? item) => 0;
        public int GetMilliseconds(out ulong elapsed, out ulong remaining) { elapsed = remaining = 0; return 0; }
        public int GetOperationStatus(out int status) { status = job.Cancelled ? 3 : job.Paused ? 2 : 1; return 0; }
    }

    /// <summary>Packs files into a new ZIP next to them. A stopped or failed one leaves nothing behind.</summary>
    public static Task<string?> Zip(FileJob job, IReadOnlyList<string> paths, string target) => Task.Run(() =>
    {
        var part = target + ".part";
        try
        {
            var files = new List<(string Path, string Entry)>();
            foreach (var p in paths)
            {
                var root = Path.GetDirectoryName(p.TrimEnd('\\'))!;
                if (!Directory.Exists(p)) { files.Add((p, Path.GetFileName(p))); continue; }
                files.Add((p, Path.GetFileName(p.TrimEnd('\\')) + "/"));
                foreach (var f in Directory.EnumerateFileSystemEntries(p, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                    files.Add((f, Path.GetRelativePath(root, f).Replace('\\', '/') + (Directory.Exists(f) ? "/" : "")));
            }
            var total = files.Where(f => !f.Entry.EndsWith('/')).Sum(f => new FileInfo(f.Path).Length);
            long done = 0;
            var buffer = new byte[256 * 1024];
            using (var zip = ZipFile.Open(part, ZipArchiveMode.Create))
                foreach (var (path, name) in files)
                {
                    if (!job.Gate()) return null;
                    var entry = zip.CreateEntry(name);
                    if (name.EndsWith('/')) continue;
                    using var from = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    if (File.GetLastWriteTime(path) is { Year: >= 1980 and < 2108 } t) entry.LastWriteTime = t;
                    using var to = entry.Open();
                    for (int n; (n = from.Read(buffer)) > 0;)
                    {
                        if (!job.Gate()) return null;
                        to.Write(buffer, 0, n);
                        done += n;
                        job.Report(total > 0 ? (double)done / total : 1, done, total);
                    }
                }
            File.Move(part, target);
            return target;
        }
        finally { if (File.Exists(part)) File.Delete(part); }
    });

    /// <summary>Unpacks a ZIP into a new folder. A stopped or failed one leaves nothing behind.</summary>
    public static Task<string?> Unzip(FileJob job, string archive, string folder) => Task.Run(() =>
    {
        var ok = false;
        Directory.CreateDirectory(folder);
        try
        {
            using var zip = ZipFile.OpenRead(archive);
            var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
            var total = zip.Entries.Sum(e => e.Length);
            long done = 0;
            var buffer = new byte[256 * 1024];
            foreach (var e in zip.Entries)
            {
                if (!job.Gate()) return null;
                var to = Path.GetFullPath(Path.Combine(root, e.FullName));
                if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("an entry points outside the folder");
                if (e.FullName.EndsWith('/') || e.FullName.EndsWith('\\')) { Directory.CreateDirectory(to); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                using (var from = e.Open())
                using (var file = new FileStream(to, FileMode.CreateNew))
                    for (int n; (n = from.Read(buffer)) > 0;)
                    {
                        if (!job.Gate()) return null;
                        file.Write(buffer, 0, n);
                        done += n;
                        job.Report(total > 0 ? (double)done / total : 1, done, total);
                    }
                File.SetLastWriteTime(to, e.LastWriteTime.LocalDateTime);
            }
            ok = true;
            return folder;
        }
        finally { if (!ok) Directory.Delete(folder, true); } // made by this call, so nothing of the user's is in it
    });
}

/// <summary>The last things done, newest first. Something that replaced a file is never kept: it can't be undone.</summary>
internal sealed class UndoStack
{
    private enum Kind { Made, Moved }

    private readonly List<(Kind Kind, string What, IReadOnlyList<(string From, string To)> Items)> _done = [];

    public bool Any => _done.Count > 0;
    public string? Next => Any ? _done[^1].What : null;

    /// <summary>Copies and new files: undo recycles them. True when it can be undone.</summary>
    public bool Made(string what, OpResult r) => Add(Kind.Made, what, r);

    /// <summary>Moved, renamed or recycled: undo puts them back.</summary>
    public bool Moved(string what, OpResult r) => Add(Kind.Moved, what, r);

    private bool Add(Kind kind, string what, OpResult r)
    {
        var items = r.Items.Where(i => i.To.Length > 0 && !(kind == Kind.Moved && Places.IsPhone(i.From))).ToList();
        if (r.Replaced || items.Count == 0) return false;
        _done.Add((kind, what, items));
        if (_done.Count > 50) _done.RemoveAt(0);
        return true;
    }

    public async Task<OpResult?> Undo(nint owner)
    {
        if (!Any) return null;
        var (kind, _, items) = _done[^1];
        _done.RemoveAt(_done.Count - 1);
        items = [.. items.Where(i => Path.Exists(i.To))];
        if (items.Count == 0) return null;
        return kind == Kind.Made
            ? await FileOps.Recycle(new FileJob("Undoing"), [.. items.Select(i => i.To)], owner)
            : await FileOps.PutBack(new FileJob("Undoing"), [.. items.Select(i => (i.To, i.From))], owner);
    }
}
