using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;

namespace NotWin.Launcher;

/// <summary>What Search says about a file: its size and age, and for a picture a small copy of it. Runs on any thread; never throws.</summary>
internal static class FileFace
{
    private static readonly HashSet<string> Pictures = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp" };
    private const FileAttributes InTheCloud = FileAttributes.Offline | (FileAttributes)0x400000 | (FileAttributes)0x40000; // reading it would download it

    public static (string? Words, BitmapSource? Picture) Read(string path, int px)
    {
        try
        {
            if (path.StartsWith(@"\\", StringComparison.Ordinal)) return default;
            var file = new FileInfo(path);
            if (!file.Exists) return default;
            var words = $"{Size(file.Length)}   {Age(file.LastWriteTime, DateTime.Now)}";
            if (!Pictures.Contains(file.Extension) || file.Length > 40L << 20 || (file.Attributes & InTheCloud) != 0) return (words, null);
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.DecodePixelWidth = px;
                b.StreamSource = stream;
                b.EndInit();
                b.Freeze();
                return (words, b);
            }
            catch (Exception) { return (words, null); } // not a picture after all, or one Windows cannot read
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException) { return default; }
    }

    internal static string Size(long bytes) => bytes switch
    {
        < 1024 => bytes.ToString(CultureInfo.InvariantCulture) + " B",
        < 1L << 20 => Math.Round(bytes / 1024.0).ToString(CultureInfo.InvariantCulture) + " KB",
        < 1L << 30 => (bytes / 1048576.0).ToString("0.#", CultureInfo.InvariantCulture) + " MB",
        _ => (bytes / 1073741824.0).ToString("0.#", CultureInfo.InvariantCulture) + " GB",
    };

    internal static string Age(DateTime then, DateTime now) => (now.Date - then.Date).Days switch
    {
        0 => "today " + then.ToString("HH:mm", CultureInfo.InvariantCulture),
        1 => "yesterday",
        > 1 and < 7 => then.ToString("dddd", CultureInfo.CurrentCulture),
        _ => then.ToString(then.Year == now.Year ? "d MMM" : "d MMM yyyy", CultureInfo.CurrentCulture),
    };
}
