using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using NotWin.Core;

namespace NotWin.Native;

/// <summary>Told when the user starts and ends moving a window by its title bar. One at a time; create and dispose on a thread with a message loop.</summary>
public sealed unsafe class WindowDragHook : IDisposable
{
    private static Action<nint>? s_start, s_end;
    private readonly nint _hook;
    public bool Installed => _hook != 0;

    public WindowDragHook(Action<nint> start, Action<nint> end)
    {
        (s_start, s_end) = (start, end);
        _hook = SetWinEventHook(0x000A, 0x000B, 0, &Proc, 0, 0, 0x0002); // move or size, start and end; not our own windows
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void Proc(nint hook, uint ev, nint hwnd, int obj, int child, uint thread, uint time)
    {
        if (obj != 0 || hwnd == 0) return;
        try { (ev == 0x000A ? s_start : s_end)?.Invoke(hwnd); } catch { /* never across the native boundary */ }
    }

    public void Dispose()
    {
        if (_hook != 0) UnhookWinEvent(_hook);
        (s_start, s_end) = (null, null);
    }

    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint min, uint max, nint module, delegate* unmanaged[Stdcall]<nint, uint, nint, int, int, uint, uint, void> proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
}

public static unsafe class WindowSnapNative
{
    /// <summary>A normal window that can change its size, held by its title and not by an edge.</summary>
    public static bool IsMoving(nint hwnd, PointI at)
    {
        if ((GetWindowLongPtr(hwnd, -16) & 0x00040000) == 0) return false; // WS_THICKFRAME
        // An edge or a corner answers 10 to 17. A program that is slow to answer is taken as being moved.
        nint hit = 0;
        SendMessageTimeout(hwnd, 0x0084, 0, (at.Y << 16) | (at.X & 0xFFFF), 0x0002, 60, &hit);
        return hit is < 10 or > 17;
    }

    /// <summary>The screen without the bars docked to it.</summary>
    public static RectI WorkArea(PointI at)
    {
        var info = new MonitorInfo { Size = sizeof(MonitorInfo) };
        GetMonitorInfo(MonitorFromPoint(at, 2), &info);
        return info.Work;
    }

    /// <summary>Puts what is seen of the window there: Windows counts an unseen border around most windows too.</summary>
    public static bool Place(nint hwnd, RectI to)
    {
        if (!IsWindow(hwnd)) return false;
        if (IsZoomed(hwnd) || IsIconic(hwnd)) ShowWindow(hwnd, 9);
        var done = false;
        for (var i = 0; i < 2; i++) // on another screen the border has another width: once more from there
        {
            RectI all, seen;
            if (!GetWindowRect(hwnd, &all)) return false;
            if (DwmGetWindowAttribute(hwnd, 9, &seen, sizeof(RectI)) != 0) seen = all;
            var (l, t, r, b) = (to.Left - (seen.Left - all.Left), to.Top - (seen.Top - all.Top), to.Right + (all.Right - seen.Right), to.Bottom + (all.Bottom - seen.Bottom));
            if (done && all == new RectI(l, t, r, b)) return true;
            done = SetWindowPos(hwnd, 0, l, t, r - l, b - t, 0x0004 | 0x0010 | 0x0200); // not its order, not the focus
        }
        return done;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public RectI Screen, Work; public uint Flags; }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] private static extern nint SendMessageTimeout(nint hwnd, uint msg, nint w, nint l, uint flags, uint ms, nint* result);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(PointI p, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(nint monitor, MonitorInfo* info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, RectI* r);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int how);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int which, void* value, int size);
}
