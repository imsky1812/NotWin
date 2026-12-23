using System.Runtime.InteropServices;
using NotWin.Core;

namespace NotWin.Native;

/// <summary>
/// The primary monitor as it looks now, laid over itself as a window that lets every click through. Windows does the
/// fading (<see cref="Fade"/>), so nothing is drawn again. The picture stays in memory and goes with the window.
/// </summary>
public sealed class ScreenVeil : IDisposable
{
    private nint _window;

    private ScreenVeil(nint window) => _window = window;

    /// <summary>Null when the screen cannot be read (the lock screen, a permission prompt).</summary>
    public static ScreenVeil? Take()
    {
        nint shot = 0, screen = 0, mem = 0, window = 0;
        try
        {
            (shot, var b) = ScreenCaptureNative.CapturePrimary();
            const uint Popup = 0x80000000, Layered = 0x80000, Through = 0x20, Top = 0x8, Tool = 0x80, NoActivate = 0x08000000;
            window = CreateWindowExW(Layered | Through | Top | Tool | NoActivate, "Static", "NotWin fade", Popup, b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top, 0, 0, 0, 0);
            if (window == 0) return null;
            screen = GetDC(0);
            mem = CreateCompatibleDC(screen);
            var old = SelectObject(mem, shot);
            var (at, size, from) = (new Pair(b.Left, b.Top), new Pair(b.Right - b.Left, b.Bottom - b.Top), new Pair(0, 0));
            var blend = Blend.Of(255);
            var ok = UpdateLayeredWindow(window, screen, ref at, ref size, mem, ref from, 0, ref blend, 2);
            SelectObject(mem, old);
            if (!ok) return null;
            ShowWindow(window, 8 /* SW_SHOWNA */);
            var veil = new ScreenVeil(window);
            window = 0;
            return veil;
        }
        catch (InvalidOperationException) { return null; }
        finally
        {
            if (mem != 0) DeleteDC(mem);
            if (screen != 0) ReleaseDC(0, screen);
            ScreenCaptureNative.Delete(shot);
            if (window != 0) DestroyWindow(window);
        }
    }

    /// <summary>How much of the old picture is still seen, 0 to 1. May be called from any thread.</summary>
    public bool Fade(double seen)
    {
        var blend = Blend.Of((byte)Math.Round(255 * Math.Clamp(seen, 0, 1)));
        return _window != 0 && UpdateLayeredWindow(_window, 0, 0, 0, 0, 0, 0, ref blend, 2);
    }

    /// <summary>On the thread that made it.</summary>
    public void Dispose()
    {
        if (_window != 0) DestroyWindow(_window);
        _window = 0;
    }

    [StructLayout(LayoutKind.Sequential)] private readonly record struct Pair(int X, int Y);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Blend
    {
        public byte Op, Flags, Alpha, Format;
        public static Blend Of(byte alpha) => new() { Alpha = alpha };
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint CreateWindowExW(uint ex, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int how);
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(nint hwnd, nint screen, ref Pair at, ref Pair size, nint dc, ref Pair from, uint key, ref Blend blend, uint flags);
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(nint hwnd, nint screen, nint at, nint size, nint dc, nint from, uint key, ref Blend blend, uint flags);
    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
}
