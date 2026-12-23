using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using NotWin.Core.Viewer;
using Windows.Foundation;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace NotWin.Apps.Photos;

/// <summary>Cuts a part out of a video with what Windows has for it, into a new MP4. The original is only read.</summary>
internal static class VideoCut
{
    /// <summary>Small pictures from along the video; empty when Windows can't read it.</summary>
    public static async Task<List<BitmapSource>> Pictures(string path, int count, int height)
    {
        var list = new List<BitmapSource>();
        try
        {
            var clip = await MediaClip.CreateFromFileAsync(await StorageFile.GetFileFromPathAsync(path));
            var all = new MediaComposition { Clips = { clip } };
            var times = Enumerable.Range(0, count).Select(i => TimeSpan.FromTicks((long)(clip.OriginalDuration.Ticks * (i + 0.5) / count)));
            foreach (var p in await all.GetThumbnailsAsync(times, 0, height, VideoFramePrecision.NearestKeyFrame))
            {
                using var s = p.AsStreamForRead();
                var b = new BitmapImage();
                b.BeginInit();
                (b.CacheOption, b.StreamSource) = (BitmapCacheOption.OnLoad, s);
                b.EndInit();
                b.Freeze();
                list.Add(b);
            }
        }
        catch (Exception e) when (Expected(e)) { Log.Info($"photos: no pictures along a video ({e.GetType().Name} 0x{e.HResult:X8})"); }
        return list;
    }

    /// <summary>True: saved. Stopped or failed, nothing is left behind.</summary>
    public static async Task<bool> Save(string path, TrimRange part, bool sound, string to, Action<double> progress, CancellationToken stop)
    {
        var temp = Path.Combine(Path.GetDirectoryName(to)!, Path.GetFileNameWithoutExtension(to) + "." + Guid.NewGuid().ToString("N")[..8] + ".part.mp4");
        try
        {
            var from = await StorageFile.GetFileFromPathAsync(path);
            var clip = await MediaClip.CreateFromFileAsync(from);
            clip.TrimTimeFromStart = TimeSpan.FromSeconds(part.Start);
            var end = clip.OriginalDuration - TimeSpan.FromSeconds(part.End);
            clip.TrimTimeFromEnd = part.End >= part.Length - 0.001 || end < TimeSpan.Zero ? TimeSpan.Zero : end;
            if (!sound) clip.Volume = 0;
            var profile = await Like(from, clip);
            if (!sound) profile.Audio = null;
            await File.Create(temp).DisposeAsync();
            var work = new MediaComposition { Clips = { clip } }.RenderToFileAsync(await StorageFile.GetFileFromPathAsync(temp), MediaTrimmingPreference.Precise, profile);
            work.Progress = (_, p) => progress(p / 100);
            using (stop.Register(work.Cancel))
                if (await work != TranscodeFailureReason.None) return false;
            stop.ThrowIfCancellationRequested();
            File.Move(temp, to, true);
            return true;
        }
        catch (OperationCanceledException) { return false; }
        catch (Exception e) when (Expected(e)) { Log.Info($"photos: a video could not be cut ({e.GetType().Name} 0x{e.HResult:X8})"); return false; }
        finally
        {
            try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    // As sharp and as smooth as it was. MP4 with H.264 plays everywhere, whatever the original is.
    private static async Task<MediaEncodingProfile> Like(StorageFile from, MediaClip clip)
    {
        var v = clip.GetVideoEncodingProperties();
        var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
        var (w, h) = (v.Width, v.Height);
        if (v.Properties.TryGetValue(new Guid("c380465d-2271-428c-9b83-ecea3b4a85c1"), out var turned) && turned is uint and (90 or 270)) (w, h) = (h, w); // a phone held upright
        (profile.Video.Width, profile.Video.Height) = (Math.Max(2, w & ~1u), Math.Max(2, h & ~1u));
        if (v.FrameRate is { Numerator: > 0, Denominator: > 0 } f && (double)f.Numerator / f.Denominator is >= 1 and <= 240) (profile.Video.FrameRate.Numerator, profile.Video.FrameRate.Denominator) = (f.Numerator, f.Denominator);
        var rate = (double)profile.Video.FrameRate.Numerator / Math.Max(1, profile.Video.FrameRate.Denominator);
        var fine = Math.Clamp(profile.Video.Width * profile.Video.Height * rate * 0.12, 600_000, 80_000_000);
        // Never coarser than the original: its own rate, with a little to spare for writing it again.
        profile.Video.Bitrate = (uint)(v.Subtype.Equals("H264", StringComparison.OrdinalIgnoreCase) && v.Bitrate > 0 ? Math.Clamp(v.Bitrate * 1.15, 300_000, 120_000_000) : fine);
        try { if ((await MediaEncodingProfile.CreateFromFileAsync(from)).Audio is null) profile.Audio = null; }
        catch (Exception e) when (Expected(e)) { }
        return profile;
    }

    private static bool Expected(Exception e) => e is COMException or IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or InvalidCastException;
}
