using Windows.Win32;
using Windows.Win32.Foundation;

namespace NotWin.Native;

/// <summary>Bringing a window to the foreground when Windows' foreground lock would refuse a plain SetForegroundWindow.</summary>
public static unsafe class ForegroundNative
{
    /// <summary>
    /// Makes <paramref name="hwnd"/> the foreground window with keyboard focus. Tries SetForegroundWindow first;
    /// if another window still owns the foreground, briefly attaches to that window's input thread (the standard
    /// workaround) and tries again. Returns whether <paramref name="hwnd"/> ended up in front.
    /// </summary>
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint dwProcessId);
    private const uint ASFW_ANY = 0xFFFFFFFF;

    /// <summary>
    /// Waives Windows' foreground lock for the next window that asks (ASFW_ANY). Called just before launching an app:
    /// the launcher/dock is still the foreground process, so it has the right to pass foreground on, and the new
    /// program can then raise its own window in front instead of only flashing in the taskbar.
    /// </summary>
    public static void AllowAnyForeground()
    {
        try { AllowSetForegroundWindow(ASFW_ANY); } catch { /* best effort */ }
    }

    /// <summary>The current foreground window (0 if none).</summary>
    public static nint Current() => (nint)PInvoke.GetForegroundWindow();

    /// <summary>True while <paramref name="hwnd"/> is still a window.</summary>
    public static bool Exists(nint hwnd) => hwnd != 0 && PInvoke.IsWindow(new HWND(hwnd));

    public static bool Activate(nint hwnd)
    {
        var target = new HWND(hwnd);
        PInvoke.SetForegroundWindow(target);
        if (PInvoke.GetForegroundWindow() == target) return true;

        var fg = PInvoke.GetForegroundWindow();
        var fgThread = fg.IsNull ? 0u : PInvoke.GetWindowThreadProcessId(fg, null);
        var ours = PInvoke.GetCurrentThreadId();
        var attached = fgThread != 0 && fgThread != ours && PInvoke.AttachThreadInput(ours, fgThread, true);
        try
        {
            PInvoke.BringWindowToTop(target);
            PInvoke.SetForegroundWindow(target);
            PInvoke.SetFocus(target);
        }
        finally
        {
            if (attached) PInvoke.AttachThreadInput(ours, fgThread, false);
        }
        return PInvoke.GetForegroundWindow() == target;
    }
}
