namespace NotWin.Core.Files;

/// <summary>What NotWin.Files.exe is started with: nothing (a new window), a folder, or a file to show in its folder, or a device.</summary>
public static class FilesArgs
{
    public const string Select = "--select";

    /// <summary>What was just connected: a drive ("E:\") or a phone by Windows' own name for it.</summary>
    public const string Device = "--device";
    public static string Connected(string id) => Device + " " + Quote(id);

    /// <summary>Held by the explorer while it copies, moves or deletes; setup waits for it (NotWin.Setup has its own copy of the name).</summary>
    public const string BusyName = @"Local\NotWin.Files.Busy";

    public static string Folder(string path) => Quote(path);
    public static string File(string path) => Select + " " + Quote(path);

    // A path can't contain a quote; a backslash right before the closing one would escape it ("C:\").
    private static string Quote(string path) => "\"" + (path.EndsWith('\\') ? path + "\\" : path) + "\"";
}
