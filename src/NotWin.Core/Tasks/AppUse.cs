namespace NotWin.Core.Tasks;

/// <summary>One name for a program, whatever file, version or folder it runs from: a Store app's family, else its file.</summary>
public static class AppKey
{
    public const string Windows = "System";

    public static string Of(string? file)
    {
        if (string.IsNullOrEmpty(file)) return Windows;
        const string store = @"\WindowsApps\";
        var at = file.IndexOf(store, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return file;
        var folder = file[(at + store.Length)..].Split('\\')[0]; // Name_1.2.3.0_x64__publisher
        var parts = folder.Split('_');
        return parts.Length >= 5 ? parts[0] + "_" + parts[^1] : file;
    }

    /// <summary>What Windows calls a program in its network figures: \device\harddiskvolume3\... , a family, or nothing.</summary>
    /// <param name="drives">"\Device\HarddiskVolume3" to "C:".</param>
    public static string OfNetwork(string id, IReadOnlyDictionary<string, string> drives)
    {
        if (!id.StartsWith('\\')) return id.Length == 0 ? Windows : id;
        foreach (var (device, letter) in drives)
            if (id.Length > device.Length && id[device.Length] == '\\' && id.StartsWith(device, StringComparison.OrdinalIgnoreCase)) return Of(letter + id[device.Length..]);
        return id;
    }
}

/// <param name="Cpu">Seconds of processor time.</param>
public sealed record StartUse(double Cpu, long Disk);

/// <summary>What is kept on this PC about the programs' use of the processor.</summary>
public sealed record AppUseFile
{
    public DateOnly Since { get; init; }
    public Dictionary<string, Dictionary<string, double>> Days { get; init; } = [];
    /// <summary>What each program used in the first two minutes after the last sign-in.</summary>
    public Dictionary<string, StartUse> Start { get; init; } = [];
    public DateTime? StartAt { get; init; }
}

/// <summary>Adds up each program's processor time by day, from looks at all processes a minute apart.</summary>
public sealed class AppUseLog
{
    public const int KeepDays = 30;
    private readonly Dictionary<DateOnly, Dictionary<string, double>> _days = [];
    private Dictionary<(int, long), long>? _before;
    private DateOnly _since;
    private Dictionary<string, StartUse> _start;
    private DateTime? _startAt;

    public AppUseLog(AppUseFile? saved, DateOnly today)
    {
        (_since, _start, _startAt) = (saved is { Since.Year: > 2000 } ? saved.Since : today, saved?.Start ?? [], saved?.StartAt);
        foreach (var (key, apps) in saved?.Days ?? [])
            if (DateOnly.TryParseExact(key, "yyyy-MM-dd", out var day)) _days[day] = new(apps, StringComparer.OrdinalIgnoreCase);
    }

    public void Sample(IEnumerable<(ProcessReading Process, string Key)> all, DateTime now)
    {
        var next = new Dictionary<(int, long), long>();
        if (!_days.TryGetValue(DateOnly.FromDateTime(now), out var day)) _days[DateOnly.FromDateTime(now)] = day = new(StringComparer.OrdinalIgnoreCase);
        foreach (var (p, key) in all)
        {
            if (p.Id == 0) continue; // the idle time
            next[(p.Id, p.Started)] = p.Cpu;
            if (_before is null) continue; // what they used before the counting began is not today's
            var used = p.Cpu - _before.GetValueOrDefault((p.Id, p.Started));
            if (used > 0) day[key] = day.GetValueOrDefault(key) + used / 1e7;
        }
        _before = next;
    }

    public void Started(IReadOnlyDictionary<string, StartUse> use, DateTime at) => (_start, _startAt) = (new(use, StringComparer.OrdinalIgnoreCase), at);

    /// <summary>The user cleared it: counting begins again.</summary>
    public void Forget(DateOnly today)
    {
        _days.Clear();
        (_since, _start, _startAt) = (today, [], null);
    }

    /// <summary>What to keep: the last 30 days, without programs that did almost nothing.</summary>
    public AppUseFile ToSave(DateOnly today) => new()
    {
        Since = _since > today.AddDays(1 - KeepDays) ? _since : today.AddDays(1 - KeepDays), Start = _start, StartAt = _startAt,
        Days = _days.Where(d => d.Key > today.AddDays(-KeepDays)).ToDictionary(d => d.Key.ToString("yyyy-MM-dd"), d => d.Value.Where(a => a.Key.Length > 0 && a.Value >= 0.1).ToDictionary(a => a.Key, a => Math.Round(a.Value, 1))),
    };

    /// <summary>Seconds by program over the last days, today included.</summary>
    public static Dictionary<string, double> Sum(AppUseFile file, DateOnly today, int days)
    {
        var sum = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, apps) in file.Days)
            if (DateOnly.TryParseExact(key, "yyyy-MM-dd", out var day) && day > today.AddDays(-days) && day <= today)
                foreach (var (app, s) in apps) sum[app] = sum.GetValueOrDefault(app) + s;
        return sum;
    }
}

/// <summary>Follows the programs that start with Windows through the first minutes and adds up what each, with all it started, used.</summary>
public sealed class StartMeter(long signedIn)
{
    private readonly Dictionary<(int Id, long Started), (int Parent, string Name, string Key, long Cpu, long Disk)> _seen = [];

    // They start everything: what they start is not theirs.
    private static readonly HashSet<string> Starters = new(StringComparer.OrdinalIgnoreCase) { "explorer.exe", "svchost.exe", "userinit.exe", "winlogon.exe", "services.exe", "sihost.exe", "taskhostw.exe", "runtimebroker.exe" };

    public void Sample(IEnumerable<(ProcessReading Process, string Key)> all)
    {
        foreach (var (p, key) in all)
            if (p.Id > 4 && p.Started >= signedIn) _seen[(p.Id, p.Started)] = (p.Parent, p.Name, key, p.Cpu, p.Disk); // one that has ended keeps its last reading
    }

    public Dictionary<string, StartUse> Result()
    {
        var byId = _seen.GroupBy(s => s.Key.Id).ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.Key.Started).First());
        var sum = new Dictionary<string, StartUse>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, p) in _seen)
        {
            var told = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var (at, started) = (p, id.Started);
            for (var deep = 0; deep < 16; deep++)
            {
                if (at.Key != AppKey.Windows && told.Add(at.Key) && sum.GetValueOrDefault(at.Key, new(0, 0)) is var had) sum[at.Key] = new(had.Cpu + p.Cpu / 1e7, had.Disk + p.Disk);
                if (!byId.TryGetValue(at.Parent, out var up) || up.Key.Started > started || Starters.Contains(up.Value.Name)) break; // a later one only has the number of a parent long gone
                (at, started) = (up.Value, up.Key.Started);
            }
        }
        return sum;
    }

    /// <summary>As Windows judges it.</summary>
    public static string Says(StartUse u) => u.Cpu > 1 || u.Disk > 3 << 20 ? "High" : u.Cpu > 0.3 || u.Disk > 300 << 10 ? "Medium" : "Low";
}
