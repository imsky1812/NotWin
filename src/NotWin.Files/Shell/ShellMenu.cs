using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace NotWin.Files.Shell;

/// <summary>Windows' own menu ("More options"), Properties, Open with, Share and Terminal. UI thread only.</summary>
internal static class ShellMenu
{
    private const int First = 1, Last = 0x7FFF;

    /// <summary>The files as Windows hands them round, for a phone's files on the clipboard and in drags: any program can take them.</summary>
    public static object DataOf(IReadOnlyList<string> paths) => ForItems(paths, new("B8C0BD9F-ED24-455C-83E6-D5390C4FE8C4"), new("0000010e-0000-0000-C000-000000000046"));

    private static object ForItems(IReadOnlyList<string> paths) => ForItems(paths, new("3981e225-f559-11d3-8e3a-00c04f6837d5"), typeof(IContextMenu).GUID);

    private static object ForItems(IReadOnlyList<string> paths, Guid handler, Guid iid)
    {
        var ids = new nint[paths.Count];
        try
        {
            for (var i = 0; i < ids.Length; i++) if (Core.Files.Places.IsPhone(paths[i])) ids[i] = Phones.IdList(paths[i]); else SHParseDisplayName(paths[i], 0, out ids[i], 0, out _);
            SHCreateShellItemArrayFromIDLists((uint)ids.Length, ids, out var array);
            return array.BindToHandler(0, handler, iid);
        }
        finally { foreach (var id in ids) if (id != 0) Marshal.FreeCoTaskMem(id); }
    }

    /// <summary>Shows the real menu for these files, or for the empty part of <paramref name="folder"/>.</summary>
    public static void Show(Window window, IReadOnlyList<string> paths, string? folder, Point screen)
    {
        var source = (HwndSource)PresentationSource.FromVisual(window);
        var menu = CreatePopupMenu();
        object? com = null;
        HwndSourceHook? hook = null;
        try
        {
            com = folder is null ? ForItems(paths) : Com.Item(folder).BindToHandler(0, new Guid("3981e226-f559-11d3-8e3a-00c04f6837d5"), typeof(IContextMenu).GUID);
            var cm = (IContextMenu)com;
            // Shift held: the extended commands, as in Explorer.
            if (cm.QueryContextMenu(menu, 0, First, Last, GetKeyState(0x10) < 0 ? 0x100u : 0) < 0) return;
            // Submenus such as Open with and Send to fill themselves when these messages arrive.
            hook = (nint h, int msg, nint w, nint l, ref bool handled) =>
            {
                if (msg is not (0x0117 or 0x002B or 0x002C or 0x0120)) return 0;
                if (com is IContextMenu3 m3) { handled = m3.HandleMenuMsg2((uint)msg, w, l, out var r) == 0; return r; }
                if (com is IContextMenu2 m2) handled = m2.HandleMenuMsg((uint)msg, w, l) == 0;
                return 0;
            };
            source.AddHook(hook);
            var id = TrackPopupMenuEx(menu, 0x0100 | 0x0002, (int)screen.X, (int)screen.Y, source.Handle, 0);
            if (id >= First) Invoke(cm, source.Handle, id - First, folder ?? Path.GetDirectoryName(paths[0]), screen);
        }
        catch (Exception e) when (e is COMException or IOException or ArgumentException or UnauthorizedAccessException or InvalidCastException) { Log.Error("files: Windows' menu failed", e); }
        finally
        {
            if (hook is not null) source.RemoveHook(hook);
            DestroyMenu(menu);
            if (com is not null) Marshal.ReleaseComObject(com);
        }
    }

    private static void Invoke(IContextMenu menu, nint owner, nint verb, string? directory, Point at)
    {
        var dir = Marshal.StringToHGlobalUni(directory ?? "");
        try
        {
            var info = new InvokeInfo
            {
                Size = Marshal.SizeOf<InvokeInfo>(), Mask = 0x4000 | 0x20000000, Owner = owner, Verb = verb, VerbW = verb, DirectoryW = dir, Show = 1,
                X = (int)at.X, Y = (int)at.Y,
            };
            menu.InvokeCommand(ref info);
        }
        finally { Marshal.FreeHGlobal(dir); }
    }

    public static bool Properties(nint owner, IReadOnlyList<string> paths) => Verb(owner, paths, "properties");

    /// <summary>Lets go of a pen drive. Windows says so itself when a program still uses it.</summary>
    public static bool Eject(nint owner, string drive) => Verb(owner, [drive], "eject");

    private static bool Verb(nint owner, IReadOnlyList<string> paths, string verb)
    {
        object? com = null;
        var menu = CreatePopupMenu();
        nint a = Marshal.StringToHGlobalAnsi(verb), w = Marshal.StringToHGlobalUni(verb);
        try
        {
            com = ForItems(paths);
            var cm = (IContextMenu)com;
            cm.QueryContextMenu(menu, 0, First, Last, 0);
            var info = new InvokeInfo { Size = Marshal.SizeOf<InvokeInfo>(), Mask = 0x4000, Owner = owner, Verb = a, VerbW = w, Show = 1 };
            return cm.InvokeCommand(ref info) >= 0;
        }
        catch (Exception e) when (e is COMException or IOException or ArgumentException or UnauthorizedAccessException) { return false; }
        finally
        {
            DestroyMenu(menu);
            Marshal.FreeHGlobal(a);
            Marshal.FreeHGlobal(w);
            if (com is not null) Marshal.ReleaseComObject(com);
        }
    }

    public static void OpenWith(nint owner, string file)
    {
        var info = new OpenAsInfo { File = file, Flags = 0x1 | 0x4 }; // may set a default, and opens the file
        _ = SHOpenWithDialog(owner, ref info);
    }

    /// <summary>Opens with the usual program. A message when Windows can't; null when it did.</summary>
    public static string? Open(string file)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(file) ?? "" });
            return null;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return null; } // the user said no to the admin prompt
        catch (Exception e) when (e is Win32Exception or FileNotFoundException or InvalidOperationException) { return "Windows couldn't open that file."; }
    }

    public static void Terminal(string folder)
    {
        foreach (var (exe, args) in new[] { ("wt.exe", "-d ."), ("powershell.exe", "-NoExit") })
            try
            {
                // "-d ." with the folder as working directory: no path to quote, so no name can add arguments.
                using var _ = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, WorkingDirectory = folder });
                return;
            }
            catch (Exception e) when (e is Win32Exception or FileNotFoundException) { }
    }

    /// <summary>Windows' share window with these files.</summary>
    public static void Share(nint owner, IReadOnlyList<string> files, string title)
    {
        var manager = DataTransferManagerInterop.GetForWindow(owner);
        async void Fill(DataTransferManager m, DataRequestedEventArgs e)
        {
            m.DataRequested -= Fill;
            var wait = e.Request.GetDeferral();
            try
            {
                e.Request.Data.Properties.Title = title;
                var items = new List<IStorageItem>();
                foreach (var f in files) items.Add(Directory.Exists(f) ? await StorageFolder.GetFolderFromPathAsync(f) : await StorageFile.GetFileFromPathAsync(f));
                e.Request.Data.SetStorageItems(items);
            }
            catch (Exception x) { Log.Error("files: share failed", x); e.Request.FailWithDisplayText("These files can't be shared."); }
            finally { wait.Complete(); }
        }
        manager.DataRequested += Fill;
        DataTransferManagerInterop.ShowShareUIForWindow(owner);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpenAsInfo { public string File; public string? Class; public uint Flags; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHOpenWithDialog(nint owner, ref OpenAsInfo info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] private static extern void SHParseDisplayName(string name, nint context, out nint id, uint want, out uint got);
    [DllImport("shell32.dll", PreserveSig = false)] private static extern void SHCreateShellItemArrayFromIDLists(uint count, nint[] ids, out IShellItemArray array);
    [DllImport("user32.dll")] private static extern nint CreatePopupMenu();
    [DllImport("user32.dll")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] private static extern int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint owner, nint exclude);
    [DllImport("user32.dll")] private static extern short GetKeyState(int key);
}
