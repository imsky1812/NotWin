using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using NotWin.Core.Files;

namespace NotWin.Files.Shell;

/// <summary>
/// The Recycle Bin of every drive. Each deleted item is a pair in <c>X:\$Recycle.Bin\(user)</c>: $R… holds the data, $I…
/// where it came from, its size and when it was deleted.
/// </summary>
internal static class RecycleBin
{
    public static IReadOnlyList<string> Folders()
    {
        var sid = WindowsIdentity.GetCurrent().User?.Value;
        if (sid is null) return [];
        return [.. DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
            .Select(d => Path.Combine(d.RootDirectory.FullName, "$Recycle.Bin", sid)).Where(Directory.Exists)];
    }

    public static List<FileEntry> Read()
    {
        var all = new List<FileEntry>();
        foreach (var folder in Folders())
        {
            try
            {
                foreach (var info in Directory.EnumerateFiles(folder, "$I*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true }))
                    if (Describe(info) is { } e) all.Add(e);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return all;
    }

    private static FileEntry? Describe(string info)
    {
        try
        {
            var b = File.ReadAllBytes(info);
            if (b.Length < 28) return null;
            var version = BitConverter.ToInt64(b, 0);
            var was = version == 2 ? Encoding.Unicode.GetString(b, 28, Math.Min(b.Length - 28, BitConverter.ToInt32(b, 24) * 2)) : Encoding.Unicode.GetString(b, 24, b.Length - 24);
            was = was[..(was.IndexOf('\0') is >= 0 and var end ? end : was.Length)];
            var data = Data(info);
            var folder = Directory.Exists(data);
            if (was.Length == 0 || !folder && !File.Exists(data)) return null;
            var deleted = DateTime.FromFileTime(BitConverter.ToInt64(b, 16));
            return new(data, Path.GetFileName(was), folder, BitConverter.ToInt64(b, 8), deleted, deleted, From: Path.GetDirectoryName(was));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    private static string Data(string info) => Path.Combine(Path.GetDirectoryName(info)!, "$R" + Path.GetFileName(info)[2..]);

    /// <summary>Drops the note about an item that has left the bin; anything outside the bin is left alone.</summary>
    public static void Forget(string data)
    {
        try
        {
            var name = Path.GetFileName(data);
            if (!name.StartsWith("$R", StringComparison.Ordinal) || Path.Exists(data)) return;
            if (!Folders().Any(f => Places.Same(f, Path.GetDirectoryName(data)!))) return;
            File.Delete(Path.Combine(Path.GetDirectoryName(data)!, "$I" + name[2..]));
            SHUpdateRecycleBinIcon();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static int Count()
    {
        var q = new QueryInfo { Size = Marshal.SizeOf<QueryInfo>() };
        return SHQueryRecycleBinW(null, ref q) == 0 ? (int)Math.Min(q.Items, 99_999) : 0;
    }

    /// <summary>The window has asked first.</summary>
    public static void Empty(nint owner) => _ = SHEmptyRecycleBinW(owner, null, 0x1 | 0x2 | 0x4);

    [StructLayout(LayoutKind.Sequential)] private struct QueryInfo { public int Size; public long Bytes, Items; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHQueryRecycleBinW(string? root, ref QueryInfo info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHEmptyRecycleBinW(nint owner, string? root, uint flags);
    [DllImport("shell32.dll")] private static extern void SHUpdateRecycleBinIcon();
}
