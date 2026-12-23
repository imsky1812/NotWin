using System.IO;
using NotWin.Core.Files;
using NotWin.Native;

namespace NotWin.Launcher;

/// <summary>
/// Opens NotWin Files (its own program, at normal rights) for Win+E and for every folder NotWin opens. Off, or with the
/// program missing, folders go to Windows' Explorer as before. Paths are never logged.
/// </summary>
internal static class FilesLink
{
    private static string Exe => Path.Combine(AppContext.BaseDirectory, "NotWin.Files.exe");

    public static bool Installed => File.Exists(Exe);

    /// <summary>How the program is started (tests replace it).</summary>
    internal static Func<string, bool> Start { get; set; } = args =>
    {
        ForegroundNative.AllowAnyForeground();
        return UnelevatedShell.Open(Exe, args, AppContext.BaseDirectory, (m, e) => Log.Error("files: " + m, e));
    };

    public static void Use(bool on)
    {
        ShellLinkNative.FolderOpener = on && Installed ? Start : null;
    }

    /// <summary>Win+E.</summary>
    public static void OpenNew()
    {
        Log.Info("win+e -> files");
        if (!Start("")) UnelevatedShell.Open("explorer.exe", null, (m, e) => Log.Error("explorer: " + m, e));
    }
}
