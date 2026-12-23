using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using NotWin.Core.Tasks;
using NotWin.Native;
using NotWin.Notch;

namespace NotWin.Apps.Tasks;

// The network of each app, what starting with Windows costs, and what the apps used over the last weeks.
internal sealed partial class TasksView
{
    private sealed record PastLine(string Key, string Name, string File, double Cpu, double Down, double Up);

    private Dictionary<string, (double Down, double Up)>? _traffic;
    private long _trafficAt = -100_000;
    private AppUseFile? _use;
    private List<PastLine>? _past;
    private int _pastAsked;
    private bool _pastWhole; // the other networks are in it too

    private static string Amount(double bytes) => bytes < 1024 ? "" : bytes >= 10 << 20 ? ProcessTable.Size(bytes) : bytes >= 1 << 20 ? $"{bytes / (1 << 20):0.0} MB" : ProcessTable.Size(bytes);

    private async Task LookAtTraffic()
    {
        try { _traffic = await Task.Run(() => _hands.Traffic(TimeSpan.FromMinutes(5), false)); }
        catch (Exception e) { Log.Error("tasks: reading the network's use failed", e); }
    }

    internal async Task TrafficNow() { await LookAtTraffic(); _show(); }

    private double TrafficOf(AppRow a)
    {
        if (_traffic is null) return 0;
        double Of(IEnumerable<string> keys) => keys.Sum(k => _traffic.GetValueOrDefault(k) is var t ? t.Down + t.Up : 0);
        if (a.Key.Length > 0) return Of(KeysOf(a));
        var apps = _now.Apps.SelectMany(x => KeysOf(x.Row)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Of(_traffic.Keys.Where(k => !apps.Contains(k)));
    }

    private HashSet<string> KeysOf(AppRow a)
    {
        var ids = a.Ids.ToHashSet();
        return _now.Processes.Where(p => ids.Contains(p.Id) && p.File.Length > 0).Select(p => AppKey.Of(p.File)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private StartUse? ImpactOf(StartupItem i)
    {
        if (_use?.StartAt is null || !i.On) return null;
        var key = i.Store ? i.Keep.Split('\\')[^2] : AppKey.Of(i.File);
        return _use.Start.FirstOrDefault(s => s.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
    }

    private static string Time(double seconds) => seconds < 1 ? "" : seconds < 60 ? $"{seconds:0} s" : seconds < 3600 ? $"{(int)seconds / 60} min {(int)seconds % 60:00} s" : $"{(int)seconds / 3600} h {(int)seconds / 60 % 60:00} min";

    private Grid HistoryPage()
    {
        (_past, _use, _pastWhole) = (null, _hands.Use(), false);
        const string columns = "46 * 230 120 120";
        var most = 1.0;
        var list = new RowList<PastLine>(49, () =>
        {
            var picture = new Image { Width = 26, Height = 26 };
            var gear = Look.Icon("app", 15);
            var icon = new Border { Width = 30, Height = 30, CornerRadius = new(9), Child = new Grid { Children = { gear, picture } }, HorizontalAlignment = HorizontalAlignment.Left };
            var (name, time, down, up) = (Look.Words("", 14.5, strong: true), Look.Words("", 13, Look.Dim), Look.Words("", 13, Look.Dim), Look.Words("", 13, Look.Dim));
            var bar = new DotField(18, 1, 6, 3.4) { Head = null, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            PastLine? mine = null;
            var row = new Border { CornerRadius = new(20), Padding = new(8, 0, 8, 0), Background = Look.Clear, Child = Look.Columns(columns, icon, name.Gap(right: 12), Look.Columns("124 *", bar, time), down, up) };
            row.MouseLeftButtonDown += (_, _) => { if (mine is { } p) { _picked = p.Key; Keyboard.Focus(this); _show(); } };
            return (row, p =>
            {
                if (mine?.Key != p.Key || picture.Source is null)
                {
                    picture.Source = PictureOf(p.File);
                    gear.Visibility = picture.Source is null ? Visibility.Visible : Visibility.Collapsed;
                    icon.Background = picture.Source is null ? Look.Page : Look.Clear;
                }
                mine = p;
                row.Background = _picked is string k && k == p.Key ? Look.Picked : Look.Clear;
                (name.Text, time.Text, down.Text, up.Text) = (p.Name, Time(p.Cpu), Amount(p.Down), Amount(p.Up));
                bar.Share = p.Cpu < 1 ? 0 : Math.Max(0.02, p.Cpu / most);
            });
        });
        var none = Look.Words("Adding it up", 14, Look.Dim);
        none.HorizontalAlignment = HorizontalAlignment.Center;
        var spans = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var (says, days) in new[] { ("Today", 1), ("7 days", 7), ("30 days", 30) })
        {
            var on = _kept.Days == days;
            var c = new Chip { Height = 30, Radius = new(15), Rest = on ? Look.Text : Look.Card, Over = on ? Look.Text : null, Padding = new(13, 0, 13, 0), Margin = new(6, 0, 0, 0), Content = Look.Words(says, 12.5, on ? Look.Ink : Look.Text, on) };
            AutomationProperties.SetName(c, says);
            c.Click += (_, _) => { _kept.Days = days; Turn(TasksPage.History); };
            spans.Children.Add(c);
        }
        var head = Look.Columns("8 46 * 230 120 120 8", new Border(), new Border(), Sorter("Name"), Sorter("Processor"), Sorter("Received"), Sorter("Sent"));
        var counted = _use is { } u ? $"Processor time is counted by NotWin since {u.Since:d MMMM}, and stays on this PC" : "NotWin begins to count processor time when it next runs for a few minutes";
        var facts = Look.Mono(counted);
        var clear = Look.Pill(null, "Clear", () => _ = ForgetUse(), false, 28);
        clear.IsEnabled = _use is not null;
        AutomationProperties.SetName(clear, "Clear the processor times");
        _show = () =>
        {
            var items = (_past ?? []).Where(p => Fits(p.Name, Path.GetFileName(p.File))).ToList();
            most = Math.Max(1, items.Select(p => p.Cpu).DefaultIfEmpty(1).Max());
            var by = (Func<PastLine, double>)(_kept.Sort switch { "Received" => p => p.Down, "Sent" => p => p.Up, _ => p => p.Cpu });
            list.Items = _kept.Sort == "Name" ? [.. Sorted(items, p => p.Name, by, by, by, by, by)] : [.. (_kept.Up ? items.OrderBy(by) : items.OrderByDescending(by)).ThenByDescending(p => p.Down + p.Up)];
            facts.Text = _pastWhole || _past is null ? counted : "Adding the other networks this PC has used";
            none.Text = _past is null ? "Adding it up" : "Nothing here";
            none.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        };
        _step = by => Step(list, by, p => p.Key);
        _ = ReadPast();
        return Rows((new(44), Look.Columns("8 * Auto 8", new Border(), Look.Words("History", 17, strong: true), spans)), (new(36), head), (new(1, GridUnitType.Star), new Grid { Children = { list, none } }), (new(38), Look.Columns("8 * Auto 8", new Border(), facts, clear)));
    }

    internal async Task ReadPast()
    {
        var asked = ++_pastAsked;
        var (days, use) = (_kept.Days, _use);
        try
        {
            // The network in use answers soon and has most of it; the others are added when Windows has gone through them.
            foreach (var whole in new[] { false, true })
            {
                var read = await Task.Run(() => Past(use, days, whole));
                if (asked != _pastAsked) return;
                if (!whole && read.Count == 0) continue;
                (_past, _pastWhole) = (read, whole);
                if (_kept.Page == TasksPage.History) _show();
            }
        }
        catch (Exception e) { Log.Error("tasks: reading the history failed", e); }
    }

    private async Task<List<PastLine>> Past(AppUseFile? use, int days, bool everyNetwork)
    {
        var cpu = use is null ? [] : AppUseLog.Sum(use, DateOnly.FromDateTime(DateTime.Now), days);
        var net = await _hands.Traffic(DateTime.Now - DateTime.Today.AddDays(1 - days), everyNetwork);
        var lines = new List<PastLine>();
        foreach (var key in cpu.Keys.Union(net.Keys, StringComparer.OrdinalIgnoreCase))
        {
            var (c, n) = (cpu.GetValueOrDefault(key), net.GetValueOrDefault(key));
            if (c < 1 && n.Down + n.Up < 1024) continue;
            var (name, file) = Who(key);
            lines.Add(new(key, name, file, c, n.Down, n.Up));
        }
        return lines;
    }

    private static readonly Dictionary<string, (string, string)> Known = new(StringComparer.OrdinalIgnoreCase);

    private static (string Name, string File) Who(string key)
    {
        lock (Known) if (Known.TryGetValue(key, out var had)) return had;
        var who = Ask(key);
        lock (Known) return Known[key] = who;
    }

    private static (string Name, string File) Ask(string key)
    {
        if (key == AppKey.Windows) return ("Windows", "");
        if (!key.Contains('\\'))
        {
            var name = key.Split('_')[0];
            try
            {
                var p = new Windows.Management.Deployment.PackageManager().FindPackagesForUser("", key).FirstOrDefault();
                if (p is not null) return (p.DisplayName is { Length: > 0 } d ? d : name, p.GetAppListEntries().FirstOrDefault()?.AppUserModelId ?? "");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.COMException) { }
            return (name.Contains('.') ? name[(name.LastIndexOf('.') + 1)..] : name, "");
        }
        try
        {
            if (File.Exists(key)) return (FileVersionInfo.GetVersionInfo(key).FileDescription?.Trim() is { Length: > 0 } d ? d : Path.GetFileNameWithoutExtension(key), key);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return (Path.GetFileNameWithoutExtension(key), ""); // since removed
    }

    private async Task ForgetUse()
    {
        if (await AskAsync("Clear the processor times?", "NotWin begins to count again within five minutes. What was sent and received is kept by Windows and stays.", ["Clear", "Cancel"]) != 0) return;
        _hands.ForgetUse();
        Turn(TasksPage.History);
    }
}
