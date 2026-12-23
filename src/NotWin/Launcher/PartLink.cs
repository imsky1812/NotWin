using System.IO;
using NotWin.Native;

namespace NotWin.Launcher;

/// <summary>Starts NotWin's own programs (Calculator, Notepad, Tasks, Photos) at normal rights. Arguments are never logged.</summary>
internal static class PartLink
{
    private static string Exe(string name) => Path.Combine(AppContext.BaseDirectory, $"NotWin.{name}.exe");
    public static bool Installed(string name) => File.Exists(Exe(name));

    /// <summary>Which of them opens a file from NotWin Files; null: whatever Windows would use.</summary>
    internal static string? For(string path) => Core.Viewer.ViewerFiles.IsPhoto(path) || Core.Viewer.ViewerFiles.IsVideo(path) ? "Photos" : Path.GetExtension(path).ToLowerInvariant() is ".txt" or ".log" ? "Notepad" : null;

    /// <summary>For NotWin Files, which runs at normal rights itself.</summary>
    public static bool OpenFile(string path)
    {
        if (For(path) is not { } name || !Installed(name)) return false;
        ForegroundNative.AllowAnyForeground();
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Exe(name)) { ArgumentList = { path }, UseShellExecute = false });
            return p is not null;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    public static bool Open(string name, params string[] args)
    {
        ForegroundNative.AllowAnyForeground();
        return UnelevatedShell.Open(Exe(name), args.Length == 0 ? "" : string.Join(' ', args.Select(Quoted)), AppContext.BaseDirectory, (m, e) => Log.Error($"{name}: {m}", e));
    }

    /// <summary>One argument, whatever is in it (Windows' own rules for quotes and backslashes).</summary>
    internal static string Quoted(string a)
    {
        var s = new System.Text.StringBuilder("\"");
        var slashes = 0;
        foreach (var c in a)
        {
            if (c == '\\') { slashes++; continue; }
            s.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
            slashes = 0;
        }
        return s.Append('\\', slashes * 2).Append('"').ToString();
    }
}
