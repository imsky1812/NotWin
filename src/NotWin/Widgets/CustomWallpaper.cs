using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NotWin.Widgets;

/// <summary>
/// Turns a picture the user chose into a NotWin wallpaper (user 2026-12-03): the image softly blurred (a Gaussian
/// on a small copy, then drawn large), a theme wash over it (darkened for dark mode, lightened for light) so the widgets still read, and
/// the Nothing dot grid laid on top. One file per theme; the generation number in the name beats Windows' path cache.
/// Paths are never logged.
/// </summary>
public static class CustomWallpaper
{
    // The blur works on a copy this wide: fine enough that enlarging it leaves no blocks (user 2026-12-22).
    private const int BlurWidth = 400;
    private const double BlurSigma = 4.5;

    /// <summary>Writes the blurred, washed, dotted wallpaper for <paramref name="light"/> mode to <paramref name="outPath"/>; false on failure.</summary>
    /// <param name="width">The screen's size in pixels, so Windows does not rescale the dots.</param>
    public static bool Generate(string source, bool light, string outPath, int width = 1600, int height = 900)
    {
        try
        {
            var img = Blur(DecodeSmall(source, BlurWidth), width, height);
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var dc = visual.RenderOpen())
            {
                dc.DrawImage(img, new Rect(0, 0, width, height));
                // A wash so the picture never fights the widgets: lift towards white in light mode, sink to black in dark.
                var wash = light ? Color.FromArgb(0x8C, 0xF4, 0xF4, 0xF6) : Color.FromArgb(0x82, 0x08, 0x08, 0x0A);
                dc.DrawRectangle(new SolidColorBrush(wash), null, new Rect(0, 0, width, height));
                // The Nothing dot grid: faint dark dots on light, faint light dots on dark.
                var dot = new SolidColorBrush(light ? Color.FromArgb(0x1C, 0x10, 0x10, 0x10) : Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
                dot.Freeze();
                var scale = width / 1600.0;
                double step = 22 * scale, r = 1.3 * scale;
                for (var y = step / 2; y < height; y += step)
                    for (var x = step / 2; x < width; x += step)
                        dc.DrawEllipse(dot, null, new Point(x, y), r, r);
            }
            var rendered = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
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

    // Crops to the screen's shape (centred, as Windows' "Fill" does), then blurs: three box passes each way are a Gaussian
    // to the eye. The edge pixels repeat outwards, so the borders do not darken.
    private static BitmapSource Blur(BitmapSource image, int width, int height)
    {
        int iw = image.PixelWidth, ih = image.PixelHeight;
        var cover = Math.Max(width / (double)iw, height / (double)ih);
        int w = Math.Clamp((int)Math.Round(width / cover), 1, iw), h = Math.Clamp((int)Math.Round(height / cover), 1, ih);
        var px = new byte[w * h * 4];
        image.CopyPixels(new Int32Rect((iw - w) / 2, (ih - h) / 2, w, h), px, w * 4, 0);
        // The same softness on screen whichever side was cropped; three boxes of this radius add up to the sigma.
        var sigma = BlurSigma * w / BlurWidth;
        var radius = Math.Max(1, (int)Math.Round((Math.Sqrt(4 * sigma * sigma + 1) - 1) / 2));
        var a = Array.ConvertAll(px, v => (float)v);
        var b = new float[a.Length];
        for (var pass = 0; pass < 3; pass++)
        {
            Box(a, b, w, h, 4, w * 4, radius);
            Box(b, a, h, w, w * 4, 4, radius);
        }
        for (var i = 0; i < px.Length; i++) px[i] = Clamp((int)Math.Round(a[i]));
        var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, w * 4);
        result.Freeze();
        return result;
    }

    // A running mean along each line: n pixels, step apart; the lines are stride apart.
    private static void Box(float[] from, float[] to, int n, int lines, int step, int stride, int radius)
    {
        for (var line = 0; line < lines; line++)
            for (var c = 0; c < 4; c++)
            {
                var at = line * stride + c;
                double sum = 0;
                for (var k = -radius; k <= radius; k++) sum += from[at + Math.Clamp(k, 0, n - 1) * step];
                for (var k = 0; k < n; k++)
                {
                    to[at + k * step] = (float)(sum / (2 * radius + 1));
                    sum += from[at + Math.Min(k + radius + 1, n - 1) * step] - from[at + Math.Max(k - radius, 0) * step];
                }
            }
    }

    private static BitmapSource Grain(BitmapSource image, bool light)
    {
        int width = image.PixelWidth, height = image.PixelHeight;
        var px = new byte[width * height * 4];
        image.CopyPixels(px, width * 4, 0);
        var rng = new Random(7);
        var amp = light ? 3.0 : 2.6;
        for (var i = 0; i < px.Length; i += 4)
        {
            var n = (int)Math.Round((rng.NextDouble() + rng.NextDouble() - 1) * amp * 1.7);
            px[i] = Clamp(px[i] + n);
            px[i + 1] = Clamp(px[i + 1] + n);
            px[i + 2] = Clamp(px[i + 2] + n);
        }
        var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, px, width * 4);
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
