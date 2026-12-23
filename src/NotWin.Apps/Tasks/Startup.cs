using System.Diagnostics;
using System.IO;
using System.Security;
using Microsoft.Win32;
using NotWin.Core.Tasks;
using NotWin.Native;

namespace NotWin.Apps.Tasks;

/// <param name="Keep">Where Windows keeps whether it is on: below HKCU or HKLM.</param>
/// <param name="Everyone">Starts for every user of the PC: changing it needs administrator rights.</param>
/// <param name="Store">A Store app's own switch.</param>
internal sealed record StartupItem(string Name, string Entry, string File, string From, string Publisher, bool On, string Keep, bool Everyone, bool Store = false, bool Locked = false);

/// <summary>What starts with Windows, and Windows' own switches for it (the same ones Task Manager and Settings use).</summary>
internal static class Startup
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\",
        Store = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

    public static List<StartupItem> Read()
    {
        var list = new List<StartupItem>();
        FromKey(list, Registry.CurrentUser, Run, "Run", false);
        FromKey(list, Registry.LocalMachine, Run, "Run", true);
        FromKey(list, Registry.LocalMachine, Run32, "Run32", true);
        FromFolder(list, Environment.SpecialFolder.Startup, false);
        FromFolder(list, Environment.SpecialFolder.CommonStartup, true);
        FromStore(list);
        return [.. list.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static void FromKey(List<StartupItem> list, RegistryKey root, string path, string kept, bool everyone)
    {
        using var k = root.OpenSubKey(path);
        foreach (var n in k?.GetValueNames() ?? [])
        {
            if (n.Length == 0 || k!.GetValue(n) is not string command || command.Length == 0) continue;
            var file = RunLine.FileOf(command, File.Exists);
            Add(list, n, n, file, everyone ? "Everyone" : "You", root, Approved + kept, everyone);
        }
    }

    private static void FromFolder(List<StartupItem> list, Environment.SpecialFolder folder, bool everyone)
    {
        var dir = Environment.GetFolderPath(folder);
        if (!Directory.Exists(dir)) return;
        foreach (var f in Directory.EnumerateFiles(dir))
        {
            if (Path.GetFileName(f).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            var target = f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ShellLinkNative.Read(f)?.Target ?? f : f;
            Add(list, Path.GetFileNameWithoutExtension(f), Path.GetFileName(f), target, "Startup folder", everyone ? Registry.LocalMachine : Registry.CurrentUser, Approved + "StartupFolder", everyone);
        }
    }

    private static void Add(List<StartupItem> list, string name, string entry, string file, string from, RegistryKey root, string keep, bool everyone)
    {
        using var a = root.OpenSubKey(keep);
        var (shown, publisher) = (name, "");
        try
        {
            if (File.Exists(file) && FileVersionInfo.GetVersionInfo(file) is var v) (shown, publisher) = (v.FileDescription is { Length: > 1 } d ? d.Trim() : name, v.CompanyName?.Trim() ?? "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        list.Add(new(shown, entry, file, from, publisher, StartupSwitch.IsOn(a?.GetValue(entry) as byte[]), keep, everyone));
    }

    private static void FromStore(List<StartupItem> list)
    {
        try
        {
            using var all = Registry.CurrentUser.OpenSubKey(Store);
            foreach (var family in all?.GetSubKeyNames() ?? [])
            {
                using var app = all!.OpenSubKey(family);
                foreach (var task in app?.GetSubKeyNames() ?? [])
                {
                    using var t = app!.OpenSubKey(task);
                    if (t?.GetValue("State") is not int state) continue;
                    var name = family.Split('_')[0];
                    var dot = name.LastIndexOf('.');
                    list.Add(new(dot > 0 && dot < name.Length - 1 ? name[(dot + 1)..] : name, "State", "", "Store app", dot > 0 ? name[..dot] : "", state is 2 or 4, $@"{Store}\{family}\{task}", false, true, state is 3 or 4)); // 3, 4: set by the PC's owner
                }
            }
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException) { }
    }

    /// <summary>True: done. Everyone's entries ask Windows for administrator rights first.</summary>
    public static bool Set(StartupItem i, bool on)
    {
        try
        {
            if (i.Store)
            {
                using var t = Registry.CurrentUser.OpenSubKey(i.Keep, true);
                t?.SetValue("State", on ? 2 : 1, RegistryValueKind.DWord);
                return t is not null;
            }
            var b = StartupSwitch.Bytes(on, DateTime.UtcNow);
            if (!i.Everyone)
            {
                using var a = Registry.CurrentUser.CreateSubKey(i.Keep);
                a.SetValue(i.Entry, b, RegistryValueKind.Binary);
                return true;
            }
            if (i.Entry.Contains('"')) return false;
            return Elevated.Run("reg.exe", ["add", @"HKLM\" + i.Keep, "/v", i.Entry, "/t", "REG_BINARY", "/d", Convert.ToHexString(b), "/f"]);
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }
}

/// <summary>One of Windows' own tools, after Windows asked the user. Only fixed tools from System32, never what a list names.</summary>
internal static class Elevated
{
    public static bool Run(string tool, IReadOnlyList<string> args)
    {
        try
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, tool)) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
            foreach (var a in args) start.ArgumentList.Add(a);
            using var p = Process.Start(start);
            return p is not null && p.WaitForExit(30000) && p.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception) { return false; } // the user said no
    }
}
