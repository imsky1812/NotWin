using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotWin.Widgets;

namespace NotWin.Tests;

/// <summary>The blurred wallpaper is smooth: no blocks from the enlarged thumbnail (user 2026-12-22).</summary>
public sealed class CustomWallpaperTests
{
    [Fact]
    public void Blur_LeavesNoStaircaseAlongADiagonalEdge()
    {
        const int w = 1600, h = 900;
        var dir = Directory.CreateTempSubdirectory("nw-wall").FullName;
        try
        {
            var src = Path.Combine(dir, "in.png");
            var px = new byte[w * h * 4];
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    var i = (y * w + x) * 4;
                    px[i] = px[i + 1] = px[i + 2] = (byte)(x - y > 350 ? 255 : 0);
                    px[i + 3] = 255;
                }
            using (var f = File.Create(src))
            {
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4)));
                enc.Save(f);
            }

            var outPath = Path.Combine(dir, "sub", "out.png");
            Assert.True(CustomWallpaper.Generate(src, light: false, outPath));

            using var s = File.OpenRead(outPath);
            var img = new FormatConvertedBitmap(BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgra32, null, 0);
            Assert.Equal((w, h), (img.PixelWidth, img.PixelHeight));
            var o = new byte[w * h * 4];
            img.CopyPixels(o, w * 4, 0);
            // Along the edge a true blur has one brightness; blocks make it swing. 9x9 means drown the grain and the dots.
            double Mean(int cx, int cy)
            {
                double sum = 0;
                for (var y = cy - 4; y <= cy + 4; y++) for (var x = cx - 4; x <= cx + 4; x++) sum += o[(y * w + x) * 4 + 1];
                return sum / 81;
            }
            var along = Enumerable.Range(0, 80).Select(k => Mean(450 + k * 9, 100 + k * 9)).ToList();
            Assert.InRange(along.Max() - along.Min(), 0, 6);
            // And it is a blur: 12 px either side of the edge is neither side's full brightness.
            Assert.InRange(Mean(812, 450), 20, 110);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
