using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace NotWin.Native;

/// <summary>
/// The Windows desktop wallpaper (spec §6.7: chosen in Settings). Only <see cref="Apply"/> changes anything, and only
/// when the user picks a wallpaper.
/// </summary>
public static class WallpaperNative
{
    private const uint SpiGetDeskWallpaper = 0x0073, SpiSetDeskWallpaper = 0x0014, SpifUpdateIniFile = 0x01, SpifSendChange = 0x02;

    /// <summary>The current wallpaper file, or null (solid colour / slideshow / unreadable).</summary>
    public static string? Current()
    {
        var sb = new StringBuilder(1024);
        if (!SystemParametersInfoW(SpiGetDeskWallpaper, (uint)sb.Capacity, sb, 0)) return null;
        var path = sb.ToString();
        return string.IsNullOrWhiteSpace(path) ? null : path;
    }

    /// <summary>
    /// The picture on the desktop now, from Windows' own wallpaper object: the file that was applied, whichever program did
    /// it. Null for a solid colour, a slideshow, a different picture per monitor, or when it can't be read.
    /// </summary>
    public static string? CurrentPicture()
    {
        try
        {
            var desktop = (IDesktopWallpaper)new DesktopWallpaperClass();
            try
            {
                const int slideshowConfigured = 0x2;
                if (desktop.GetStatus(out var status) == 0 && (status & slideshowConfigured) != 0) return null;
                return desktop.GetWallpaper(null, out var path) == 0 && !string.IsNullOrWhiteSpace(path) ? path : null;
            }
            finally { Marshal.ReleaseComObject(desktop); }
        }
        catch (Exception) { return null; }
    }

    /// <summary>Sets <paramref name="path"/> as the wallpaper, stretched to fill (WallpaperStyle 10, no tiling).</summary>
    public static bool Apply(string path)
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", writable: true))
            {
                key?.SetValue("WallpaperStyle", "10");
                key?.SetValue("TileWallpaper", "0");
            }
            return SystemParametersInfoW(SpiSetDeskWallpaper, 0, new StringBuilder(path), SpifUpdateIniFile | SpifSendChange);
        }
        catch (Exception) { return false; }
    }

    /// <summary>
    /// Sets the wallpaper with Explorer's cross-fade (Plan 13 follow-up, user 2026-11-26: "make the wallpaper change
    /// smoother"): the IActiveDesktop path, after asking Progman to make its fade layer (message 0x052C). Runs on its own
    /// STA thread (the COM object needs one); falls back to <see cref="Apply"/> (an instant change) when anything fails.
    /// </summary>
    public static bool ApplyFaded(string path)
    {
        var ok = false;
        var t = new Thread(() =>
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", writable: true))
                {
                    key?.SetValue("WallpaperStyle", "10");
                    key?.SetValue("TileWallpaper", "0");
                }
                var progman = FindWindowW("Progman", null);
                if (progman != 0) SendMessageTimeoutW(progman, 0x052C, 0, 0, 0, 500, out _);
                var desktop = (IActiveDesktop)new ActiveDesktopClass();
                try
                {
                    ok = desktop.SetWallpaper(path, 0) == 0
                         && desktop.ApplyChanges(AdApplyAll | AdApplyForce | AdApplyBufferedRefresh) == 0;
                }
                finally { Marshal.ReleaseComObject(desktop); }
            }
            catch (Exception) { ok = false; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
        if (!t.Join(TimeSpan.FromSeconds(10))) return false;
        return ok || Apply(path);
    }

    private const int AdApplyAll = 0x7, AdApplyForce = 0x8, AdApplyBufferedRefresh = 0x10;

    [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
    private class DesktopWallpaperClass;

    // Only GetWallpaper and GetStatus are called; the others hold their places in the vtable (shobjidl_core.h).
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper();
        [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] out string? path);
        void GetMonitorDevicePathAt();
        void GetMonitorDevicePathCount();
        void GetMonitorRect();
        void SetBackgroundColor();
        void GetBackgroundColor();
        void SetPosition();
        void GetPosition();
        void SetSlideshow();
        void GetSlideshow();
        void SetSlideshowOptions();
        void GetSlideshowOptions();
        void AdvanceSlideshow();
        [PreserveSig] int GetStatus(out int state);
    }

    [ComImport, Guid("75048700-EF1F-11D0-9888-006097DEACF9")]
    private class ActiveDesktopClass;

    // Only the first three methods are called; the vtable order up to them must match shlobj's IActiveDesktop.
    [ComImport, Guid("F490EB00-1240-11D1-9888-006097DEACF9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActiveDesktop
    {
        [PreserveSig] int ApplyChanges(int flags);

        [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] StringBuilder wallpaper, int length, int flags);

        [PreserveSig] int SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string wallpaper, int reserved);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowW(string className, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeoutW(nint hWnd, int msg, nint wParam, nint lParam, int flags, int timeout, out nint result);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SystemParametersInfoW(uint action, uint param, StringBuilder value, uint winIni);
}
