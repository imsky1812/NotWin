using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;

namespace NotWin.Native;

/// <summary>
/// Windows opens an Explorer window by itself for a device that was connected (AutoPlay). For a few seconds after one was
/// announced, a new Explorer window is hidden the moment it appears; <see cref="Settle"/> then closes it when it shows
/// that device, and gives it back when it shows anything else. Windows' own AutoPlay settings stay as they are.
/// Out-of-context hook: create, use and dispose on the UI thread.
/// </summary>
public sealed class ExplorerPopHook : IDisposable
{
    private delegate void Proc(nint hook, uint ev, nint hwnd, int idObject, int idChild, uint thread, uint time);
    private readonly Proc _proc;
    private readonly nint _hook;
    private readonly HashSet<nint> _before = [];

    /// <param name="hidden">Called inside the hook with the window that was hidden: queue the work.</param>
    public ExplorerPopHook(Action<nint> hidden)
    {
        for (nint h = 0; (h = FindWindowExW(0, h, "CabinetWClass", null)) != 0;) if (IsWindowVisible(h)) _before.Add(h);
        _proc = (_, _, h, idObject, idChild, _, _) =>
        {
            if (idObject != 0 || idChild != 0 || h == 0 || !IsExplorer(h) || !_before.Add(h)) return; // each window once
            try { ShowWindowAsync(h, 0); hidden(h); }
            catch (Exception) { /* never throw across the native boundary */ }
        };
        _hook = SetWinEventHook(0x8002, 0x8002, 0, _proc, 0, 0, 0x0002 /* EVENT_OBJECT_SHOW, not from this process */);
    }

    public bool Installed => _hook != 0;

    private static bool IsExplorer(nint h)
    {
        Span<char> name = stackalloc char[32];
        var n = GetClassNameW(h, ref MemoryMarshal.GetReference(name), name.Length);
        return n > 0 && name[..n].SequenceEqual("CabinetWClass");
    }

    /// <summary>Whether a window is on the device: its folder's address begins with the drive, or has the phone's name in it.</summary>
    public static bool Shows(string? folder, string device) =>
        folder is not null && (device.Length <= 3 ? folder.StartsWith(device, StringComparison.OrdinalIgnoreCase) : folder.Contains(device, StringComparison.OrdinalIgnoreCase));

    /// <summary>Closes the hidden window when it shows the device; anything else the user opened comes back. True: closed.</summary>
    public static async Task<bool> Settle(nint window, Func<string, bool> isDevice)
    {
        string? at = null;
        // Explorer knows its folder a moment after its window is there, and shows itself once more meanwhile.
        for (var i = 0; i < 100 && at is null; i++)
        {
            if (IsWindowVisible(window)) ShowWindowAsync(window, 0);
            await Task.Delay(15).ConfigureAwait(false);
            if (i % 4 == 3) at = FolderOf(window);
        }
        if (at is not null && isDevice(at)) { PostMessageW(window, 0x0010, 0, 0); return true; }
        ShowWindowAsync(window, 5);
        SetForegroundWindow(window);
        return false;
    }

    /// <summary>The address of the folder an Explorer window shows; null while it can't be told.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "A COM class created from its CLSID; nothing to trim.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "IDispatch late binding on Explorer's COM objects; no managed members involved.")]
    public static string? FolderOf(nint window)
    {
        static object? Get(object of, string name, params object[] args) =>
            of.GetType().InvokeMember(name, args.Length > 0 ? BindingFlags.InvokeMethod | BindingFlags.GetProperty : BindingFlags.GetProperty, null, of, args);
        try
        {
            var all = Activator.CreateInstance(Type.GetTypeFromCLSID(new("9BA05972-F6A8-11CF-A442-00A0C90A8F39"), true)!)!;
            var count = Convert.ToInt32(Get(all, "Count"), System.Globalization.CultureInfo.InvariantCulture);
            for (var i = 0; i < count; i++)
            {
                if (Get(all, "Item", i) is not { } w || Convert.ToInt64(Get(w, "HWND"), System.Globalization.CultureInfo.InvariantCulture) != window) continue;
                if (Get(w, "Document") is { } view && Get(view, "Folder") is { } folder && Get(folder, "Self") is { } self) return Get(self, "Path") as string;
            }
        }
        catch (Exception e) when (e is COMException or TargetInvocationException or InvalidCastException or MissingMethodException or NullReferenceException) { } // it is just opening or closing
        return null;
    }

    public void Dispose() { if (_hook != 0) UnhookWinEvent(_hook); }

    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint min, uint max, nint module, Proc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint h, ref char text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowExW(nint parent, nint after, string? type, string? title);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint h, int cmd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint h, uint msg, nint w, nint l);
}
