using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using Microsoft.Win32;
using NotWin.Core.Tasks;
using NotWin.Native;

namespace NotWin.Apps.Tasks;

/// <param name="Started">Tells a process from a later one with the same number.</param>
internal sealed record ProcessLine(int Id, long Started, string Name, string File, double Cpu, long Memory, double Disk, double Graphics, int Threads, bool System);

/// <param name="Window">The window that comes forward; 0: none.</param>
internal sealed record AppLine(AppRow Row, string File, nint Window, bool Hung);

internal sealed record DiskNow(string Name, double Busy, double Read, double Write);
internal sealed record NetNow(string Name, string Kind, string Address, long Speed, double Down, double Up);

/// <summary>One look at the PC; percents are 0 to 100, rates bytes a second.</summary>
internal sealed record MachineNow
{
    public double Cpu { get; init; }
    public double Ghz { get; init; }
    public IReadOnlyList<double> EachCore { get; init; } = [];
    public MemoryNow Memory { get; init; } = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    public double Graphics { get; init; }
    public IReadOnlyList<(string Name, double Share)> Engines { get; init; } = [];
    public long GraphicsMemory { get; init; }
    public long SharedMemory { get; init; }
    public IReadOnlyList<DiskNow> Disks { get; init; } = [];
    public IReadOnlyList<NetNow> Nets { get; init; } = [];
    public IReadOnlyList<ProcessLine> Processes { get; init; } = [];
    public IReadOnlyList<AppLine> Apps { get; init; } = [];
    public AppRow Rest { get; init; } = new("", "Windows and background", "", 0, 0, 0, []);
    public TimeSpan Up { get; init; }
    public double Disk => Disks.Count == 0 ? 0 : Disks.Max(d => d.Busy);
    public double Used => Memory.Total == 0 ? 0 : 1 - (double)Memory.Free / Memory.Total;
}

/// <summary>What does not change while the PC runs.</summary>
internal sealed record MachineFacts(string Processor, double BaseGhz, CoreFacts Cores, MemoryModules? Modules, IReadOnlyList<(string Name, string Driver, long Memory)> Graphics);

/// <summary>Reads all of it, off the window's thread. Names and paths are never logged.</summary>
internal sealed class Reader : IDisposable
{
    private const string Utility = @"\Processor Information(*)\% Processor Utility", Performance = @"\Processor Information(_Total)\% Processor Performance", Engine = @"\GPU Engine(*)\Utilization Percentage",
        Dedicated = @"\GPU Adapter Memory(*)\Dedicated Usage", Shared = @"\GPU Adapter Memory(*)\Shared Usage", Idle = @"\PhysicalDisk(*)\% Idle Time", ReadRate = @"\PhysicalDisk(*)\Disk Read Bytes/sec", WriteRate = @"\PhysicalDisk(*)\Disk Write Bytes/sec";
    private readonly Counters _counters = new(Utility, Performance, Engine, Dedicated, Shared, Idle, ReadRate, WriteRate);
    private readonly ProcessTable _table = new();
    private readonly Dictionary<(int, long), string> _files = [];
    private readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (long Down, long Up)> _net = [];
    private long _netAt;

    public MachineFacts Facts { get; } = ReadFacts();

    private static MachineFacts ReadFacts()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        var cards = new List<(string, string, long)>();
        using (var all = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
            foreach (var n in all?.GetSubKeyNames() ?? [])
            {
                if (n.Length != 4) continue;
                try
                {
                    using var c = all!.OpenSubKey(n);
                    if (c?.GetValue("DriverDesc") is string name && !name.StartsWith("Microsoft", StringComparison.Ordinal)) cards.Add((name, c.GetValue("DriverVersion") as string ?? "", c.GetValue("HardwareInformation.qwMemorySize") is long m ? m : 0));
                }
                catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException) { }
            }
        return new((k?.GetValue("ProcessorNameString") as string ?? "Processor").Trim(), (k?.GetValue("~MHz") is int mhz ? mhz : 0) / 1000.0, MachineNative.Cores(), MachineNative.Modules(), [.. cards.DistinctBy(c => c.Item1)]);
    }

    public MachineNow Look()
    {
        _counters.Collect();
        var all = MachineNative.Processes();
        var rows = _table.Next(all, DateTime.UtcNow.Ticks, Environment.ProcessorCount);
        var utility = _counters.Read(Utility);
        var (graphics, engines, byProcess) = Graphics();
        var alive = all.ToDictionary(p => p.Id, p => p.Started);

        string FileOf(int id)
        {
            var key = (id, alive.GetValueOrDefault(id));
            if (!_files.TryGetValue(key, out var f)) _files[key] = f = id <= 4 ? "" : WindowListNative.GetProcessPath((uint)id) ?? "";
            return f;
        }

        var lines = new List<ProcessLine>(rows.Count);
        foreach (var r in rows)
        {
            if (r.Id == 0) continue;
            var file = FileOf(r.Id);
            lines.Add(new(r.Id, alive.GetValueOrDefault(r.Id), NameOf(file, r.Name), file, r.Cpu, r.Memory, r.Disk, byProcess.GetValueOrDefault(r.Id), r.Threads, r.Session == 0));
        }
        foreach (var gone in _files.Keys.Where(k => alive.GetValueOrDefault(k.Item1, -1) != k.Item2).ToList()) _files.Remove(gone);

        var windows = new List<(int, string, string)>();
        var first = new Dictionary<string, (nint Window, string File, bool Hung)>();
        foreach (var w in WindowListNative.EnumerateAppWindows(0))
        {
            var pid = (int)w.Pid;
            var file = FileOf(pid);
            // A Store app's window belongs to Windows' frame: the app itself is inside it.
            if (file.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) && WindowListNative.FindChild(w.Handle, "Windows.UI.Core.CoreWindow") is not 0 and var core)
                (pid, file) = ((int)WindowListNative.GetPid(core), FileOf((int)WindowListNative.GetPid(core)));
            if (!alive.ContainsKey(pid)) continue;
            var key = file.Length > 0 ? file : pid.ToString(System.Globalization.CultureInfo.InvariantCulture);
            windows.Add((pid, key, file.Length > 0 ? NameOf(file, Path.GetFileName(file)) : w.Title));
            var hung = MachineNative.IsHung(w.Handle);
            if (!first.TryGetValue(key, out var had)) first[key] = (w.Handle, file, hung);
            else if (hung) first[key] = had with { Hung = true };
        }
        var apps = ProcessTable.Apps(rows, windows, out var rest);

        var idle = _counters.Read(Idle);
        var (read, write) = (_counters.Read(ReadRate).ToLookup(x => x.Name, x => x.Value), _counters.Read(WriteRate).ToLookup(x => x.Name, x => x.Value));
        return new()
        {
            Cpu = Math.Min(100, utility.FirstOrDefault(u => u.Name == "_Total") is { Name: not null } t ? t.Value : rows.Where(r => r.Id != 0).Sum(r => r.Cpu)),
            EachCore = [.. utility.Where(u => !u.Name.Contains("_Total")).OrderBy(u => int.TryParse(u.Name.Split(',')[^1], out var n) ? n : 0).Select(u => Math.Min(100, u.Value))],
            Ghz = Facts.BaseGhz * (_counters.One(Performance) ?? 100) / 100,
            Memory = MachineNative.Memory() ?? new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0),
            Graphics = graphics, Engines = engines,
            GraphicsMemory = (long)_counters.Read(Dedicated).Sum(x => x.Value), SharedMemory = (long)_counters.Read(Shared).Sum(x => x.Value),
            Disks = [.. idle.Where(d => d.Name != "_Total").Select(d => new DiskNow(d.Name, Math.Clamp(100 - d.Value, 0, 100), read[d.Name].FirstOrDefault(), write[d.Name].FirstOrDefault())).OrderBy(d => d.Name, StringComparer.Ordinal)],
            Nets = Network(), Processes = lines, Rest = rest,
            Apps = [.. apps.Select(a => new AppLine(a, first[a.Key].File, first[a.Key].Window, first[a.Key].Hung))],
            Up = TimeSpan.FromMilliseconds(Environment.TickCount64),
        };
    }

    // Each process has its own line for every engine; the busiest engine is what Windows calls the graphics' load.
    private (double, List<(string, double)>, Dictionary<int, double>) Graphics()
    {
        var engines = new Dictionary<(string Card, string Kind), double>();
        var mine = new Dictionary<(int Id, string Kind), double>();
        foreach (var (name, value) in _counters.Read(Engine))
        {
            if (value <= 0) continue;
            var kind = name.LastIndexOf("engtype_", StringComparison.Ordinal) is > 0 and var i ? name[(i + 8)..] : "";
            var luid = name.IndexOf("luid_", StringComparison.Ordinal) is > 0 and var l ? name[l..Math.Max(l, name.IndexOf("_engtype", StringComparison.Ordinal))] : ""; // one engine of one card
            engines[(luid, kind)] = engines.GetValueOrDefault((luid, kind)) + value;
            if (name.StartsWith("pid_", StringComparison.Ordinal) && int.TryParse(name.AsSpan(4, Math.Max(0, name.IndexOf('_', 4) - 4)), out var id)) mine[(id, kind)] = mine.GetValueOrDefault((id, kind)) + value;
        }
        var kinds = engines.GroupBy(e => e.Key.Kind).Select(g => (g.Key, Math.Min(100, g.Max(e => e.Value)))).OrderByDescending(g => g.Item2).ToList();
        return (kinds.Count == 0 ? 0 : kinds[0].Item2, kinds, mine.GroupBy(m => m.Key.Id).ToDictionary(g => g.Key, g => Math.Min(100, g.Max(m => m.Value))));
    }

    private List<NetNow> Network()
    {
        var now = Stopwatch.GetTimestamp();
        var span = _netAt == 0 ? 0 : Stopwatch.GetElapsedTime(_netAt, now).TotalSeconds;
        _netAt = now;
        var list = new List<NetNow>();
        try
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var p = n.GetIPProperties();
                if (p.GatewayAddresses.Count == 0) continue;
                var s = n.GetIPStatistics();
                var had = _net.TryGetValue(n.Id, out var b);
                _net[n.Id] = (s.BytesReceived, s.BytesSent);
                var address = p.UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?.Address.ToString() ?? "";
                list.Add(new(n.Name, n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : "Cable", address, n.Speed, had && span > 0 ? Math.Max(0, s.BytesReceived - b.Down) / span : 0, had && span > 0 ? Math.Max(0, s.BytesSent - b.Up) / span : 0));
            }
        }
        catch (NetworkInformationException) { } // it is changing just now
        return list;
    }

    private string NameOf(string file, string otherwise)
    {
        if (file.Length == 0) return otherwise;
        if (_names.TryGetValue(file, out var n)) return n;
        try { n = FileVersionInfo.GetVersionInfo(file).FileDescription?.Trim(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return _names[file] = n is { Length: > 0 } ? n : Path.GetFileNameWithoutExtension(file);
    }

    public void Dispose() => _counters.Dispose();
}
