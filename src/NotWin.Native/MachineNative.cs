using System.Runtime.InteropServices;
using NotWin.Core.Tasks;

namespace NotWin.Native;

public sealed record MemoryNow(long Total, long Free, long Committed, long CommitLimit, long Cached, long Paged, long NonPaged, int Handles, int Processes, int Threads);
public sealed record CoreFacts(int Sockets, int Cores, int Logical, long L1, long L2, long L3, bool Virtual);
public sealed record ServiceRow(string Name, string Shown, int State, int Pid)
{
    public string Says => State switch { 1 => "Stopped", 2 => "Starting", 3 => "Stopping", 4 => "Running", 5 or 6 => "Resuming or pausing", 7 => "Paused", _ => "" };
}

/// <summary>Everything the Tasks program reads about the PC, as a normal user.</summary>
public static unsafe class MachineNative
{
    private static nint _room;
    private static int _roomSize = 1 << 20;

    /// <summary>All processes in one call; not for several threads at a time.</summary>
    public static List<ProcessReading> Processes()
    {
        if (_room == 0) _room = Marshal.AllocHGlobal(_roomSize);
        int status;
        while ((status = NtQuerySystemInformation(5, _room, _roomSize, out var need)) == unchecked((int)0xC0000004))
        {
            _roomSize = Math.Max(_roomSize * 2, need + 65536);
            Marshal.FreeHGlobal(_room);
            _room = Marshal.AllocHGlobal(_roomSize);
        }
        var all = new List<ProcessReading>();
        if (status != 0) return all;
        for (var p = (byte*)_room; ; p += *(uint*)p)
        {
            var id = (int)*(long*)(p + 80);
            var name = id == 0 ? "Idle" : *(ushort*)(p + 56) == 0 ? "System" : new string(*(char**)(p + 64), 0, *(ushort*)(p + 56) / 2);
            all.Add(new(id, (int)*(long*)(p + 88), name, *(long*)(p + 40) + *(long*)(p + 48), *(long*)(p + 8), *(long*)(p + 232) + *(long*)(p + 240), *(long*)(p + 32), *(int*)(p + 4), *(int*)(p + 100)));
            if (*(uint*)p == 0) return all;
        }
    }

    public static MemoryNow? Memory()
    {
        var i = new PerformanceInformation { Size = Marshal.SizeOf<PerformanceInformation>() };
        if (!GetPerformanceInfo(ref i, i.Size)) return null;
        var page = (long)i.PageSize;
        return new((long)i.PhysicalTotal * page, (long)i.PhysicalAvailable * page, (long)i.CommitTotal * page, (long)i.CommitLimit * page, (long)i.SystemCache * page, (long)i.KernelPaged * page, (long)i.KernelNonpaged * page, i.HandleCount, i.ProcessCount, i.ThreadCount);
    }

    public static CoreFacts Cores()
    {
        var size = 0;
        GetLogicalProcessorInformation(null, ref size);
        var b = new byte[size];
        var (sockets, cores) = (0, 0);
        var cache = new long[4];
        fixed (byte* p = b)
            if (GetLogicalProcessorInformation(p, ref size))
                for (var at = 0; at + 32 <= size; at += 32)
                    switch (*(int*)(p + at + 8))
                    {
                        case 0: cores++; break;
                        case 3: sockets++; break;
                        case 2: cache[Math.Min(3, (int)p[at + 16])] += *(uint*)(p + at + 20); break;
                    }
        var hosted = System.Runtime.Intrinsics.X86.X86Base.IsSupported && System.Runtime.Intrinsics.X86.X86Base.CpuId(1, 0).Ecx < 0; // Windows itself runs on its own virtual machine layer
        return new(sockets, cores, Environment.ProcessorCount, cache[1], cache[2], cache[3], hosted || IsProcessorFeaturePresent(21));
    }

    public static MemoryModules? Modules()
    {
        const uint rsmb = 0x52534D42;
        var n = GetSystemFirmwareTable(rsmb, 0, null, 0);
        if (n == 0) return null;
        var b = new byte[n];
        fixed (byte* p = b) GetSystemFirmwareTable(rsmb, 0, p, n);
        return MemoryModules.Read(b);
    }

    // ---- one process

    public sealed record ProcessState(int Priority, nint Affinity, nint AllCores, bool Efficient);

    public static ProcessState? StateOf(int id)
    {
        var h = OpenProcess(0x1000, false, id);
        if (h == 0) return null;
        try
        {
            GetProcessAffinityMask(h, out var mine, out var all);
            var t = new Throttling { Version = 1 };
            var efficient = GetProcessInformation(h, 4, ref t, sizeof(Throttling)) && (t.State & 1) != 0;
            return new(GetPriorityClass(h), mine, all, efficient);
        }
        finally { CloseHandle(h); }
    }

    /// <summary>Null: done; else what Windows said (5: not allowed).</summary>
    public static int? SetPriority(int id, int priority) => With(id, 0x200, h => SetPriorityClass(h, priority));
    public static int? SetAffinity(int id, nint cores) => With(id, 0x200, h => SetProcessAffinityMask(h, cores));

    /// <summary>Windows' efficiency mode: the lowest priority on the slowest clock.</summary>
    public static int? SetEfficient(int id, bool on) => With(id, 0x200, h =>
    {
        var t = new Throttling { Version = 1, Mask = 1, State = on ? 1u : 0 };
        return SetProcessInformation(h, 4, ref t, sizeof(Throttling)) && SetPriorityClass(h, on ? 0x40 : 0x20);
    });

    /// <summary>Ends a process at once. The start time makes sure that it is still the one that was seen.</summary>
    public static int? End(int id, long started) => With(id, 0x1, h =>
    {
        if (started != 0 && GetProcessTimes(h, out var at, out _, out _, out _) && at != started) return true; // gone already, its number is another's now
        return TerminateProcess(h, 1);
    });

    /// <summary>Windows stops with a blue screen when this one ends.</summary>
    public static bool IsCritical(int id)
    {
        if (id is 0 or 4) return true;
        var h = OpenProcess(0x1000, false, id);
        if (h == 0) return false;
        try { return IsProcessCritical(h, out var critical) && critical; }
        finally { CloseHandle(h); }
    }

    private static int? With(int id, uint access, Func<nint, bool> act)
    {
        var h = OpenProcess(access | 0x1000, false, id);
        if (h == 0) return Marshal.GetLastWin32Error() is 87 ? null : Marshal.GetLastWin32Error(); // 87: it has ended
        try { return act(h) ? null : Marshal.GetLastWin32Error(); }
        finally { CloseHandle(h); }
    }

    public static bool IsHung(nint window) => IsHungAppWindow(window);

    // ---- services

    public static List<ServiceRow> Services()
    {
        var list = new List<ServiceRow>();
        var scm = OpenSCManagerW(null, null, 0x4);
        if (scm == 0) return list;
        try
        {
            var from = 0;
            EnumServicesStatusExW(scm, 0, 0x30, 3, null, 0, out var need, out _, ref from, null);
            var b = new byte[need + 4096];
            from = 0;
            fixed (byte* p = b)
                if (EnumServicesStatusExW(scm, 0, 0x30, 3, p, b.Length, out _, out var n, ref from, null))
                    for (var i = 0; i < n; i++)
                    {
                        var e = p + i * 56;
                        list.Add(new(new string(*(char**)e), new string(*(char**)(e + 8)), *(int*)(e + 20), *(int*)(e + 44)));
                    }
        }
        finally { CloseServiceHandle(scm); }
        return list;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Throttling { public uint Version, Mask, State; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PerformanceInformation
    {
        public int Size;
        public nuint CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache, KernelTotal, KernelPaged, KernelNonpaged, PageSize;
        public int HandleCount, ProcessCount, ThreadCount;
    }

    [DllImport("ntdll.dll")] private static extern int NtQuerySystemInformation(int kind, nint buffer, int size, out int need);
    [DllImport("psapi.dll", SetLastError = true)] private static extern bool GetPerformanceInfo(ref PerformanceInformation info, int size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetLogicalProcessorInformation(byte* buffer, ref int size);
    [DllImport("kernel32.dll")] private static extern bool IsProcessorFeaturePresent(int feature);
    [DllImport("kernel32.dll")] private static extern uint GetSystemFirmwareTable(uint provider, uint table, byte* buffer, uint size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateProcess(nint h, int code);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(nint h, out long created, out long exit, out long kernel, out long user);
    [DllImport("kernel32.dll")] private static extern int GetPriorityClass(nint h);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetPriorityClass(nint h, int priority);
    [DllImport("kernel32.dll")] private static extern bool GetProcessAffinityMask(nint h, out nint mine, out nint all);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetProcessAffinityMask(nint h, nint cores);
    [DllImport("kernel32.dll")] private static extern bool GetProcessInformation(nint h, int kind, ref Throttling t, int size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetProcessInformation(nint h, int kind, ref Throttling t, int size);
    [DllImport("kernel32.dll")] private static extern bool IsProcessCritical(nint h, out bool critical);
    [DllImport("user32.dll")] private static extern bool IsHungAppWindow(nint window);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint OpenSCManagerW(string? machine, string? database, uint access);
    [DllImport("advapi32.dll")] private static extern bool CloseServiceHandle(nint h);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool EnumServicesStatusExW(nint scm, int level, int type, int state, byte* buffer, int size, out int need, out int count, ref int resume, string? group);
}

/// <summary>Windows' performance counters, by their English names on every PC. A counter this PC lacks gives nothing.</summary>
public sealed unsafe class Counters : IDisposable
{
    private nint _query;
    private readonly Dictionary<string, nint> _counters = [];

    public Counters(params string[] paths)
    {
        if (PdhOpenQueryW(null, 0, out _query) != 0) return;
        foreach (var p in paths) if (PdhAddEnglishCounterW(_query, p, 0, out var c) == 0) _counters[p] = c;
        PdhCollectQueryData(_query);
    }

    /// <summary>Rates are over the time since the last call.</summary>
    public void Collect() { if (_query != 0) PdhCollectQueryData(_query); }

    public List<(string Name, double Value)> Read(string path)
    {
        var list = new List<(string, double)>();
        if (!_counters.TryGetValue(path, out var c)) return list;
        const uint number = 0x200 | 0x8000; // as a double, not cut at 100
        var size = 0;
        if (PdhGetFormattedCounterArrayW(c, number, ref size, out _, null) != 0x800007D2 || size == 0) return list;
        var b = new byte[size];
        fixed (byte* p = b)
            if (PdhGetFormattedCounterArrayW(c, number, ref size, out var n, p) == 0)
                for (var i = 0; i < n; i++)
                {
                    var e = p + i * 24;
                    if (*(uint*)(e + 8) <= 1) list.Add((new string(*(char**)e), *(double*)(e + 16)));
                }
        return list;
    }

    public double? One(string path) => Read(path) is [var one, ..] ? one.Value : null;

    public void Dispose()
    {
        if (_query != 0) PdhCloseQuery(_query);
        _query = 0;
        _counters.Clear();
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? source, nint user, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(nint query, string path, nint user, out nint counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] private static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref int size, out int count, byte* items);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(nint query);
}
