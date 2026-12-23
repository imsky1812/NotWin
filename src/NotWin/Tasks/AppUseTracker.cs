using System.Diagnostics;
using NotWin.Core.Tasks;
using NotWin.Native;

namespace NotWin.Tasks;

/// <summary>
/// Counts what the programs use while the shell runs, for Tasks' history and startup pages: Windows keeps the same figures but
/// only gives them to administrators. A look a minute, off the window's thread; right after signing in every five seconds, for two minutes.
/// </summary>
internal sealed class AppUseTracker : IDisposable
{
    private static readonly TimeSpan Measured = TimeSpan.FromMinutes(2), Late = TimeSpan.FromMinutes(1);
    private readonly string _dir;
    private readonly object _gate = new();
    private readonly AppUseLog _log;
    private readonly Dictionary<(int, long), string> _keys = [];
    private readonly Timer _timer;
    private StartMeter? _meter;
    private long _signedIn;
    private DateTime _saved = DateTime.Now, _sampled;
    private bool _kept, _over;

    public AppUseTracker(string dir)
    {
        _dir = dir;
        _log = new(AppUseStore.Load(dir), DateOnly.FromDateTime(DateTime.Now));
        _kept = AppUseStore.Exists(dir);
        _timer = new(_ => Tick(), null, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    private void Tick()
    {
        lock (_gate)
        {
            if (_over) return;
            try
            {
                var all = Look();
                var now = DateTime.Now;
                if (_sampled == default) Begin(all);
                if (now - _sampled > TimeSpan.FromSeconds(55)) { _log.Sample(all, now); _sampled = now; }
                if (_meter is { } m)
                {
                    m.Sample(all);
                    if (DateTime.UtcNow.ToFileTimeUtc() - _signedIn >= Measured.Ticks)
                    {
                        _log.Started(m.Result(), now);
                        _meter = null;
                        Save(now);
                    }
                }
                if (now - _saved > TimeSpan.FromMinutes(5)) Save(now);
            }
            catch (Exception e) { Log.Error("counting the programs' use failed", e); }
            _timer.Change(TimeSpan.FromSeconds(_meter is null ? 60 : 5), Timeout.InfiniteTimeSpan);
        }
    }

    // sihost.exe is the first of the user's own programs. A shell started long after it has missed the others.
    private void Begin(List<(ProcessReading Process, string Key)> all)
    {
        var session = Process.GetCurrentProcess().SessionId;
        _signedIn = all.Where(a => a.Process.Session == session && a.Process.Name.Equals("sihost.exe", StringComparison.OrdinalIgnoreCase)).Select(a => a.Process.Started).DefaultIfEmpty(0).Min();
        if (_signedIn > 0 && DateTime.UtcNow.ToFileTimeUtc() - _signedIn < Late.Ticks) _meter = new(_signedIn);
    }

    private List<(ProcessReading, string)> Look()
    {
        var all = MachineNative.Processes();
        var list = new List<(ProcessReading, string)>(all.Count);
        var alive = new HashSet<(int, long)>();
        foreach (var p in all)
        {
            var id = (p.Id, p.Started);
            alive.Add(id);
            if (!_keys.TryGetValue(id, out var key)) _keys[id] = key = AppKey.Of(p.Id <= 4 ? "" : WindowListNative.GetProcessPath((uint)p.Id));
            list.Add((p, key));
        }
        foreach (var gone in _keys.Keys.Where(k => !alive.Contains(k)).ToList()) _keys.Remove(gone);
        return list;
    }

    private void Save(DateTime now)
    {
        var today = DateOnly.FromDateTime(now);
        if (_kept && !AppUseStore.Exists(_dir)) _log.Forget(today); // cleared in Tasks
        AppUseStore.Save(_dir, _log.ToSave(today));
        (_kept, _saved) = (true, now);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_over) return;
            _over = true;
            _timer.Dispose();
            try { _log.Sample(Look(), DateTime.Now); Save(DateTime.Now); }
            catch (Exception e) { Log.Error("saving the programs' use failed", e); }
        }
    }
}
