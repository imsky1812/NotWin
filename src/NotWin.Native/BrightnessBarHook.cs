using System.Runtime.InteropServices;

namespace NotWin.Native;

/// <summary>What Explorer's bar above the taskbar shows, told by its size.</summary>
public enum WindowsBar { None, Unsettled, Brightness, Volume }

/// <summary>
/// Tells when Windows shows its own brightness or volume bar, and hides it when NotWin answers instead. Explorer shows the
/// bar at every press, also at 0 % and 100 % where no change is reported. It is one window for both, and when it appears it
/// may still have its resting size; its real one comes a moment later (measured 2026-12-23). So a bar is hidden at once, and
/// <see cref="Settle"/> says afterwards which it was. Out-of-context hook: create and dispose on the UI thread.
/// </summary>
public sealed class BrightnessBarHook : IDisposable
{
    private delegate void Proc(nint hook, uint ev, nint hwnd, int idObject, int idChild, uint thread, uint time);
    private readonly Proc _proc;
    private readonly nint _hook;
    private nint _bar;
    private long _givenBack = long.MinValue / 2;

    /// <param name="wanted">Whether NotWin answers instead of Windows.</param>
    /// <param name="hidden">Called inside the hook after a bar was hidden: queue the work, then ask <see cref="Settle"/>.</param>
    public BrightnessBarHook(Func<bool> wanted, Action hidden)
    {
        _proc = (_, _, h, idObject, idChild, _, _) =>
        {
            if (idObject != 0 || idChild != 0 || h == 0 || Environment.TickCount64 - _givenBack < 400 || Of(h) == WindowsBar.None) return;
            try
            {
                if (!wanted()) return;
                _bar = h;
                ShowWindowAsync(h, 0);
                hidden();
            }
            catch (Exception) { /* never throw across the native boundary */ }
        };
        _hook = SetWinEventHook(0x8002, 0x8002, 0, _proc, 0, 0, 0x0002 /* EVENT_OBJECT_SHOW, not from this process */);
    }

    public bool Installed => _hook != 0;

    /// <summary>Which bar was hidden, some 60 ms later. One that is neither (flight mode and the like) is shown again.</summary>
    public WindowsBar Settle()
    {
        var kind = _bar == 0 ? WindowsBar.None : Of(_bar);
        if (kind is WindowsBar.Brightness or WindowsBar.Volume || _bar == 0) return kind;
        _givenBack = Environment.TickCount64;
        ShowWindowAsync(_bar, 8); // without taking the keyboard
        return WindowsBar.None;
    }

    /// <summary>What the hidden bar is by now: from volume to brightness its size follows only after some 200 ms.</summary>
    public WindowsBar Current => _bar == 0 ? WindowsBar.None : Of(_bar);

    private static WindowsBar Of(nint h)
    {
        Span<char> name = stackalloc char[64];
        var n = GetClassNameW(h, ref MemoryMarshal.GetReference(name), name.Length);
        if (n <= 0 || !name[..n].SequenceEqual("XamlExplorerHostIslandWindow") || GetWindowTextLengthW(h) != 0 || !GetWindowRect(h, out var r)) return WindowsBar.None;
        return Kind(r.Right - r.Left, r.Bottom - r.Top, (int)GetDpiForWindow(h));
    }

    /// <summary>At 100 %: 169 wide at rest, 213 for brightness, 234 for volume, all 61 high.</summary>
    public static WindowsBar Kind(int width, int height, int dpi)
    {
        if (dpi <= 0) return WindowsBar.None;
        var (w, h) = (width * 96.0 / dpi, height * 96.0 / dpi);
        if (h is < 50 or > 72) return WindowsBar.None;
        return w switch
        {
            > 160 and < 178 => WindowsBar.Unsettled,
            > 204 and < 223 => WindowsBar.Brightness,
            >= 223 and < 244 => WindowsBar.Volume,
            _ => WindowsBar.None,
        };
    }

    public void Dispose() { if (_hook != 0) UnhookWinEvent(_hook); }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint min, uint max, nint module, Proc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint h, ref char text, int count);
    [DllImport("user32.dll")] private static extern int GetWindowTextLengthW(nint h);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint h, out Rect r);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint h);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint h, int cmd);
}
