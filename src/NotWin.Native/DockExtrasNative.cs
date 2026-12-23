using System.Runtime.InteropServices;

namespace NotWin.Native;

/// <summary>Windows' message that a program's window asks for attention (its taskbar button would flash).</summary>
public static class FlashNative
{
    private const int HshellFlash = 0x8006;

    /// <summary>Asks for the messages; the id they come with, or 0 when Windows refused. Programs at lower rights send them too.</summary>
    public static uint Listen(nint hwnd)
    {
        var id = RegisterWindowMessage("SHELLHOOK");
        if (id == 0 || !RegisterShellHookWindow(hwnd)) return 0;
        ChangeWindowMessageFilterEx(hwnd, id, 1 /* allow */, 0);
        return id;
    }

    public static void Stop(nint hwnd) => DeregisterShellHookWindow(hwnd);

    public static bool IsFlash(nint wParam) => ((long)wParam & 0xFFFF) == HshellFlash;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern bool RegisterShellHookWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool DeregisterShellHookWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ChangeWindowMessageFilterEx(nint hwnd, uint message, uint action, nint info);
}

/// <summary>Whether something is being dragged between programs right now.</summary>
public static class DragNative
{
    // During a drag, OLE gives the mouse to a hidden window of its own in the program the drag began in.
    private const string OleWindow = "CLIPBRDWNDCLASS";

    public static bool Dragging()
    {
        if (!DockWindowNative.AnyMouseButtonDown()) return false;
        var info = new GuiInfo { Size = Marshal.SizeOf<GuiInfo>() };
        return GetGUIThreadInfo(0, ref info) && info.Capture != 0 && WindowListNative.GetClass(info.Capture) == OleWindow;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiInfo
    {
        public int Size;
        public uint Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
}

/// <param name="Target">A path, or a web address.</param>
public sealed record RecentItem(string Name, string Target);

/// <summary>The files Windows remembers a program opened (what its taskbar lists on a right-click). Call on an STA thread. Names and paths are never logged.</summary>
public static class RecentNative
{
    private static readonly Guid Lists = new("86bec222-30f2-47e0-9f25-60d11cd75c28");

    /// <summary>The list of the first of <paramref name="ids"/> that has one.</summary>
    public static IReadOnlyList<RecentItem> Read(IEnumerable<string> ids, int most)
    {
        foreach (var id in ids)
        {
            var found = One(id, most);
            if (found.Count > 0) return found;
        }
        return [];
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "A COM class created from its CLSID; nothing to trim.")]
    private static List<RecentItem> One(string id, int most)
    {
        var found = new List<RecentItem>();
        object? made = null;
        IObjectArray? list = null;
        try
        {
            made = Activator.CreateInstance(Type.GetTypeFromCLSID(Lists, throwOnError: true)!);
            var docs = (IApplicationDocumentLists)made!;
            var iid = typeof(IObjectArray).GUID;
            if (docs.SetAppID(id) < 0 || docs.GetList(0 /* recent */, 20, ref iid, out list) < 0 || list is null || list.GetCount(out var n) < 0) return found;
            var item = typeof(IShellItem).GUID;
            for (uint i = 0; i < n && found.Count < most; i++)
            {
                if (list.GetAt(i, ref item, out var o) < 0 || o is not IShellItem s) continue;
                try
                {
                    var target = Name(s, 0x80058000 /* a file's path */) ?? Name(s, 0x80068000 /* a web address */);
                    var name = Name(s, 0);
                    if (target is null || name is null || !Usable(target)) continue;
                    found.Add(new(name, target));
                }
                finally { Marshal.ReleaseComObject(o); }
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { }
        finally
        {
            if (list is not null) Marshal.ReleaseComObject(list);
            if (made is not null) Marshal.ReleaseComObject(made);
        }
        return found;
    }

    // A server that is off can take many seconds to answer: a network path is taken as it is.
    private static bool Usable(string target) =>
        target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || target.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        || Path.IsPathFullyQualified(target) && (target.StartsWith(@"\\", StringComparison.Ordinal) || File.Exists(target) || Directory.Exists(target));

    private static string? Name(IShellItem s, uint kind)
    {
        if (s.GetDisplayName(kind, out var p) < 0 || p == 0) return null;
        try { return Marshal.PtrToStringUni(p) is { Length: > 0 } t ? t : null; }
        finally { Marshal.FreeCoTaskMem(p); }
    }

    [ComImport, Guid("3c594f9f-9f30-47a1-979a-c9e83d3d0a06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationDocumentLists
    {
        [PreserveSig] int SetAppID([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int GetList(int kind, uint most, ref Guid iid, out IObjectArray? list);
    }

    [ComImport, Guid("92CA9DCD-5622-4bba-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectArray
    {
        [PreserveSig] int GetCount(out uint n);
        [PreserveSig] int GetAt(uint i, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object? item);
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(nint bind, ref Guid handler, ref Guid iid, out nint made);
        void GetParent(out nint parent);
        [PreserveSig] int GetDisplayName(uint kind, out nint name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(nint other, uint hint, out int order);
    }
}
