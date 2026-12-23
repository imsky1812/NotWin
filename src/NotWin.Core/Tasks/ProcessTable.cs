namespace NotWin.Core.Tasks;

/// <summary>One process as Windows counts it; times and bytes are totals since it started.</summary>
public sealed record ProcessReading(int Id, int Parent, string Name, long Cpu, long Memory, long Disk, long Started, int Threads, int Session = 1);

/// <param name="Cpu">Share of the whole processor, 0 to 100.</param>
/// <param name="Disk">Bytes a second.</param>
public sealed record ProcessRow(int Id, int Parent, string Name, double Cpu, long Memory, double Disk, int Threads, int Session);

/// <param name="Key">The program's file, or its name.</param>
/// <param name="Ids">All its processes, the one with the window first.</param>
public sealed record AppRow(string Key, string Name, string Says, double Cpu, long Memory, double Disk, IReadOnlyList<int> Ids);

/// <summary>Turns two looks at all processes into what each used in between, and sums them up by app.</summary>
public sealed class ProcessTable
{
    private Dictionary<(int, long), ProcessReading> _before = [];
    private long _at;

    /// <param name="now">Time in 100 ns units, the same as the processor times.</param>
    public IReadOnlyList<ProcessRow> Next(IReadOnlyList<ProcessReading> all, long now, int cores)
    {
        var span = _at == 0 ? 0 : Math.Max(1, now - _at);
        var rows = new List<ProcessRow>(all.Count);
        foreach (var p in all)
        {
            var had = _before.TryGetValue((p.Id, p.Started), out var b); // ids are used again: the start time tells them apart
            var cpu = span == 0 || !had ? 0 : Math.Clamp(100.0 * Math.Max(0, p.Cpu - b!.Cpu) / span / Math.Max(1, cores), 0, 100);
            var disk = span == 0 || !had ? 0 : Math.Max(0, p.Disk - b!.Disk) * 1e7 / span;
            rows.Add(new(p.Id, p.Parent, p.Name, cpu, p.Memory, disk, p.Threads, p.Session));
        }
        _before = all.GroupBy(p => (p.Id, p.Started)).ToDictionary(g => g.Key, g => g.First());
        _at = now;
        return rows;
    }

    /// <summary>
    /// Apps are what has a window: each takes in the processes it started that run no window of their own. What is left goes
    /// into <paramref name="rest"/>.
    /// </summary>
    /// <param name="windows">The process of each open window, with the program's key and shown name, and the window count's words.</param>
    public static IReadOnlyList<AppRow> Apps(IReadOnlyList<ProcessRow> rows, IReadOnlyList<(int Id, string Key, string Name)> windows, out AppRow rest)
    {
        var byId = rows.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());
        var owner = windows.GroupBy(w => w.Id).ToDictionary(g => g.Key, g => g.First().Key);
        string? Of(ProcessRow r)
        {
            for (var (at, deep) = (r, 0); deep < 32; deep++)
            {
                if (owner.TryGetValue(at.Id, out var key)) return key;
                // Explorer starts everything the user opens: that does not make it part of Explorer.
                if (!byId.TryGetValue(at.Parent, out var up) || up.Id == at.Id || up.Name.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) return null;
                if (!up.Name.Equals(r.Name, StringComparison.OrdinalIgnoreCase) && !r.Name.Contains("webview", StringComparison.OrdinalIgnoreCase) && !at.Name.Equals(up.Name, StringComparison.OrdinalIgnoreCase)) return null;
                at = up;
            }
            return null;
        }
        var sorted = rows.ToLookup(Of);
        var apps = new List<AppRow>();
        foreach (var g in windows.GroupBy(w => w.Key))
        {
            var mine = sorted[g.Key].ToList();
            if (mine.Count == 0) continue;
            var ids = g.Select(w => w.Id).Distinct().Concat(mine.Select(m => m.Id)).Distinct().ToList();
            apps.Add(new(g.Key, g.First().Name, g.Count() == 1 ? "" : g.Count() + " windows", mine.Sum(m => m.Cpu), mine.Sum(m => m.Memory), mine.Sum(m => m.Disk), ids));
        }
        var others = sorted[null].Where(r => r.Id != 0).ToList(); // 0 is the idle time
        rest = new("", "Windows and background", $"{others.Count} processes", others.Sum(m => m.Cpu), others.Sum(m => m.Memory), others.Sum(m => m.Disk), []);
        return apps;
    }

    public static string Size(double bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (1L << 30):0.0} GB", >= 1L << 20 => $"{bytes / (1L << 20):0} MB", >= 1024 => $"{bytes / 1024:0} KB", _ => "0 KB",
    };
}
