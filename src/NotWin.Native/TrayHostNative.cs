using System.Runtime.InteropServices;
using NotWin.Core.Dock;

namespace NotWin.Native;

/// <summary>
/// Hears what programs tell the taskbar about their tray icons (2026-12-23). They look for a window of the class
/// Shell_TrayWnd: this one stands in front of Explorer's and passes every message on to it, so Windows' own tray stays
/// complete and takes over by itself when NotWin ends. It has a thread of its own: a program waits for the answer.
/// <para>
/// NotWin's own appbar calls must not go through it (their answer is lost inside one process): <see cref="Aside{T}"/>.
/// </para>
/// </summary>
public sealed unsafe class TrayHostNative : IDisposable
{
    private const string Class = "Shell_TrayWnd";
    private const uint CopyData = 0x4A, Timer = 0x113, Quit = 0x12, NotActive = 0x08000000, Topmost = 8, ToolWindow = 0x80, Popup = 0x80000000;
    private const uint KeepPlace = 0x13; // no size, no move, no activation

    private static readonly object Gate = new();
    private static TrayHostNative? _current;
    private static int _aside;

    /// <summary>On the host's thread: the note, and whether Windows' own tray took it. Returns what the program is told.</summary>
    private readonly Func<TrayNote, bool, bool> _heard;
    private readonly Action<string> _log;
    private readonly WndProc _proc; // kept: Windows calls it
    private readonly ManualResetEventSlim _ready = new();
    private readonly Thread _thread;
    private uint _threadId;
    private nint _hwnd, _explorer;

    public TrayHostNative(Func<TrayNote, bool, bool> heard, Action<string> log)
    {
        (_heard, _log, _proc) = (heard, log, OnMessage);
        _thread = new Thread(Run) { IsBackground = true, Name = "tray icons" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(3));
        if (!Running) return;
        lock (Gate) _current = this;
        Raise();
    }

    public bool Running => _hwnd != 0;

    /// <summary>Stands in front again (Explorer made a new taskbar).</summary>
    public void Raise()
    {
        lock (Gate) if (_aside == 0 && _hwnd != 0) SetWindowPos(_hwnd, -1, 0, 0, 0, 0, KeepPlace);
    }

    /// <summary>Asks every program to tell about its icon once more, as after a restart of Explorer.</summary>
    public int AskAll()
    {
        for (var i = 0; i < 20 && Running && FindWindowEx(0, 0, Class, null) != _hwnd; i++)
        {
            Raise(); // or the answers would go to Explorer alone
            Thread.Sleep(25);
        }
        var created = RegisterWindowMessage("TaskbarCreated");
        var asked = 0;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var pid);
            if (pid != (uint)Environment.ProcessId && PostMessage(h, created, 0, 0)) asked++;
            return true;
        }, 0);
        return asked;
    }

    /// <summary>Does something that must reach Explorer's own taskbar window.</summary>
    public static T Aside<T>(Func<T> act)
    {
        TrayHostNative? host;
        lock (Gate)
        {
            host = _current;
            if (host is not null && _aside++ == 0)
            {
                SetWindowPos(host._hwnd, -2, 0, 0, 0, 0, KeepPlace);
                SetWindowPos(host._hwnd, 1, 0, 0, 0, 0, KeepPlace);
                if (FindWindowEx(0, 0, Class, null) == host._hwnd)
                {
                    host._log("tray icons: could not step aside; Windows' own tray is used from here on");
                    host.Stop();
                }
            }
        }
        try { return act(); }
        finally
        {
            if (host is not null)
                lock (Gate)
                    if (--_aside == 0 && ReferenceEquals(_current, host)) SetWindowPos(host._hwnd, -1, 0, 0, 0, 0, KeepPlace);
        }
    }

    public static bool Alive(nint hwnd) => IsWindow(hwnd);

    /// <summary>Tells the program its icon was pressed, and lets it come to the front for it.</summary>
    public static void Send(TrayIcon icon, TrayPress press, int x, int y)
    {
        ForegroundNative.AllowAnyForeground();
        if (icon.Callback == 0) return;
        foreach (var (w, l) in TrayPresses.Messages(icon, press, x, y)) PostMessage(icon.Window, icon.Callback, w, l);
    }

    private void Run()
    {
        var c = new WndClass { Size = sizeof(WndClass), Proc = Marshal.GetFunctionPointerForDelegate(_proc), Instance = GetModuleHandle(null) };
        ushort atom;
        fixed (char* name = Class)
        {
            c.Name = name;
            atom = RegisterClassEx(ref c);
        }
        _threadId = GetCurrentThreadId();
        // A class left by an earlier host of this process would still point at that one: it is taken away in the end below.
        var h = atom == 0 ? 0 : CreateWindowEx(NotActive | Topmost | ToolWindow, Class, "", Popup, 0, 0, 0, 0, 0, 0, c.Instance, 0);
        if (h != 0) AppBarNative.AllowMessage(h, CopyData, out _); // the programs have lower rights than NotWin
        _hwnd = h;
        if (h != 0) SetTimer(h, 1, 2000, 0);
        _ready.Set();
        if (h == 0) { _log($"tray icons: no window (error {Marshal.GetLastWin32Error()})"); return; }
        while (GetMessage(out var m, 0, 0, 0) > 0) DispatchMessage(ref m);
        _hwnd = 0;
        DestroyWindow(h);
        UnregisterClass(Class, c.Instance);
    }

    private nint OnMessage(nint h, uint m, nint w, nint l)
    {
        if (m == Timer)
        {
            // Explorer puts its own window in front again now and then.
            if (_aside == 0 && FindWindowEx(0, 0, Class, null) != h) Raise();
            return 0;
        }
        if (m != CopyData || l == 0) return DefWindowProc(h, m, w, l);
        nint answer = 0;
        try
        {
            SendMessageTimeout(Explorer(), m, w, l, 2 /* not when it hangs */, 3000, out answer);
            var data = *(CopyDataStruct*)l;
            if (data.Kind == 1 && data.Data != null && TrayNote.Read(new(data.Data, data.Length)) is { } note)
                return _heard(note, answer != 0) ? 1 : 0;
        }
        catch (Exception e) { _log("tray icons: " + e.GetType().Name); }
        return answer;
    }

    private nint Explorer()
    {
        if (TaskbarNative.IsExplorerTrayWindow(_explorer)) return _explorer;
        for (var h = FindWindowEx(0, 0, Class, null); h != 0; h = FindWindowEx(0, h, Class, null))
            if (TaskbarNative.IsExplorerTrayWindow(h)) return _explorer = h;
        return 0;
    }

    private void Stop()
    {
        lock (Gate) if (ReferenceEquals(_current, this)) _current = null;
        if (_hwnd != 0) PostThreadMessage(_threadId, Quit, 0, 0);
        _thread.Join(500);
    }

    public void Dispose() => Stop();

    private delegate nint WndProc(nint h, uint m, nint w, nint l);
    private delegate bool EnumProc(nint h, nint l);

    [StructLayout(LayoutKind.Sequential)] private struct CopyDataStruct { public nint Kind; public int Length; public byte* Data; }
    [StructLayout(LayoutKind.Sequential)] private struct Msg { public nint Window; public uint Message; public nint W, L; public uint Time; public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct WndClass
    {
        public int Size;
        public uint Style;
        public nint Proc;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        public char* Menu, Name;
        public nint SmallIcon;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WndClass c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool UnregisterClass(string name, nint instance);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateWindowEx(uint ex, string cls, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint DefWindowProc(nint h, uint m, nint w, nint l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetMessage(out Msg m, nint h, uint from, uint to);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint DispatchMessage(ref Msg m);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint SendMessageTimeout(nint h, uint m, nint w, nint l, uint flags, uint ms, out nint result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessage(nint h, uint m, nint w, nint l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostThreadMessage(uint thread, uint m, nint w, nint l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowEx(nint parent, nint after, string cls, string? title);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int hh, uint flags);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc p, nint l);
    [DllImport("user32.dll")] private static extern nuint SetTimer(nint h, nuint id, uint ms, nint proc);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint h);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? name);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
}
