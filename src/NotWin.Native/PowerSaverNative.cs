using System.Runtime.InteropServices;

namespace NotWin.Native;

/// <summary>Windows' energy saver on battery. There is no call to switch it; the charge it starts at is an ordinary power setting (powercfg ESBATTTHRESHOLD).</summary>
public static unsafe class PowerSaverNative
{
    private static readonly Guid Saver = new("de830923-a562-41af-a086-e3a2c6bad2da"), StartsAt = new("e69653ca-cf7f-4f05-aa73-cb833fa90ad4");

    /// <param name="On">Windows is saving now.</param>
    public readonly record struct Status(bool HasBattery, bool PluggedIn, int Percent, bool On);

    public static Status Now()
    {
        if (!GetSystemPowerStatus(out var s)) return default;
        return new((s.Battery & 128) == 0 && s.Percent <= 100, s.Ac == 1, s.Percent, s.Saver == 1);
    }

    /// <summary>The charge below which it starts; null: this PC has no such setting.</summary>
    public static int? Threshold()
    {
        if (PowerGetActiveScheme(0, out var scheme) != 0) return null;
        try
        {
            var (g, v) = (Saver, StartsAt);
            return PowerReadDCValueIndex(0, scheme, &g, &v, out var at) == 0 ? (int)at : null;
        }
        finally { LocalFree(scheme); }
    }

    public static bool SetThreshold(int percent)
    {
        if (PowerGetActiveScheme(0, out var scheme) != 0) return false;
        try
        {
            var (g, v) = (Saver, StartsAt);
            return PowerWriteDCValueIndex(0, scheme, &g, &v, (uint)Math.Clamp(percent, 0, 100)) == 0 && PowerSetActiveScheme(0, scheme) == 0; // set again: only then Windows reads it
        }
        finally { LocalFree(scheme); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus { public byte Ac, Battery, Percent, Saver; public int Left, Full; }

    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetSystemPowerStatus(out PowerStatus s);
    [DllImport("kernel32.dll")] private static extern nint LocalFree(nint p);
    [DllImport("powrprof.dll")] private static extern int PowerGetActiveScheme(nint root, out nint scheme);
    [DllImport("powrprof.dll")] private static extern int PowerSetActiveScheme(nint root, nint scheme);
    [DllImport("powrprof.dll")] private static extern int PowerReadDCValueIndex(nint root, nint scheme, Guid* group, Guid* setting, out uint value);
    [DllImport("powrprof.dll")] private static extern int PowerWriteDCValueIndex(nint root, nint scheme, Guid* group, Guid* setting, uint value);
}
