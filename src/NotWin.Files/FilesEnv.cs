using System.IO;
using System.Runtime.InteropServices;
using NotWin.Core.Files;
using NotWin.Core.Shelving;
using NotWin.Files.Shell;

namespace NotWin.Files;

internal sealed record Place(string Icon, string Name, string Path);

internal enum DriveKind { Fixed, Removable, Phone }

/// <param name="Letter">Empty for a phone.</param>
/// <param name="Total">0 while a phone is locked.</param>
internal sealed record DriveCard(string Name, string Letter, string Root, long Free, long Total, bool Main, DriveKind Kind = DriveKind.Fixed)
{
    public string Icon => Kind switch { DriveKind.Phone => "phone", DriveKind.Removable => "usb", _ => "drive" };
}

/// <summary>What all windows share: remembered settings, undo, running jobs, and where the user's folders are.</summary>
internal sealed class FilesEnv
{
    private readonly FilesStateStore _store;
    private readonly ShelfStore _shelf;

    public FilesEnv(string dataDir)
    {
        _store = new(dataDir);
        _shelf = new(dataDir);
        State = _store.Load();
        static string Of(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        Downloads = Known(new Guid("374DE290-123F-4565-9164-39C4925E476B")) ?? Path.Combine(Of(Environment.SpecialFolder.UserProfile), "Downloads");
        Pictures = Of(Environment.SpecialFolder.MyPictures);
        Folders =
        [
            new("desk", "Desktop", Of(Environment.SpecialFolder.DesktopDirectory)), new("dl", "Downloads", Downloads),
            new("doc", "Documents", Of(Environment.SpecialFolder.MyDocuments)), new("pic", "Pictures", Pictures),
            new("music", "Music", Of(Environment.SpecialFolder.MyMusic)), new("vid", "Videos", Of(Environment.SpecialFolder.MyVideos)),
        ];
    }

    public IReadOnlyList<Place> Folders { get; init; }
    public string Downloads { get; init; }
    public string Pictures { get; init; }
    public Func<IReadOnlyList<DriveCard>> Drives { get; init; } = ReadDrives;
    public Func<int> BinCount { get; init; } = RecycleBin.Count;
    /// <summary>Opens a file with one of NotWin's own programs; false: Windows decides.</summary>
    public Func<string, bool> OpenOwn { get; init; } = _ => false;
    public Func<DateTime> Now { get; init; } = () => DateTime.Now;

    /// <summary>Lists a place; tests give their own bin.</summary>
    public Func<string, bool, Listed> Read { get; init; } = Listing.Read;
    public UndoStack Undo { get; } = new();

    /// <summary>One transfer at a time: two at once only make a disk slower.</summary>
    public SemaphoreSlim Transfers { get; } = new(1);

    public FilesState State { get; private set; }
    public event Action? StateChanged;

    public void Save(FilesState state)
    {
        State = state;
        _store.Save(state);
        StateChanged?.Invoke();
    }

    private readonly List<FileJob> _jobs = [];
    public IReadOnlyList<FileJob> Jobs => _jobs;
    public event Action? JobsChanged;
    private EventWaitHandle? _busy; // setup must not end this program halfway through a copy
    public void Begin(FileJob job) { _jobs.Add(job); _busy ??= new(false, EventResetMode.ManualReset, FilesArgs.BusyName); JobsChanged?.Invoke(); }
    public void End(FileJob job) { _jobs.Remove(job); if (_jobs.Count == 0) { _busy?.Dispose(); _busy = null; } JobsChanged?.Invoke(); }

    /// <summary>Puts files on the notch's Shelf; how many fitted.</summary>
    public int ToShelf(IEnumerable<string> paths)
    {
        var shelf = ShelfList.From(_shelf.Load(), Path.Exists);
        var added = paths.Count(shelf.Add);
        if (added > 0) _shelf.Save(shelf.Paths);
        return added;
    }

    /// <summary>A drive is about to be let go: a window that is on it or watches it must leave first.</summary>
    public event Action<string>? Leaving;
    public void Leave(string root) => Leaving?.Invoke(root);

    /// <summary>What was read last, so a new page is there at once.</summary>
    public (IReadOnlyList<DriveCard> Drives, int Binned)? Around { get; set; }

    private static Task<List<DriveCard>>? s_warm;
    /// <summary>Reads the drives while the program starts: Home waits for nothing else.</summary>
    public static void Warm() => s_warm = Task.Run(ReadDrivesNow);
    private static List<DriveCard> ReadDrives() => Interlocked.Exchange(ref s_warm, null)?.GetAwaiter().GetResult() ?? ReadDrivesNow();

    private static List<DriveCard> ReadDrivesNow()
    {
        var main = Path.GetPathRoot(Environment.SystemDirectory)!;
        var all = new List<DriveCard>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.CDRom) || !d.IsReady) continue;
                var isMain = Places.Same(d.Name, main);
                var name = d.VolumeLabel.Length > 0 ? d.VolumeLabel : d.DriveType == DriveType.Removable ? "USB drive" : "Local Disk";
                all.Add(new(name, d.Name[..2], d.Name, d.AvailableFreeSpace, d.TotalSize, isMain, d.DriveType == DriveType.Removable || Native.DriveNames.OnUsb(d.Name[0]) ? DriveKind.Removable : DriveKind.Fixed));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // pulled out just now
        }
        // Asking a phone goes over its cable: only when something was connected or unlocked, or half a minute has passed.
        if (s_phones is { } had && Environment.TickCount64 - had.At < 30_000 && had.All.All(p => p.Total > 0)) return Sorted([.. all, .. had.All]);
        // A phone that takes its time must not hold up the drives: it is added when it has answered.
        var phones = ReadPhones();
        if (phones.Wait(200)) return Sorted([.. all, .. phones.Result]);
        phones.ContinueWith(_ => PhonesRead?.Invoke(), TaskScheduler.Default);
        return Sorted([.. all, .. s_phones?.All ?? []]);
    }

    // What the user has just connected comes before the drives that are always there.
    private static List<DriveCard> Sorted(IEnumerable<DriveCard> all) => [.. all.OrderByDescending(d => d.Main).ThenByDescending(d => d.Kind)];

    private static (long At, IReadOnlyList<DriveCard> All)? s_phones;
    private static Task<IReadOnlyList<DriveCard>>? s_reading;
    private static readonly Lock Once = new();
    public void DevicesChanged() => s_phones = null;

    /// <summary>The phones have answered after the drives were shown without them. Not on the window's thread.</summary>
    public static event Action? PhonesRead;

    private static Task<IReadOnlyList<DriveCard>> ReadPhones()
    {
        lock (Once)
            return s_reading ??= Shell.Com.Sta<IReadOnlyList<DriveCard>>(() =>
            {
                try
                {
                    var all = Phones.Connected();
                    s_phones = (Environment.TickCount64, all);
                    return all;
                }
                catch (Exception e) when (Phones.Gone(e)) { Log.Info($"files: phones could not be read: {e.GetType().Name}"); return []; }
                finally { lock (Once) s_reading = null; }
            });
    }

    private static string? Known(Guid id) => SHGetKnownFolderPath(id, 0, 0, out var p) == 0 ? p : null;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out string path);
}
