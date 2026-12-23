using NotWin.Core.Tools;

namespace NotWin.Core.Viewer;

/// <summary>What the photo editor's sliders say, each from -1 to 1 (Shade from 0).</summary>
public sealed record Tone(double Light = 0, double Contrast = 0, double Colour = 0, double Warmth = 0, double Shade = 0, string Look = "")
{
    public static IReadOnlyList<string> Looks { get; } = ["", "Mono", "Warm", "Cool", "Faded", "Punch"];
    public bool IsPlain => this == new Tone();

    /// <summary>Changes the pixels in place: 4 bytes each, blue, green, red and one that stays.</summary>
    public void Apply(byte[] px, int width, int height)
    {
        var (light, contrast, colour, warmth, lift) = (Light, Contrast, Colour, Warmth, 0.0);
        switch (Look)
        {
            case "Mono": colour = -1; contrast += 0.15; break;
            case "Warm": warmth += 0.5; colour += 0.08; break;
            case "Cool": warmth -= 0.5; break;
            case "Faded": lift = 0.11; colour -= 0.25; break;
            case "Punch": contrast += 0.25; colour += 0.3; break;
        }
        byte[] Table(double gain)
        {
            var t = new byte[256];
            for (var i = 0; i < 256; i++)
            {
                var v = Math.Pow(i / 255.0, Math.Pow(2, -light));
                v = ((v - 0.5) * (contrast >= 0 ? 1 + contrast * 1.2 : 1 + contrast * 0.75) + 0.5) * gain;
                t[i] = (byte)Math.Clamp((lift + v * (1 - lift * 1.6)) * 255 + 0.5, 0, 255);
            }
            return t;
        }
        var (blue, green, red) = (Table(1 - warmth * 0.18), Table(1), Table(1 + warmth * 0.18));
        var rich = Math.Max(0, 1 + colour);
        double cx = (width - 1) / 2.0, cy = (height - 1) / 2.0, far = Math.Max(1, cx * cx + cy * cy);
        Parallel.For(0, height, y =>
        {
            var i = y * width * 4;
            for (var x = 0; x < width; x++, i += 4)
            {
                double b = blue[px[i]], g = green[px[i + 1]], r = red[px[i + 2]];
                if (rich != 1)
                {
                    var grey = 0.114 * b + 0.587 * g + 0.299 * r;
                    (b, g, r) = (grey + (b - grey) * rich, grey + (g - grey) * rich, grey + (r - grey) * rich);
                }
                if (Shade > 0)
                {
                    var d = ((x - cx) * (x - cx) + (y - cy) * (y - cy)) / far;
                    var k = 1 - Shade * d * d;
                    (b, g, r) = (b * k, g * k, r * k);
                }
                (px[i], px[i + 1], px[i + 2]) = ((byte)Math.Clamp(b + 0.5, 0, 255), (byte)Math.Clamp(g + 0.5, 0, 255), (byte)Math.Clamp(r + 0.5, 0, 255));
            }
        });
    }
}

public static class PhotoMath
{
    /// <summary>How much larger a picture turned by a few degrees must be drawn to leave no empty corner.</summary>
    public static double Cover(double width, double height, double degrees)
    {
        var a = Math.Abs(degrees) * Math.PI / 180;
        return Math.Cos(a) + Math.Max(width / height, height / width) * Math.Sin(a);
    }

    /// <summary>The part to keep, given the wanted shape (width / height); the edge opposite the pulled one stays.</summary>
    public static RectI Shape(RectI r, Grip g, double ratio, RectI all)
    {
        double w = r.Right - r.Left, h = r.Bottom - r.Top;
        if (g is Grip.Top or Grip.Bottom) w = h * ratio;
        else if (g == Grip.Inside || w / h > ratio) { if (g is Grip.Left or Grip.Right) h = w / ratio; else w = h * ratio; }
        else h = w / ratio;
        bool fromRight = g.HasFlag(Grip.Left), fromBottom = g.HasFlag(Grip.Top);
        var k = Math.Min(1, Math.Min((fromRight ? r.Right - all.Left : all.Right - r.Left) / w, (fromBottom ? r.Bottom - all.Top : all.Bottom - r.Top) / h));
        int nw = Math.Max(1, (int)Math.Round(w * k)), nh = Math.Max(1, (int)Math.Round(h * k));
        var left = fromRight ? r.Right - nw : r.Left;
        var top = fromBottom ? r.Bottom - nh : r.Top;
        return new(left, top, left + nw, top + nh);
    }

    /// <summary>The largest part of that shape, in the middle.</summary>
    public static RectI Largest(int width, int height, double ratio)
    {
        var (w, h) = width / (double)height > ratio ? (height * ratio, (double)height) : (width, width / ratio);
        int nw = (int)Math.Round(w), nh = (int)Math.Round(h), x = (width - nw) / 2, y = (height - nh) / 2;
        return new(x, y, x + nw, y + nh);
    }

    /// <summary>A photo's orientation number (1 to 8) after one more quarter turn to the right.</summary>
    public static int TurnRight(int orientation) => orientation switch { 1 => 6, 6 => 3, 3 => 8, 8 => 1, 2 => 7, 7 => 4, 4 => 5, 5 => 2, _ => 6 };
}
