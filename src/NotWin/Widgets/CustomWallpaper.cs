using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NotWin.Widgets;

/// <summary>
/// Turns a picture the user chose into a NotWin wallpaper (user 2026-12-03): the image heavily blurred (decoded tiny,
/// then drawn large), a theme wash over it (darkened for dark mode, lightened for light) so the widgets still read, and
/// the Nothing dot grid laid on top. One file per theme; the generation number in the name beats Windows' path cache.
/// Paths are never logged.
/// </summary>
public static class CustomWallpaper
{
    private const int Width = 1600, Height = 900;

    /// <summary>Writes the blurred, washed, dotted wallpaper for <paramref name="light"/> mode to <paramref name="outPath"/>; false on failure.</summary>
    public static bool Generate(string source, bool light, string outPath)
    {
        try
        {
            var img = DecodeSmall(source, 72); // decoding tiny and drawing large is the blur
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawImage(img, Cover(img.PixelWidth, img.PixelHeight));
                // A wash so the picture never fights the widgets: lift towards white in light mode, sink to black in dark.
                var wash = light ? Color.FromArgb(0x8C, 0xF4, 0xF4, 0xF6) : Color.FromArgb(0x82, 0x08, 0x08, 0x0A);
                dc.DrawRectangle(new SolidColorBrush(wash), null, new Rect(0, 0, Width, Height));
                // The Nothing dot grid: faint dark dots on light, faint light dots on dark.
                var dot = new SolidColorBrush(light ? Color.FromArgb(0x1C, 0x10, 0x10, 0x10) : Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
                dot.Freeze();
                const double step = 22, r = 1.3;
                for (var y = step / 2; y < Height; y += step)
                    for (var x = step / 2; x < Width; x += step)
                        dc.DrawEllipse(dot, null, new Point(x, y), r, r);
            }
            var rendered = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
            rendered.Render(visual);
            Save(Grain(rendered, light), outPath);
            return true;
        }
        catch (Exception e)
        {
            Log.Error("custom wallpaper generation failed", e);
            return false;
        }
    }

    private static BitmapSource DecodeSmall(string source, int width)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri(source);
        image.DecodePixelWidth = width;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        image.EndInit();
        var bgra = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        bgra.Freeze();
        return bgra;
    }

    // The destination rect that makes the (tiny) image cover the whole canvas, keeping its aspect (centre-cropped).
    private static Rect Cover(int iw, int ih)
    {
        if (iw <= 0 || ih <= 0) return new Rect(0, 0, Width, Height);
        var scale = Math.Max(Width / (double)iw, Height / (double)ih);
        double w = iw * scale, h = ih * scale;
        return new Rect((Width - w) / 2, (Height - h) / 2, w, h);
    }

    private static BitmapSource Grain(BitmapSource image, bool light)
    {
        var px = new byte[Width * Height * 4];
        image.CopyPixels(px, Width * 4, 0);
        var rng = new Random(7);
        var amp = light ? 3.0 : 2.6;
        for (var i = 0; i < px.Length; i += 4)
        {
            var n = (int)Math.Round((rng.NextDouble() + rng.NextDouble() - 1) * amp * 1.7);
            px[i] = Clamp(px[i] + n);
            px[i + 1] = Clamp(px[i + 1] + n);
            px[i + 2] = Clamp(px[i + 2] + n);
        }
        var result = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Pbgra32, null, px, Width * 4);
        result.Freeze();
        return result;
    }

    private static byte Clamp(int v) => (byte)Math.Clamp(v, 0, 255);

    private static void Save(BitmapSource image, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var f = File.Create(path);
        encoder.Save(f);
    }
}
