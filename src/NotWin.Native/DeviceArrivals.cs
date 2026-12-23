using System.Runtime.InteropServices;

namespace NotWin.Native;

/// <summary>
/// Tells when a pen drive or a phone was connected. Windows announces both to a top-level window: a drive by its letter,
/// a phone (MTP, no letter) by the name of its interface. Create on the UI thread and feed it the window's messages.
/// </summary>
public sealed class DeviceArrivals : IDisposable
{
    private const int DeviceChange = 0x0219, Arrived = 0x8000, Volume = 2, Interface = 5;
    private static readonly Guid Portable = new("6AC27878-A6FA-4155-BA85-F98F491D4F33");
    private readonly nint _notice;

    /// <param name="window">A top-level window, never shown.</param>
    public DeviceArrivals(nint window)
    {
        var filter = new Filter { Size = Marshal.SizeOf<Filter>(), Type = Interface, Class = Portable };
        _notice = RegisterDeviceNotification(window, ref filter, 0);
    }

    public bool Installed => _notice != 0;

    /// <summary>What a message announces: "E:\" for a drive, the interface's name for a phone; null: nothing to show.</summary>
    public static string? Read(int msg, nint w, nint l)
    {
        if (msg != DeviceChange || w != Arrived || l == 0) return null;
        switch (Marshal.ReadInt32(l, 4))
        {
            case Volume:
                var (letters, flags) = (Marshal.ReadInt32(l, 12), Marshal.ReadInt16(l, 16));
                return letters == 0 || (flags & 2) != 0 ? null : (char)('A' + System.Numerics.BitOperations.TrailingZeroCount(letters)) + @":\"; // 2: a network drive
            case Interface:
                if (Marshal.PtrToStructure<Guid>(l + 12) != Portable) return null;
                // A pen drive announces itself here a second time, under this name.
                return Marshal.PtrToStringUni(l + 28) is { Length: > 0 } name && !name.Contains("wpdbusenum", StringComparison.OrdinalIgnoreCase) ? name : null;
            default: return null;
        }
    }

    public void Dispose() { if (_notice != 0) UnregisterDeviceNotification(_notice); }

    [StructLayout(LayoutKind.Sequential)] private struct Filter { public int Size, Type, Reserved; public Guid Class; public int Name; }
    [DllImport("user32.dll", EntryPoint = "RegisterDeviceNotificationW", SetLastError = true)] private static extern nint RegisterDeviceNotification(nint window, ref Filter filter, uint flags);
    [DllImport("user32.dll")] private static extern bool UnregisterDeviceNotification(nint notice);
}
