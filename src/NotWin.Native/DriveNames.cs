using System.Runtime.InteropServices;

namespace NotWin.Native;

/// <summary>Windows' own names of the drives: "\Device\HarddiskVolume3" to "C:".</summary>
public static unsafe class DriveNames
{
    public static Dictionary<string, string> Read()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var room = stackalloc char[512];
        for (var c = 'A'; c <= 'Z'; c++)
            if (QueryDosDevice(c + ":", room, 512) != 0) names.TryAdd(new string(room), c + ":");
        return names;
    }

    /// <summary>An external disk calls itself fixed, as the one inside does; what it is connected to tells them apart.</summary>
    public static bool OnUsb(char letter)
    {
        using var h = CreateFile($@"\\.\{letter}:", 0, 3, 0, 3, 0, 0);
        if (h.IsInvalid) return false;
        int* query = stackalloc int[3];
        query[0] = query[1] = query[2] = 0;
        var answer = stackalloc byte[1024];
        return DeviceIoControl(h, 0x2D1400, query, 12, answer, 1024, out var n, 0) && n >= 32 && *(int*)(answer + 28) == 7; // STORAGE_DEVICE_DESCRIPTOR.BusType: USB
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode)] private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint how, uint flags, nint template);
    [DllImport("kernel32.dll")] private static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle device, uint code, void* input, int inputSize, void* output, int outputSize, out int got, nint overlapped);
    [DllImport("kernel32.dll", EntryPoint = "QueryDosDeviceW", CharSet = CharSet.Unicode)] private static extern uint QueryDosDevice(string name, char* target, uint size);
}
