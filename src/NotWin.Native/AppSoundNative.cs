using System.Runtime.InteropServices;

namespace NotWin.Native;

/// <param name="Pid">0: Windows' own sounds.</param>
public sealed record AppSound(uint Pid, int Percent, bool Muted, bool Playing);

/// <summary>Each program's own volume on the default output (Windows' volume mixer). Call off the UI thread. COM by vtable slot, as in <see cref="AudioVolumeWatcher"/>.</summary>
public static unsafe class AppSoundNative
{
    private static readonly Guid Enumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E"), IEnumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6"),
        IManager2 = new("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), IControl2 = new("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), ISimpleVolume = new("87CE5498-68D6-44E5-9215-6DA47EF883D8");

    public static List<AppSound> Read()
    {
        var list = new List<AppSound>();
        Each((pid, volume, state) =>
        {
            float level;
            int muted;
            if (((delegate* unmanaged[Stdcall]<nint, float*, int>)Slot(volume, 4))(volume, &level) < 0 || ((delegate* unmanaged[Stdcall]<nint, int*, int>)Slot(volume, 6))(volume, &muted) < 0) return;
            list.Add(new(pid, (int)Math.Round(level * 100), muted != 0, state == 1));
        });
        return list;
    }

    public static void SetVolume(IReadOnlyCollection<uint> pids, int percent) => Each((pid, volume, _) =>
    {
        if (pids.Contains(pid)) ((delegate* unmanaged[Stdcall]<nint, float, Guid*, int>)Slot(volume, 3))(volume, Math.Clamp(percent, 0, 100) / 100f, null);
    });

    public static void SetMuted(IReadOnlyCollection<uint> pids, bool muted) => Each((pid, volume, _) =>
    {
        if (pids.Contains(pid)) ((delegate* unmanaged[Stdcall]<nint, int, Guid*, int>)Slot(volume, 5))(volume, muted ? 1 : 0, null);
    });

    private static void* Slot(nint o, int n) => (*(void***)o)[n];
    private static void Drop(nint o) { if (o != 0) Marshal.Release(o); }

    // 0: not running, 1: playing, 2: over
    private static void Each(Action<uint, nint, int> act)
    {
        nint devices = 0, device = 0, manager = 0, sessions = 0;
        try
        {
            var (c, i, m) = (Enumerator, IEnumerator, IManager2);
            if (CoCreateInstance(&c, 0, 1, &i, &devices) < 0) return;
            if (((delegate* unmanaged[Stdcall]<nint, int, int, nint*, int>)Slot(devices, 4))(devices, 0, 0, &device) < 0) return;
            if (((delegate* unmanaged[Stdcall]<nint, Guid*, uint, nint, nint*, int>)Slot(device, 3))(device, &m, 23, 0, &manager) < 0) return;
            if (((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(manager, 5))(manager, &sessions) < 0) return;
            int n;
            if (((delegate* unmanaged[Stdcall]<nint, int*, int>)Slot(sessions, 3))(sessions, &n) < 0) return;
            for (var k = 0; k < n; k++)
            {
                nint control = 0, control2 = 0, volume = 0;
                try
                {
                    if (((delegate* unmanaged[Stdcall]<nint, int, nint*, int>)Slot(sessions, 4))(sessions, k, &control) < 0) continue;
                    int state;
                    if (((delegate* unmanaged[Stdcall]<nint, int*, int>)Slot(control, 3))(control, &state) < 0 || state == 2) continue;
                    var (g2, gv) = (IControl2, ISimpleVolume);
                    if (Marshal.QueryInterface(control, in g2, out control2) < 0 || Marshal.QueryInterface(control, in gv, out volume) < 0) continue;
                    uint pid = 0;
                    ((delegate* unmanaged[Stdcall]<nint, uint*, int>)Slot(control2, 14))(control2, &pid);
                    if (((delegate* unmanaged[Stdcall]<nint, int>)Slot(control2, 15))(control2) == 0) pid = 0; // Windows' own sounds
                    act(pid, volume, state);
                }
                finally { Drop(volume); Drop(control2); Drop(control); }
            }
        }
        finally { Drop(sessions); Drop(manager); Drop(device); Drop(devices); }
    }

    [DllImport("ole32.dll")] private static extern int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, nint* made);
}
