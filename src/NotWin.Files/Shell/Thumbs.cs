using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotWin.Core.Files;
using NotWin.Native;

namespace NotWin.Files.Shell;

/// <summary>Pictures of files, made off the UI thread. The newest request goes first: that is what is on screen now.</summary>
internal static class Thumbs
{
    private const long MaxBytes = 160L << 20;
    private static long s_bytes;
    private static readonly ConcurrentDictionary<string, ImageSource?> Kept = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentQueue<string> Order = new();
    private static readonly BlockingCollection<(string Key, FileEntry File, int Size, Action<ImageSource> Got, Func<bool> Wanted)> Work = new(new ConcurrentStack<(string, FileEntry, int, Action<ImageSource>, Func<bool>)>());
    private static int s_started;

    private static string Key(FileEntry f, int size) => $"{size}|{f.Modified.Ticks}|{f.Path}";

    /// <summary>The picture if it is here already; otherwise <paramref name="got"/> gets it later, on a worker thread.</summary>
    public static ImageSource? Get(FileEntry f, int size, Action<ImageSource> got, Func<bool> wanted)
    {
        if (f.IsFolder) return null;
        var key = Key(f, size);
        if (Kept.TryGetValue(key, out var have)) return have;
        if (Interlocked.Exchange(ref s_started, 1) == 0)
            for (var i = 0; i < 3; i++)
            {
                var t = new Thread(Loop) { IsBackground = true, Name = "thumbnails", Priority = ThreadPriority.BelowNormal };
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
            }
        Work.Add((key, f, size, got, wanted));
        return null;
    }

    private static void Loop()
    {
        foreach (var (key, file, size, got, wanted) in Work.GetConsumingEnumerable())
        {
            try
            {
                if (!wanted()) continue; // scrolled away or the folder was left
                if (!Kept.TryGetValue(key, out var image))
                {
                    image = Make(file, size);
                    if (Kept.TryAdd(key, image)) { Order.Enqueue(key); Interlocked.Add(ref s_bytes, Bytes(image)); }
                    while (Interlocked.Read(ref s_bytes) > MaxBytes && Order.TryDequeue(out var old))
                        if (Kept.TryRemove(old, out var gone)) Interlocked.Add(ref s_bytes, -Bytes(gone));
                }
                if (image is not null) got(image);
            }
            catch (Exception e) { Log.Info($"files: thumbnail failed: {e.GetType().Name}"); } // never the name
        }
    }

    private static long Bytes(ImageSource? i) => i is BitmapSource b ? 4L * b.PixelWidth * b.PixelHeight : 100;

    private static ImageSource? Make(FileEntry f, int size)
    {
        if ((f.OnPhone ? IconNative.GetThumbnailOf(Phones.Item(f.Path), size) : IconNative.GetThumbnail(f.Path, size, f.CloudOnly)) is not var (w, h, bgra)) return null;
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bgra, w * 4);
        b.Freeze();
        return b;
    }

    /// <summary>A photo's size in pixels as it is shown, read from its header; null when it can't be told.</summary>
    public static (int W, int H)? Pixels(FileEntry f)
    {
        if (!f.IsPhoto || f.CloudOnly || f.OnPhone) return null;
        try
        {
            using var s = new FileStream(f.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var frame = BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            var turned = false;
            try { turned = frame.Metadata is BitmapMetadata m && m.GetQuery("System.Photo.Orientation") is ushort o && o >= 5; }
            catch (Exception e) when (e is NotSupportedException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException) { }
            return turned ? (frame.PixelHeight, frame.PixelWidth) : (frame.PixelWidth, frame.PixelHeight);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException
            or ArgumentException or OverflowException or InvalidOperationException or System.Runtime.InteropServices.COMException) { return null; }
    }
}
