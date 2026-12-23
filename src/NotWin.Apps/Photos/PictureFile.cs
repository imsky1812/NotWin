using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotWin.Core.Viewer;

namespace NotWin.Apps.Photos;

/// <summary>A photo read for showing: upright, one unit a pixel.</summary>
/// <param name="Shrunk">Too large to hold whole; it can be seen but not edited.</param>
internal sealed record Shot(BitmapSource Image, int Width, int Height, bool Shrunk, DateTime? Taken, IReadOnlyList<(string Name, string Value)> Facts);

/// <summary>Reading, turning and saving photo files. Names are never logged.</summary>
internal static class PictureFile
{
    private const long MostPixels = 110_000_000;

    private static bool Expected(Exception e) => e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or OverflowException
        or InvalidOperationException or System.Runtime.InteropServices.COMException or OutOfMemoryException;

    /// <summary>Null when Windows can't read it.</summary>
    public static Shot? Read(string path)
    {
        try
        {
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var d = BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            var f = d is IconBitmapDecoder ? d.Frames.OrderByDescending(x => (long)x.PixelWidth * x.PixelHeight + x.Format.BitsPerPixel).First() : d.Frames[0];
            var meta = f.Metadata as BitmapMetadata;
            var o = Ask(meta, "System.Photo.Orientation") is ushort v ? v : 1;
            BitmapSource image = f;
            var shrunk = (long)f.PixelWidth * f.PixelHeight > MostPixels;
            if (shrunk) { var k = Math.Sqrt(MostPixels / 2.0 / ((double)f.PixelWidth * f.PixelHeight)); image = new TransformedBitmap(f, new ScaleTransform(k, k)); }
            image = Whole(o == 1 ? image : new TransformedBitmap(image, Upright(o)));
            var (w, h) = o >= 5 ? (f.PixelHeight, f.PixelWidth) : (f.PixelWidth, f.PixelHeight);
            var taken = Ask(meta, "System.Photo.DateTaken") is System.Runtime.InteropServices.ComTypes.FILETIME t ? DateTime.FromFileTime(((long)t.dwHighDateTime << 32) | (uint)t.dwLowDateTime) : Date(meta);
            return new(image, w, h, shrunk, taken, FactsOf(meta, w, h));
        }
        catch (Exception e) when (Expected(e)) { return null; }
    }

    private static DateTime? Date(BitmapMetadata? m)
    {
        try { return DateTime.TryParse(m?.DateTaken, CultureInfo.CurrentCulture, out var d) ? d : null; }
        catch (Exception e) when (Expected(e)) { return null; }
    }

    private static object? Ask(BitmapMetadata? m, string what)
    {
        try { return m?.GetQuery(what); }
        catch (Exception e) when (Expected(e)) { return null; }
    }

    private static List<(string, string)> FactsOf(BitmapMetadata? m, int w, int h)
    {
        var all = new List<(string, string)> { ("Picture", $"{w} x {h}, {w * (double)h / 1e6:0.0} MP") };
        void Add(string name, string? value) { if (!string.IsNullOrWhiteSpace(value)) all.Add((name, value.Trim())); }
        string? Text(string q) => Ask(m, q)?.ToString();
        double? Number(string q) { try { return Ask(m, q) is { } x and not Array ? Convert.ToDouble(x, CultureInfo.InvariantCulture) : null; } catch (Exception e) when (e is InvalidCastException or FormatException) { return null; } }
        Add("Camera", string.Join(" ", new[] { Text("System.Photo.CameraManufacturer"), Text("System.Photo.CameraModel") }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()).Distinct()));
        if (Number("System.Photo.ExposureTime") is > 0 and var t) Add("Exposure", t < 0.5 ? $"1/{1 / t:0} s" : $"{t:0.#} s");
        if (Number("System.Photo.FNumber") is > 0 and var a) Add("Aperture", $"f/{a:0.#}");
        if (Number("System.Photo.ISOSpeed") is > 0 and var i) Add("ISO", $"{i:0}");
        if (Number("System.Photo.FocalLength") is > 0 and var l) Add("Lens", $"{l:0.#} mm");
        return all;
    }

    private static Transform Upright(int o)
    {
        var g = new TransformGroup();
        if (o is 2 or 4 or 5 or 7) g.Children.Add(new ScaleTransform(-1, 1));
        g.Children.Add(new RotateTransform(o switch { 3 or 4 => 180, 6 or 7 => 90, 5 or 8 => 270, _ => 0 }));
        g.Freeze();
        return g;
    }

    /// <summary>Read into memory, at one unit a pixel whatever the file says about its print size.</summary>
    public static BitmapSource Whole(BitmapSource b)
    {
        if (b.Format != PixelFormats.Bgra32) b = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
        var px = Pixels(b);
        return From(px, b.PixelWidth, b.PixelHeight);
    }

    public static byte[] Pixels(BitmapSource b)
    {
        if (b.Format != PixelFormats.Bgra32) b = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
        var px = new byte[checked(b.PixelWidth * b.PixelHeight * 4)];
        b.CopyPixels(px, b.PixelWidth * 4, 0);
        return px;
    }

    public static BitmapSource From(byte[] px, int w, int h)
    {
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        b.Freeze();
        return b;
    }

    public static BitmapSource Toned(BitmapSource b, Tone t)
    {
        var px = Pixels(b);
        t.Apply(px, b.PixelWidth, b.PixelHeight);
        return From(px, b.PixelWidth, b.PixelHeight);
    }

    public static BitmapSource Turned(BitmapSource b, double quarter, bool flip)
    {
        var g = new TransformGroup { Children = { new ScaleTransform(flip ? -1 : 1, 1), new RotateTransform(quarter) } };
        return Whole(new TransformedBitmap(b, g));
    }

    public static BitmapSource Sized(BitmapSource b, int longest)
    {
        var k = longest / (double)Math.Max(b.PixelWidth, b.PixelHeight);
        return k == 1 ? b : Whole(new TransformedBitmap(b, new ScaleTransform(k, k)));
    }

    /// <summary>Straightened by a few degrees and cut to a part.</summary>
    public static BitmapSource Cut(BitmapSource b, double degrees, Int32Rect part)
    {
        if (degrees == 0) return Whole(new CroppedBitmap(b, part));
        double w = b.PixelWidth, h = b.PixelHeight, k = PhotoMath.Cover(w, h, degrees);
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var dc = v.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(-part.X, -part.Y));
            dc.PushTransform(new RotateTransform(degrees, w / 2, h / 2));
            dc.PushTransform(new ScaleTransform(k, k, w / 2, h / 2));
            dc.DrawImage(b, new Rect(0, 0, w, h));
        }
        var r = new RenderTargetBitmap(part.Width, part.Height, 96, 96, PixelFormats.Pbgra32);
        r.Render(v);
        return Whole(r);
    }

    /// <summary>Whether this kind of file can be written; others are saved as a new JPG or PNG.</summary>
    public static bool CanWrite(string path) => Encoder(path) is not null;

    private static BitmapEncoder? Encoder(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" or ".jfif" => new JpegBitmapEncoder { QualityLevel = 94 },
        ".png" => new PngBitmapEncoder(),
        ".bmp" => new BmpBitmapEncoder(),
        ".tif" or ".tiff" => new TiffBitmapEncoder(),
        _ => null,
    };

    /// <summary>Writes the picture; the old file is only replaced once the new one is whole. A JPG keeps what it knows (date, camera, place) from <paramref name="like"/>.</summary>
    public static bool Save(BitmapSource image, string path, string? like)
    {
        if (Encoder(path) is not { } e) return false;
        try
        {
            BitmapMetadata? meta = null;
            if (e is JpegBitmapEncoder && like is not null && File.Exists(like) && Path.GetExtension(like).ToLowerInvariant() is ".jpg" or ".jpeg" or ".jfif")
                try
                {
                    using var s = File.OpenRead(like);
                    meta = (BitmapDecoder.Create(s, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0].Metadata as BitmapMetadata)?.Clone();
                    if (Ask(meta, "System.Photo.Orientation") is not null) meta!.SetQuery("System.Photo.Orientation", (ushort)1);
                }
                catch (Exception x) when (Expected(x)) { meta = null; }
            // A JPG has no see-through parts: they become white, not black.
            var flat = e is JpegBitmapEncoder ? Flat(image) : image;
            e.Frames.Add(BitmapFrame.Create(flat, null, meta, null));
            using var memory = new MemoryStream();
            e.Save(memory);
            Replace(path, memory.ToArray());
            return true;
        }
        catch (Exception x) when (Expected(x)) { Log.Info($"photos: saving failed: {x.GetType().Name}"); return false; }
    }

    private static BitmapSource Flat(BitmapSource b)
    {
        var px = Pixels(b);
        Parallel.For(0, b.PixelHeight, y =>
        {
            for (int i = y * b.PixelWidth * 4, end = i + b.PixelWidth * 4; i < end; i += 4)
            {
                int a = px[i + 3];
                if (a == 255) continue;
                for (var c = 0; c < 3; c++) px[i + c] = (byte)((px[i + c] * a + 255 * (255 - a)) / 255);
                px[i + 3] = 255;
            }
        });
        return new FormatConvertedBitmap(From(px, b.PixelWidth, b.PixelHeight), PixelFormats.Bgr24, null, 0);
    }

    private static void Replace(string path, byte[] bytes)
    {
        var temp = path + ".notwin-tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            if (File.Exists(path)) File.Replace(temp, path, null, true); else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    /// <summary>A quarter turn to the right, kept in the file. A photo with an orientation number loses nothing: only the number changes.</summary>
    public static async Task<bool> Turn(string path)
    {
        try
        {
            var kind = Path.GetExtension(path).ToLowerInvariant();
            if (kind is not (".jpg" or ".jpeg" or ".jfif" or ".tif" or ".tiff")) return CanWrite(path) && await Task.Run(() => Read(path) is { Shrunk: false } s && Save(Turned(s.Image, 90, false), path, null));
            var bytes = await File.ReadAllBytesAsync(path);
            using var from = new MemoryStream(bytes);
            var d = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(from.AsRandomAccessStream());
            var now = 1;
            try { if ((await d.BitmapProperties.GetPropertiesAsync(["System.Photo.Orientation"])).TryGetValue("System.Photo.Orientation", out var o)) now = Convert.ToInt32(o.Value, CultureInfo.InvariantCulture); }
            catch (Exception e) when (Expected(e)) { } // no such number in it yet
            using var to = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            var w = await Windows.Graphics.Imaging.BitmapEncoder.CreateForTranscodingAsync(to, d);
            await w.BitmapProperties.SetPropertiesAsync([new("System.Photo.Orientation", new Windows.Graphics.Imaging.BitmapTypedValue((ushort)PhotoMath.TurnRight(now), Windows.Foundation.PropertyType.UInt16))]);
            await w.FlushAsync();
            to.Seek(0);
            using var done = new MemoryStream();
            await to.AsStreamForRead().CopyToAsync(done);
            Replace(path, done.ToArray());
            return true;
        }
        catch (Exception e) when (Expected(e) || e is System.Runtime.InteropServices.COMException) { Log.Info($"photos: turning failed: {e.GetType().Name}"); return false; }
    }
}

/// <summary>Plays a moving GIF on an image, one step at a time; a file with one picture stays still.</summary>
internal sealed class GifPlayer
{
    private readonly BitmapDecoder _file;
    private readonly System.Windows.Controls.Image _on;
    private readonly System.Windows.Threading.DispatcherTimer _timer;
    private readonly int _w, _h;
    private BitmapSource? _under;
    private int _at;

    private GifPlayer(BitmapDecoder file, int w, int h, System.Windows.Controls.Image on)
    {
        (_file, _w, _h, _on) = (file, w, h, on);
        _timer = new(System.Windows.Threading.DispatcherPriority.Render, on.Dispatcher);
        _timer.Tick += (_, _) => Next();
        Next();
        _timer.Start();
    }

    public static GifPlayer? Start(string path, System.Windows.Controls.Image on)
    {
        try
        {
            var d = BitmapDecoder.Create(new MemoryStream(File.ReadAllBytes(path)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            if (d.Frames.Count < 2) return null;
            return new(d, Number(d.Metadata, "/logscrdesc/Width", d.Frames[0].PixelWidth), Number(d.Metadata, "/logscrdesc/Height", d.Frames[0].PixelHeight), on);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException) { return null; }
    }

    public void Stop() => _timer.Stop();

    private static int Number(ImageMetadata? m, string what, int other)
    {
        try { return (m as BitmapMetadata)?.GetQuery(what) is { } v ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : other; }
        catch (Exception e) when (e is NotSupportedException or ArgumentException or InvalidOperationException) { return other; }
    }

    private void Next()
    {
        var f = _file.Frames[_at];
        if (_at == 0) _under = null;
        var place = new Rect(Number(f.Metadata, "/imgdesc/Left", 0), Number(f.Metadata, "/imgdesc/Top", 0), f.PixelWidth, f.PixelHeight);
        var all = new Rect(0, 0, _w, _h);
        BitmapSource Draw(Action<DrawingContext> what)
        {
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen()) what(dc);
            var r = new RenderTargetBitmap(_w, _h, 96, 96, PixelFormats.Pbgra32);
            r.Render(v);
            r.Freeze();
            return r;
        }
        var before = _under;
        var shown = Draw(dc => { if (before is not null) dc.DrawImage(before, all); dc.DrawImage(f, place); });
        _on.Source = shown;
        _under = Number(f.Metadata, "/grctlext/Disposal", 0) switch
        {
            2 => Draw(dc => { dc.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(all), new RectangleGeometry(place))); dc.DrawImage(shown, all); }),
            3 => before,
            _ => shown,
        };
        var wait = Number(f.Metadata, "/grctlext/Delay", 10);
        _timer.Interval = TimeSpan.FromMilliseconds(wait < 2 ? 100 : wait * 10); // browsers read "no wait" as a tenth of a second too
        _at = (_at + 1) % _file.Frames.Count;
    }
}
