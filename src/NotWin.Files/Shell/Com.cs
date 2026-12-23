using System.Runtime.InteropServices;

namespace NotWin.Files.Shell;

/// <summary>The shell's COM interfaces this program uses, every method in its vtable order.</summary>
[ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItem
{
    [return: MarshalAs(UnmanagedType.IUnknown)] object BindToHandler(nint bindContext, in Guid handler, in Guid iid);
    IShellItem GetParent();
    [return: MarshalAs(UnmanagedType.LPWStr)] string GetDisplayName(uint form);
    uint GetAttributes(uint mask);
    int Compare(IShellItem other, uint hint);
}

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct PropertyKey(Guid Set, uint Id);

[ComImport, Guid("7e9fb0d3-919f-4307-ab2e-9b1860310c93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItem2
{
    [return: MarshalAs(UnmanagedType.IUnknown)] object BindToHandler(nint bindContext, in Guid handler, in Guid iid);
    IShellItem GetParent();
    [return: MarshalAs(UnmanagedType.LPWStr)] string GetDisplayName(uint form);
    uint GetAttributes(uint mask);
    int Compare(IShellItem other, uint hint);
    nint GetPropertyStore(uint flags, in Guid iid);
    nint GetPropertyStoreWithCreateObject(uint flags, nint create, in Guid iid);
    nint GetPropertyStoreForKeys(nint keys, uint count, uint flags, in Guid iid);
    nint GetPropertyDescriptionList(in PropertyKey type, in Guid iid);
    void Update(nint bindContext);
    void GetProperty(in PropertyKey key, nint value);
    Guid GetCLSID(in PropertyKey key);
    [PreserveSig] int GetFileTime(in PropertyKey key, out long time);
    int GetInt32(in PropertyKey key);
    [PreserveSig] int GetString(in PropertyKey key, out nint text);
    uint GetUInt32(in PropertyKey key);
    [PreserveSig] int GetUInt64(in PropertyKey key, out ulong value);
}

[ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IEnumShellItems
{
    [PreserveSig] int Next(uint count, out IShellItem item, out uint fetched);
}

[ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItemArray
{
    [return: MarshalAs(UnmanagedType.IUnknown)] object BindToHandler(nint bindContext, in Guid handler, in Guid iid);
}

[ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IFileOperation
{
    uint Advise(IFileOperationProgressSink sink);
    void Unadvise(uint cookie);
    void SetOperationFlags(uint flags);
    void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
    void SetProgressDialog(IOperationsProgressDialog dialog);
    void SetProperties(nint properties);
    void SetOwnerWindow(nint owner);
    void ApplyPropertiesToItem(IShellItem item);
    void ApplyPropertiesToItems(nint items);
    void RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name, IFileOperationProgressSink? sink);
    void RenameItems(nint items, [MarshalAs(UnmanagedType.LPWStr)] string name);
    void MoveItem(IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, IFileOperationProgressSink? sink);
    void MoveItems(nint items, IShellItem folder);
    void CopyItem(IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, IFileOperationProgressSink? sink);
    void CopyItems(nint items, IShellItem folder);
    void DeleteItem(IShellItem item, IFileOperationProgressSink? sink);
    void DeleteItems(nint items);
    void NewItem(IShellItem folder, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string? template, IFileOperationProgressSink? sink);
    [PreserveSig] int PerformOperations();
    [return: MarshalAs(UnmanagedType.Bool)] bool GetAnyOperationsAborted();
}

[ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IFileOperationProgressSink
{
    [PreserveSig] int StartOperations();
    [PreserveSig] int FinishOperations(int result);
    [PreserveSig] int PreRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string? name);
    [PreserveSig] int PostRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string? name, int result, IShellItem? made);
    [PreserveSig] int PreMoveItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name);
    [PreserveSig] int PostMoveItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, int result, IShellItem? made);
    [PreserveSig] int PreCopyItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name);
    [PreserveSig] int PostCopyItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, int result, IShellItem? made);
    [PreserveSig] int PreDeleteItem(uint flags, IShellItem item);
    [PreserveSig] int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? made);
    [PreserveSig] int PreNewItem(uint flags, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name);
    [PreserveSig] int PostNewItem(uint flags, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, [MarshalAs(UnmanagedType.LPWStr)] string? template, uint attributes, int result, IShellItem? made);
    [PreserveSig] int UpdateProgress(uint total, uint done);
    [PreserveSig] int ResetTimer();
    [PreserveSig] int PauseTimer();
    [PreserveSig] int ResumeTimer();
}

[ComImport, Guid("0C9FB851-E5C9-43EB-A370-F0677B13874C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IOperationsProgressDialog
{
    [PreserveSig] int StartProgressDialog(nint owner, uint flags);
    [PreserveSig] int StopProgressDialog();
    [PreserveSig] int SetOperation(int action);
    [PreserveSig] int SetMode(uint mode);
    [PreserveSig] int UpdateProgress(ulong points, ulong pointsTotal, ulong size, ulong sizeTotal, ulong items, ulong itemsTotal);
    [PreserveSig] int UpdateLocations(IShellItem? source, IShellItem? target, IShellItem? item);
    [PreserveSig] int ResetTimer();
    [PreserveSig] int PauseTimer();
    [PreserveSig] int ResumeTimer();
    [PreserveSig] int GetMilliseconds(out ulong elapsed, out ulong remaining);
    [PreserveSig] int GetOperationStatus(out int status);
}

[ComImport, Guid("000214e4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IContextMenu
{
    [PreserveSig] int QueryContextMenu(nint menu, uint index, uint first, uint last, uint flags);
    [PreserveSig] int InvokeCommand(ref InvokeInfo info);
    [PreserveSig] int GetCommandString(nuint id, uint type, nint reserved, nint text, uint length);
}

[ComImport, Guid("000214f4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IContextMenu2
{
    [PreserveSig] int QueryContextMenu(nint menu, uint index, uint first, uint last, uint flags);
    [PreserveSig] int InvokeCommand(ref InvokeInfo info);
    [PreserveSig] int GetCommandString(nuint id, uint type, nint reserved, nint text, uint length);
    [PreserveSig] int HandleMenuMsg(uint msg, nint w, nint l);
}

[ComImport, Guid("bcfce0a0-ec17-11d0-8d10-00a0c90f2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IContextMenu3
{
    [PreserveSig] int QueryContextMenu(nint menu, uint index, uint first, uint last, uint flags);
    [PreserveSig] int InvokeCommand(ref InvokeInfo info);
    [PreserveSig] int GetCommandString(nuint id, uint type, nint reserved, nint text, uint length);
    [PreserveSig] int HandleMenuMsg(uint msg, nint w, nint l);
    [PreserveSig] int HandleMenuMsg2(uint msg, nint w, nint l, out nint result);
}

/// <summary>CMINVOKECOMMANDINFOEX.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct InvokeInfo
{
    public int Size; public uint Mask; public nint Owner; public nint Verb; public nint Parameters; public nint Directory; public int Show; public uint HotKey;
    public nint Icon; public nint Title; public nint VerbW; public nint ParametersW; public nint DirectoryW; public nint TitleW; public int X; public int Y;
}

internal static class Com
{
    public const uint FileSystemPath = 0x80058000, AbsoluteParsing = 0x80028000, NormalDisplay = 0, EditingName = 0x80031001;

    private static readonly Guid Storage = new("B725F130-47EF-101A-A5F1-02608C9EEBAC"), Volume = new("9B174B35-40FF-11D2-A27E-00C04FC30871");
    public static readonly PropertyKey Size = new(Storage, 12), DateModified = new(Storage, 14), DateCreated = new(Storage, 15), FreeSpace = new(Volume, 2), Capacity = new(Volume, 3),
        FileName = new(new("41CF5AE0-F75A-4806-BD87-59C7D9248EB9"), 100), FileExtension = new(new("E4F10A3C-49E6-405D-8288-A23BD4EEAA6C"), 100);

    public static long Number(this IShellItem2 item, in PropertyKey key) => item.GetUInt64(key, out var n) >= 0 && n <= long.MaxValue ? (long)n : 0;

    public static DateTime Time(this IShellItem2 item, in PropertyKey key)
    {
        try { return item.GetFileTime(key, out var t) >= 0 && t > 0 ? DateTime.FromFileTime(t) : default; }
        catch (ArgumentOutOfRangeException) { return default; }
    }

    public static string? Text(this IShellItem2 item, in PropertyKey key)
    {
        if (item.GetString(key, out var p) < 0 || p == 0) return null;
        try { return Marshal.PtrToStringUni(p); }
        finally { Marshal.FreeCoTaskMem(p); }
    }

    /// <summary>What is in a shell folder, also one without a real folder behind it.</summary>
    public static IEnumerable<IShellItem> Children(IShellItem folder)
    {
        var items = (IEnumShellItems)folder.BindToHandler(0, new Guid("94f60519-2850-4924-aa5a-d15e84868039"), typeof(IEnumShellItems).GUID);
        while (items.Next(1, out var item, out var n) == 0 && n == 1) yield return item;
    }

    [DllImport("shell32.dll", PreserveSig = false)] private static extern void SHGetIDListFromObject([MarshalAs(UnmanagedType.IUnknown)] object item, out nint id);
    [DllImport("shell32.dll", PreserveSig = false)] private static extern void SHCreateItemFromIDList(byte[] id, in Guid iid, out IShellItem item);
    [DllImport("shell32.dll")] private static extern uint ILGetSize(nint id);

    /// <summary>The shell's own id of an item: finds it again without walking there by name.</summary>
    public static byte[] IdOf(IShellItem item)
    {
        SHGetIDListFromObject(item, out var p);
        try
        {
            var id = new byte[ILGetSize(p)];
            Marshal.Copy(p, id, 0, id.Length);
            return id;
        }
        finally { Marshal.FreeCoTaskMem(p); }
    }

    public static IShellItem ItemOf(byte[] id) { SHCreateItemFromIDList(id, typeof(IShellItem).GUID, out var item); return item; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, nint bindContext, in Guid iid, out IShellItem item);

    public static IShellItem Item(string path)
    {
        if (Core.Files.Places.IsPhone(path)) return Phones.Item(path);
        SHCreateItemFromParsingName(path, 0, typeof(IShellItem).GUID, out var item);
        return item;
    }

    public static string? PathOf(IShellItem? item)
    {
        try { return item?.GetDisplayName(FileSystemPath); }
        catch (Exception e) when (e is COMException or ArgumentException) { return null; }
    }

    /// <summary>Runs shell work on a thread of its own: COM's shell objects want an STA, and the window must stay free.</summary>
    public static Task<T> Sta<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var t = new Thread(() =>
        {
            try { done.SetResult(work()); }
            catch (Exception e) { done.SetException(e); }
        }) { IsBackground = true, Name = "shell work" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return done.Task;
    }
}
