using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotWin.Native;

namespace NotWin.Theme;

/// <summary>The screen as it is now, blurred and darkened: what lies behind a full-screen panel. The shell draws in software, so a live blur would be too slow.</summary>
internal static class Backdrop
{
    private const int W = 64, H = 40;

    public static ImageSource? Take(double light = 0.4)
    {
        nint small = 0;
        try
        {
            small = ScreenCaptureNative.CaptureSmall(W, H);
            if (small == 0) return null;
            var shot = new FormatConvertedBitmap(Imaging.CreateBitmapSourceFromHBitmap(small, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), PixelFormats.Bgr32, null, 0);
            var px = new byte[W * H * 4];
            shot.CopyPixels(px, W * 4, 0);
            return Make(px, light);
        }
        catch (Exception e) { Log.Error("backdrop failed", e); return null; }
        finally { ScreenCaptureNative.Delete(small); }
    }

    internal static ImageSource Make(byte[] px, double light)
    {
        // Two passes of a 5-wide box: scaled up to the screen this is a wide soft blur.
        for (var pass = 0; pass < 2; pass++) { px = Blur(px, 1, 0); px = Blur(px, 0, 1); }
        for (var i = 0; i < px.Length; i++) px[i] = (byte)(px[i] * light);
        return Look.Freeze(BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgr32, null, px, W * 4));
    }

    private static byte[] Blur(byte[] from, int dx, int dy)
    {
        var to = new byte[from.Length];
        for (var y = 0; y < H; y++)
            for (var x = 0; x < W; x++)
                for (var c = 0; c < 3; c++)
                {
                    var sum = 0;
                    for (var k = -2; k <= 2; k++) sum += from[(Math.Clamp(y + k * dy, 0, H - 1) * W + Math.Clamp(x + k * dx, 0, W - 1)) * 4 + c];
                    to[(y * W + x) * 4 + c] = (byte)(sum / 5);
                }
        return to;
    }
}
