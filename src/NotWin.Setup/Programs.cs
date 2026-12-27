using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NotWin.Setup;

/// <summary>
/// NotWin's own programs beside the shell: their Start entries and what they can open. This only puts them in Windows'
/// lists ("Open with", Settings > Apps > Default apps); which program opens a file stays the user's choice.
/// </summary>
public static class Programs
{
    public static IReadOnlyList<string> Photos { get; } = [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp", ".heic", ".heif", ".avif", ".tif", ".tiff", ".ico", ".jfif"];
    public static IReadOnlyList<string> Videos { get; } = [".mp4", ".m4v", ".mov", ".mkv", ".webm", ".avi", ".wmv", ".mpg", ".mpeg", ".3gp", ".ts"];
    public static IReadOnlyList<string> Texts { get; } = [".txt", ".log", ".md", ".ini", ".cfg", ".csv", ".json", ".xml"];

    /// <summary>The programs of their own process, as they are called in the Start menu.</summary>
    public static IReadOnlyList<string> Names { get; } = ["Files", "Calculator", "Notepad", "Tasks", "Photos"];

    private const string Capabilities = @"SOFTWARE\NotWin\{0}\Capabilities", Listed = @"SOFTWARE\RegisteredApplications", Classes = @"SOFTWARE\Classes\";

    private static readonly (string Kind, string Program, string Says, IReadOnlyList<string> Ends)[] Kinds =
        [("NotWin.Photo", "Photos", "Photo", Photos), ("NotWin.Video", "Photos", "Video", Videos), ("NotWin.Text", "Notepad", "Text", Texts)];

    /// <param name="machine">HKLM; the tests give a key of their own.</param>
    public static void Register(RegistryKey machine, string folder)
    {
        foreach (var (kind, program, says, ends) in Kinds)
        {
            var exe = Path.Combine(folder, $"NotWin.{program}.exe");
            using (var k = machine.CreateSubKey(Classes + kind))
            {
                k.SetValue("", says);
                using var icon = k.CreateSubKey("DefaultIcon");
                icon.SetValue("", $"\"{exe}\",0");
                using var command = k.CreateSubKey(@"shell\open\command");
                command.SetValue("", $"\"{exe}\" \"%1\"");
            }
            using (var c = machine.CreateSubKey(string.Format(Capabilities, program)))
            {
                c.SetValue("ApplicationName", "NotWin " + program);
                c.SetValue("ApplicationDescription", program == "Photos" ? "Photos and videos in NotWin's style" : "Plain text in NotWin's style");
                using var files = c.CreateSubKey("FileAssociations");
                foreach (var e in ends) files.SetValue(e, kind);
            }
            foreach (var e in ends)
            {
                using var with = machine.CreateSubKey(Classes + e + @"\OpenWithProgids");
                with.SetValue(kind, "");
            }
            using var list = machine.CreateSubKey(Listed);
            list.SetValue("NotWin " + program, string.Format(Capabilities, program));
        }
    }

    public static void Unregister(RegistryKey machine)
    {
        foreach (var (kind, program, _, ends) in Kinds)
        {
            machine.DeleteSubKeyTree(Classes + kind, throwOnMissingSubKey: false);
            foreach (var e in ends)
            {
                using var with = machine.OpenSubKey(Classes + e + @"\OpenWithProgids", writable: true);
                with?.DeleteValue(kind, throwOnMissingValue: false);
            }
            using (var list = machine.OpenSubKey(Listed, writable: true)) list?.DeleteValue("NotWin " + program, throwOnMissingValue: false);
            machine.DeleteSubKeyTree($@"SOFTWARE\NotWin\{program}", throwOnMissingSubKey: false);
        }
    }

    /// <summary>Tells Explorer that the lists changed.</summary>
    public static void Told() => SHChangeNotify(0x08000000, 0, 0, 0);

    /// <summary>The Start menu's folder of these programs, for every user of the PC.</summary>
    public static string StartFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "NotWin");

    /// <summary>PowerShell that makes their Start entries, and NotWin's own: it starts the shell, or opens its window when it runs.</summary>
    public static string StartEntries(string start, string folder)
    {
        static string Q(string s) => "'" + s.Replace("'", "''") + "'";
        return $"$f = {Q(start)}; New-Item -ItemType Directory -Force $f | Out-Null; $w = New-Object -ComObject WScript.Shell; "
            + $"foreach ($n in {string.Join(",", Names.Select(Q))}) {{ $l = $w.CreateShortcut((Join-Path $f \"NotWin $n.lnk\")); $l.TargetPath = (Join-Path {Q(folder)} \"NotWin.$n.exe\"); $l.WorkingDirectory = {Q(folder)}; $l.Save() }}; "
            + $"$l = $w.CreateShortcut((Join-Path $f 'NotWin.lnk')); $l.TargetPath = (Join-Path {Q(folder)} 'NotWin.exe'); $l.Arguments = '--open'; $l.WorkingDirectory = {Q(folder)}; $l.Save()";
    }

    [DllImport("shell32.dll")] private static extern void SHChangeNotify(int what, uint flags, nint one, nint two);
}
