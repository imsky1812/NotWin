using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;

namespace NotWin.Native;

/// <summary>Shell icon extraction: IShellItemImageFactory for a file path or a shell:AppsFolder AUMID item.</summary>
public static unsafe class IconNative
{
    /// <summary>
    /// The item's icon as a square 32-bit top-down BGRA image (straight, non-premultiplied alpha, as measured on this machine),
    /// or null if the shell cannot resolve it. <paramref name="parsingName"/> is a path or "shell:AppsFolder\AUMID".
    /// </summary>
    public static (int Size, byte[] Bgra)? GetIcon(string parsingName, int size) =>
        // SIIGBF_BIGGERSIZEOK (0x1) | SIIGBF_ICONONLY (0x4)
        Get(parsingName, size, 0x5) is var (w, h, bgra) ? (Math.Max(w, h), w == h ? bgra : Pad(bgra, w, h)) : null;

    /// <summary>
    /// A file's picture as Explorer would show it, in its own shape; null when it has none (never its type's icon).
    /// <paramref name="cachedOnly"/>: only one Windows has already, so a file that lives in the cloud is not downloaded.
    /// </summary>
    public static (int Width, int Height, byte[] Bgra)? GetThumbnail(string path, int size, bool cachedOnly = false) =>
        // SIIGBF_THUMBNAILONLY (0x8) | SIIGBF_INCACHEONLY (0x10)
        Get(path, size, cachedOnly ? 0x18 : 0x8, askGdi: true);

    /// <summary>The same for a shell item without a path (a photo on a phone).</summary>
    public static (int Width, int Height, byte[] Bgra)? GetThumbnailOf(object shellItem, int size)
    {
        var unknown = System.Runtime.InteropServices.Marshal.GetIUnknownForObject(shellItem);
        try
        {
            return System.Runtime.InteropServices.Marshal.QueryInterface(unknown, IShellItemImageFactory.IID_Guid, out var raw) < 0 ? null : Draw((IShellItemImageFactory*)raw, size, 0x8, true);
        }
        finally { System.Runtime.InteropServices.Marshal.Release(unknown); }
    }

    private static (int Width, int Height, byte[] Bgra)? Get(string parsingName, int size, int flags, bool askGdi = false)
    {
        var iid = IShellItemImageFactory.IID_Guid;
        void* raw;
        try
        {
            fixed (char* name = parsingName)
                if (PInvoke.SHCreateItemFromParsingName(name, null, &iid, &raw).Failed || raw is null) return null;
        }
        catch { return null; }

        return Draw((IShellItemImageFactory*)raw, size, flags, askGdi);
    }

    // Releases the factory.
    private static (int Width, int Height, byte[] Bgra)? Draw(IShellItemImageFactory* factory, int size, int flags, bool askGdi)
    {
        HBITMAP hbm = default;
        try
        {
            factory->GetImage(new SIZE { cx = size, cy = size }, (SIIGBF)flags, &hbm);
            if (hbm.IsNull) return null;

            DIBSECTION ds;
            if (PInvoke.GetObject(hbm, sizeof(DIBSECTION), &ds) == 0 || ds.dsBm.bmBits is null || ds.dsBm.bmBitsPixel != 32)
                return null;
            int w = ds.dsBm.bmWidth, h = ds.dsBm.bmHeight;
            if (w <= 0 || h <= 0) return null;
            var stride = w * 4;
            // The header of a thumbnail says "bottom row first" even when it isn't; GDI knows how the bitmap really lies.
            if (askGdi) return Rows(hbm, w, h) is { } rows ? (w, h, rows) : null;
            var src = new ReadOnlySpan<byte>(ds.dsBm.bmBits, ds.dsBm.bmWidthBytes * h);
            var dst = new byte[stride * h];
            var bottomUp = ds.dsBmih.biHeight > 0;
            for (var y = 0; y < h; y++)
            {
                var from = (bottomUp ? h - 1 - y : y) * ds.dsBm.bmWidthBytes;
                src.Slice(from, stride).CopyTo(dst.AsSpan(y * stride, stride));
            }
            return (w, h, dst);
        }
        catch { return null; }
        finally
        {
            if (!hbm.IsNull) PInvoke.DeleteObject(hbm);
            factory->Release();
        }
    }

    private static byte[]? Rows(HBITMAP bitmap, int w, int h)
    {
        var header = stackalloc int[12]; // BITMAPINFOHEADER, and room for the masks
        new Span<int>(header, 12).Clear();
        (header[0], header[1], header[2], header[3]) = (40, w, -h, 1 | 32 << 16); // minus: top row first
        var rows = new byte[w * h * 4];
        var dc = CreateCompatibleDC(0);
        try
        {
            fixed (byte* to = rows) return GetDIBits(dc, (nint)bitmap.Value, 0, (uint)h, to, header, 0) == h ? rows : null;
        }
        finally { DeleteDC(dc); }
    }

    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern int DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, void* bits, void* info, uint usage);

    // Non-square results are rare; letterbox into a square so the consumer only handles one shape.
    private static byte[] Pad(byte[] src, int w, int h)
    {
        var n = Math.Max(w, h);
        var dst = new byte[n * n * 4];
        var ox = (n - w) / 2; var oy = (n - h) / 2;
        for (var y = 0; y < h; y++)
            Buffer.BlockCopy(src, y * w * 4, dst, ((y + oy) * n + ox) * 4, w * 4);
        return dst;
    }
}
