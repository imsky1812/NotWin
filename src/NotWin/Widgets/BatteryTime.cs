using System.Runtime.InteropServices;

namespace NotWin.Widgets;

/// <summary>Windows' own estimate of the laptop battery's time left.</summary>
internal static class BatteryTime
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte AcLine, BatteryFlag, BatteryPercent, SystemStatus;
        public int LifeSeconds, FullLifeSeconds;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);

    /// <summary>Null when Windows has no estimate (plugged in, just unplugged, no battery).</summary>
    public static int? MinutesLeft() => GetSystemPowerStatus(out var s) && s.LifeSeconds > 0 ? s.LifeSeconds / 60 : null;
}
