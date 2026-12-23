using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using NotWin.Core.Files;

namespace NotWin.Files.Shell;

/// <summary>
/// Phones and cameras. They have no drive letter: Windows' shell reads them (MTP), and here each file is known by
/// "notwin:phone\Pixel 7\Internal storage\DCIM\one.jpg". What a folder held when it was last read is kept with the shell's own id
/// of every item, so opening one does not read the whole folder over the cable again. STA threads only (<see cref="Com.Sta"/>).
/// </summary>
internal static class Phones
{
    private sealed record Found(FileEntry Entry, byte[] Id);

    private static readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, Found>> Folders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The connected phones as the shell has them (tests give their own).</summary>
    public static Func<IEnumerable<(string Name, IShellItem Item)>> Roots { get; set; } = FromThisPc;

    // "This PC" holds drives (real paths), shortcuts of programs, and what is connected without a drive letter: the
    // portable devices' interface is in its id.
    private const string ThisPc = "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", PortableDevice = "{6ac27878-a6fa-4155-ba85-f98f491d4f33}";

    private static IEnumerable<(string, IShellItem)> FromThisPc()
    {
        foreach (var item in Com.Children(Com.Item(ThisPc)))
            if (item.GetDisplayName(Com.AbsoluteParsing) is var id && id.Contains(PortableDevice, StringComparison.OrdinalIgnoreCase))
                yield return (item.GetDisplayName(Com.NormalDisplay), item);
    }

    private static (string Folder, string Name) Split(string location)
    {
        location = location.TrimEnd('\\');
        var at = location.LastIndexOf('\\');
        return (location[..at], location[(at + 1)..]);
    }

    /// <summary>Reads a folder on a phone again; the phone's own page lists its storages. Throws when it is not there.</summary>
    public static List<FileEntry> List(string location)
    {
        location = location.TrimEnd('\\');
        var all = new Dictionary<string, Found>(StringComparer.OrdinalIgnoreCase);
        if (string.Equals(location, Places.Phone, StringComparison.OrdinalIgnoreCase))
            foreach (var (name, item) in Roots()) all.TryAdd(name, new(new(location + "\\" + name, name, true, 0, default, default), Com.IdOf(item)));
        else
            foreach (var item in Com.Children(Item(location)))
                if (Read(location, item) is { } e) all.TryAdd(e.Name, new(e, Com.IdOf(item)));
        Folders[location] = all;
        return [.. all.Values.Select(f => f.Entry)];
    }

    private static FileEntry? Read(string folder, IShellItem item)
    {
        try
        {
            const uint Folder = 0x20000000, Stream = 0x400000, Hidden = 0x80000;
            var a = item.GetAttributes(Folder | Stream | Hidden);
            var isFolder = (a & Folder) != 0 && (a & Stream) == 0;
            var more = (IShellItem2)item;
            var name = more.Text(Com.FileName) ?? item.GetDisplayName(Com.EditingName);
            // Windows leaves the ending off when it is set to hide endings.
            if (!isFolder && more.Text(Com.FileExtension) is { Length: > 1 } end && !name.EndsWith(end, StringComparison.OrdinalIgnoreCase)) name += end;
            if (name.Length == 0 || name.Contains('\\')) return null;
            var changed = more.Time(Com.DateModified);
            return new(folder + "\\" + name, name, isFolder, isFolder ? 0 : more.Number(Com.Size), changed, more.Time(Com.DateCreated) is var made && made != default ? made : changed, (a & Hidden) != 0);
        }
        catch (Exception e) when (e is COMException or ArgumentException or InvalidCastException) { return null; } // gone since it was listed
    }

    private static Found? Known(string location, bool again = false)
    {
        if (!Places.IsPhone(location)) return null;
        var (folder, name) = Split(location);
        if (!again && Folders.TryGetValue(folder, out var had) && had.TryGetValue(name, out var f)) return f;
        List(folder);
        return Folders[folder].GetValueOrDefault(name);
    }

    /// <summary>The entry as last read; null when it is not there.</summary>
    public static FileEntry? Entry(string location)
    {
        try { return Known(location)?.Entry; }
        catch (Exception e) when (Gone(e)) { return null; }
    }

    public static IShellItem Item(string location) => Known(location) is { } f ? Com.ItemOf(f.Id) : throw new FileNotFoundException();

    /// <summary>The shell's id of the item, for Windows' menus; free it with CoTaskMemFree.</summary>
    public static nint IdList(string location)
    {
        var id = (Known(location) ?? throw new FileNotFoundException()).Id;
        var p = Marshal.AllocCoTaskMem(id.Length);
        Marshal.Copy(id, 0, p, id.Length);
        return p;
    }

    /// <summary>What was read is no longer true: the phone went away.</summary>
    public static void Forget() => Folders.Clear();

    public static bool Gone(Exception e) => e is COMException or IOException or ArgumentException or InvalidCastException or UnauthorizedAccessException;

    /// <summary>What is on a phone's folder now, for deciding about names that are taken. Knows the PC's disks too.</summary>
    public static DiskLook LookAt(string folder)
    {
        if (Places.IsPhone(folder)) List(folder); // as it is now, not as it was when it was last shown
        return new(
            p => Places.IsPhone(p) ? Entry(p) is not null : Path.Exists(p),
            p => Places.IsPhone(p) ? Entry(p) is { IsFolder: true } : Directory.Exists(p),
            p => Places.IsPhone(p) ? Entry(p)?.Modified.ToUniversalTime() ?? default : File.GetLastWriteTimeUtc(p));
    }

    /// <summary>The connected phones, with the room on all their storages together (none while the phone is locked).</summary>
    public static List<DriveCard> Connected()
    {
        var all = new List<DriveCard>();
        foreach (var phone in List(Places.Phone))
        {
            long free = 0, total = 0;
            try
            {
                foreach (var storage in Com.Children(Item(phone.Path)).Cast<IShellItem2>())
                {
                    free += storage.Number(Com.FreeSpace);
                    total += storage.Number(Com.Capacity);
                }
            }
            catch (Exception e) when (Gone(e)) { } // it is just being pulled out
            all.Add(new(phone.Name, "", phone.Path, free, total, false, DriveKind.Phone));
        }
        return all;
    }

    /// <summary>Where the phone Windows calls <paramref name="id"/> is; null while the shell does not know it yet.</summary>
    public static string? Find(string id)
    {
        foreach (var (name, item) in Roots())
            if (item.GetDisplayName(Com.AbsoluteParsing).Contains(id, StringComparison.OrdinalIgnoreCase)) return Places.Phone + "\\" + name;
        return null;
    }

    // ---- a file fetched to be opened or looked at

    private static readonly string Copies = Path.Combine(Path.GetTempPath(), "NotWin Files");

    /// <summary>The copy on this PC of a file on a phone, fetched unless it is here from before.</summary>
    public static Task<string?> Fetch(FileEntry e, FileJob job) => Com.Sta(() =>
    {
        var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{e.Path}|{e.Size}|{e.Modified.Ticks}")))[..16];
        var folder = Path.Combine(Copies, key);
        string? There() => Directory.Exists(folder) && new DirectoryInfo(folder).GetFiles() is [var f] && f.Length == e.Size ? f.FullName : null;
        if (There() is { } had) return had;
        if (Directory.Exists(folder)) Directory.Delete(folder, true); // half a copy, made here
        Directory.CreateDirectory(folder);
        var r = FileOps.Fetch(job, e.Path, folder);
        return r.Stopped || r.Failed > 0 ? null : There();
    });

    /// <summary>The copies from earlier; one still open in a program stays.</summary>
    public static void ClearCopies()
    {
        try { if (Directory.Exists(Copies)) foreach (var d in Directory.GetDirectories(Copies)) Directory.Delete(d, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
