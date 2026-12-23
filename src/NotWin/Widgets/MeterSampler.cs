using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Windows.Threading;
using NotWin.Core.Widgets;
using NotWin.Native;

namespace NotWin.Widgets;

/// <summary>
/// One reading of the machine: cumulative CPU times, memory load, cumulative bytes down / up per network interface
/// (keyed by its id, never its name), and when.
/// </summary>
public sealed record MeterReading((ulong Idle, ulong Kernel, ulong User) Cpu, int RamPercent, IReadOnlyDictionary<string, (long Down, long Up)> Net, TimeSpan At);

/// <summary>
/// System meters' sampler (Plan 13): every 2 s while started, turns two readings into CPU %, RAM % and bytes per second
/// down / up, and keeps the last 30 CPU values (a minute). The first reading only sets the baseline (CPU and network show 0).
/// </summary>
public sealed class MeterSampler : IDisposable
{
    public const int HistoryLength = 30;
    private readonly Func<MeterReading?> _read;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly List<int> _history = [];
    private MeterReading? _last;

    public MeterSampler(Func<MeterReading?> read)
    {
        _read = read;
        _timer.Tick += (_, _) => _ = SampleAsync();
    }

    /// <summary>CPU %, RAM %, bytes/s down, bytes/s up.</summary>
    public event Action<int, int, double, double>? Sampled;

    public IReadOnlyList<int> CpuHistory => _history;

    public bool Running => _timer.IsEnabled;

    public void Start()
    {
        if (Running) return;
        _last = null; // a pause leaves a gap: start a fresh baseline
        Sample();
        _timer.Start();
    }

    public void Stop() => _timer.Stop();

    private bool _reading;

    // Asking Windows about the network takes about 15 ms: long enough to be seen in an animation.
    private async Task SampleAsync()
    {
        if (_reading) return;
        _reading = true;
        try
        {
            var now = await Task.Run(_read);
            if (Running) Take(now);
        }
        catch (Exception e) { Log.Error("meter reading failed", e); }
        finally { _reading = false; }
    }

    public void Sample()
    {
        MeterReading? now;
        try { now = _read(); }
        catch (Exception e)
        {
            Log.Error("meter reading failed", e);
            return;
        }
        Take(now);
    }

    private void Take(MeterReading? now)
    {
        if (now is null) return;
        var before = _last;
        _last = now;
        int cpu = 0;
        double down = 0, up = 0;
        if (before is not null)
        {
            cpu = MeterMath.CpuPercent(before.Cpu, now.Cpu);
            var dt = now.At - before.At;
            var (moved, sent) = MeterMath.NetDelta(before.Net, now.Net); // per interface: an adapter coming up is no spike
            down = MeterMath.NetRate(0, moved, dt);
            up = MeterMath.NetRate(0, sent, dt);
            _history.Add(cpu);
            if (_history.Count > HistoryLength) _history.RemoveAt(0);
        }
        Sampled?.Invoke(cpu, now.RamPercent, down, up);
    }

    /// <summary>
    /// This PC: GetSystemTimes, GlobalMemoryStatusEx and the byte counters of every network interface that is up
    /// (loopback and tunnels left out). Adapter names are never read out.
    /// </summary>
    public static MeterReading? ReadSystem()
    {
        if (SystemNative.SystemTimes() is not { } cpu || SystemNative.MemoryLoad() is not { } ram) return null;
        var net = new Dictionary<string, (long Down, long Up)>();
        foreach (var n in Adapters())
        {
            if (n.OperationalStatus != OperationalStatus.Up
                || n.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            try
            {
                var s = n.GetIPStatistics();
                net[n.Id] = (s.BytesReceived, s.BytesSent);
            }
            catch (NetworkInformationException) { } // an adapter going away mid-read
        }
        return new MeterReading(cpu, ram, net, TimeSpan.FromTicks(Stopwatch.GetTimestamp() * TimeSpan.TicksPerSecond / Stopwatch.Frequency));
    }

    private static (NetworkInterface[] List, long Until)? s_adapters;

    static MeterSampler() => NetworkChange.NetworkAddressChanged += (_, _) => s_adapters = null;

    // Listing them is the slow part, their counters are quick: the list is kept until a connection changes, half a minute at most.
    private static NetworkInterface[] Adapters()
    {
        if (s_adapters is { } a && Environment.TickCount64 < a.Until) return a.List;
        var list = NetworkInterface.GetAllNetworkInterfaces();
        s_adapters = (list, Environment.TickCount64 + 30_000);
        return list;
    }

    public void Dispose() => _timer.Stop();
}
