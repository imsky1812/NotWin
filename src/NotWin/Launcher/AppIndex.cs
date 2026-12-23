using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using NotWin.Core.Launcher;
using NotWin.Native;

namespace NotWin.Launcher;

/// <summary>
/// The launcher's searchable apps + settings, its launch history and the empty-state "Most used".
/// Apps come from <c>shell:AppsFolder</c> (enumerated on a background STA thread, never on the UI thread);
/// the UI always reads the last finished snapshot, so opening the launcher never waits for a refresh.
/// </summary>
public sealed class AppIndex
{
    private const string UserAssistKey =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count";

    private sealed record Snapshot(IReadOnlyList<LaunchItem> Apps, IReadOnlyList<LaunchItem> All,
        IReadOnlyList<UserAssistEntry> Recent, DateTime BuiltUtc);

    private readonly LaunchUsageStore _usage;
    private readonly CustomAppsStore _custom;
    private readonly StartPinsStore _pins;
    private readonly object _gate = new();
    private volatile Snapshot _snap = new([], SettingsPages.All, [], DateTime.MinValue);
    private volatile IReadOnlyList<LaunchItem> _customApps = [];
    private volatile IReadOnlyList<string> _pinnedIds = [];
    private Task? _refreshing;

    public AppIndex(string dataDir)
    {
        _usage = new LaunchUsageStore(dataDir);
        _custom = new CustomAppsStore(dataDir);
        _pins = new StartPinsStore(dataDir);
        _customApps = [.. _custom.Load().Select(CustomApps.ToItem)];
        _pinnedIds = StartPins.Parse(_pins.Load());
    }

    /// <summary>The apps the user pinned to Start, in pin order, resolved to launchable items (ids that no longer
    /// match an installed app are skipped — an app may have been uninstalled since it was pinned).</summary>
    public IReadOnlyList<LaunchItem> Pinned =>
        [.. _pinnedIds.Select(FindApp).Where(a => a is not null).Cast<LaunchItem>()];

    /// <summary>True when <paramref name="id"/> is pinned to Start.</summary>
    public bool IsPinned(string id) => StartPins.Contains(_pinnedIds, id);

    /// <summary>Pins the app to Start (idempotent) and persists the new order.</summary>
    public void Pin(string id)
    {
        var list = StartPins.Add(_pinnedIds, id);
        _pins.Save(list);
        _pinnedIds = list;
        Log.Info($"pinned to Start (now {list.Count})"); // never the id (privacy)
    }

    /// <summary>Unpins the app from Start (idempotent) and persists.</summary>
    public void Unpin(string id)
    {
        var list = StartPins.Remove(_pinnedIds, id);
        _pins.Save(list);
        _pinnedIds = list;
        Log.Info($"unpinned from Start (now {list.Count})"); // never the id (privacy)
    }

    /// <summary>Moves a Start pin to a new position (drag-rearrange) and persists. <paramref name="targetIndex"/> is the
    /// destination slot in the grid; removing the dragged pin first shifts later pins left, so a rightward move inserts
    /// one slot earlier. No-op when the id is not pinned or the position does not change.</summary>
    public void MovePin(string id, int targetIndex)
    {
        var list = StartPins.Move(_pinnedIds, id, targetIndex);
        _pins.Save(list);
        _pinnedIds = list;
        Log.Info($"reordered a Start pin (now {list.Count})"); // never the id (privacy)
    }

    /// <summary>Enumerated apps and the user's own added programs, deduped by id.</summary>
    public IReadOnlyList<LaunchItem> Apps => Merge(_snap.Apps, _customApps);

    /// <summary>Apps then settings: everything the ranker searches synchronously.</summary>
    public IReadOnlyList<LaunchItem> All => [.. Apps, .. SettingsPages.All];

    private static IReadOnlyList<LaunchItem> Merge(IReadOnlyList<LaunchItem> apps, IReadOnlyList<LaunchItem> extra)
    {
        if (extra.Count == 0) return apps;
        var seen = new HashSet<string>(apps.Select(a => a.Id), StringComparer.OrdinalIgnoreCase);
        return [.. apps, .. extra.Where(e => seen.Add(e.Id))];
    }

    /// <summary>
    /// Adds a program the user picked from their PC (Plan 14): a full path to an exe or shortcut. It becomes a
    /// launchable app at once (search, the folder chooser). Returns the new item, or null for a blank path.
    /// </summary>
    public LaunchItem? AddCustomApp(string path)
    {
        var list = CustomApps.Add(_custom.Load(), path);
        _custom.Save(list);
        _customApps = [.. list.Select(CustomApps.ToItem)];
        Log.Info($"custom program added (now {_customApps.Count})"); // never the path
        return _customApps.FirstOrDefault(a => string.Equals(a.Id, path.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Rebuilds the index in the background when it is older than <paramref name="maxAge"/> (or empty).</summary>
    public Task RefreshIfStaleAsync(TimeSpan maxAge)
    {
        lock (_gate)
        {
            if (_refreshing is { IsCompleted: false }) return _refreshing;
            var s = _snap;
            if (s.Apps.Count > 0 && DateTime.UtcNow - s.BuiltUtc < maxAge) return Task.CompletedTask;
            return _refreshing = RunOnSta(Rebuild);
        }
    }

    public IReadOnlyDictionary<string, LaunchUsage> Usage() => _usage.Load();

    public IReadOnlyList<LaunchItem> MostUsed()
    {
        var s = _snap;
        return MostUsedPicker.Pick(s.Apps, _usage.Load(), s.Recent);
    }

    /// <summary>Records the launch and opens the item. Never throws; logs the name only (never a file path).</summary>
    /// <param name="own">Opens NotWin's program instead; when that fails, the item itself is opened.</param>
    public bool Launch(LaunchItem item, Func<bool>? own = null)
    {
        try { _usage.Record(item.Id, DateTimeOffset.Now); }
        catch (Exception e) { Log.Error("launcher usage save failed", e); }
        var ok = own?.Invoke() == true || ShellLinkNative.Open(item.Target);
        Log.Info($"launch {item.Kind} ok={ok}" + (ok ? "" : $" error={ShellLinkNative.LastError}")); // never the name (privacy)
        return ok;
    }

    /// <summary>Records the launch and opens the item as administrator (UAC prompt). Never throws; logs the kind only.</summary>
    public bool LaunchElevated(LaunchItem item)
    {
        try { _usage.Record(item.Id, DateTimeOffset.Now); }
        catch (Exception e) { Log.Error("launcher usage save failed", e); }
        var ok = ShellLinkNative.OpenElevated(item.Target);
        Log.Info($"launch {item.Kind} as admin ok={ok}"); // never the name (privacy)
        return ok;
    }

    /// <summary>An indexed app whose Id is <paramref name="idOrExePath"/> (AUMID or path), or the only app with that exe file name.</summary>
    public LaunchItem? FindApp(string idOrExePath)
    {
        if (string.IsNullOrWhiteSpace(idOrExePath)) return null;
        var apps = Apps; // enumerated + the user's added programs
        var exact = apps.FirstOrDefault(a => string.Equals(a.Id, idOrExePath, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;
        var file = Path.GetFileName(idOrExePath);
        if (string.IsNullOrEmpty(file) || !file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        var byFile = apps.Where(a => string.Equals(Path.GetFileName(a.Id), file, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
        return byFile.Count == 1 ? byFile[0] : null;
    }

    private void Rebuild()
    {
        var sw = Stopwatch.StartNew();
        var entries = AppsFolderNative.Enumerate();
        if (entries.Count == 0)
        {
            Log.Info($"app index: enumeration returned nothing ({AppsFolderNative.LastError ?? "no error"}); keeping the previous index");
            return;
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var apps = entries
            .Where(AppIndexRules.IsLaunchable)
            .Where(e => seen.Add(e.DisplayName.Trim()))
            .Select(e => new LaunchItem(e.ParsingName, e.DisplayName.Trim(), LaunchKind.App, @"shell:AppsFolder\" + e.ParsingName, []))
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var recent = ReadUserAssist();
        _snap = new Snapshot(apps, [.. apps, .. SettingsPages.All], recent, DateTime.UtcNow);
        var matched = recent.Count(r => apps.Any(a => string.Equals(a.Id, r.Name, StringComparison.OrdinalIgnoreCase)));
        Log.Info($"app index: {apps.Count} apps, {matched} with run history ({sw.ElapsedMilliseconds} ms)");
    }

    private static IReadOnlyList<UserAssistEntry> ReadUserAssist()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(UserAssistKey);
            if (key is null) return [];
            var list = new List<UserAssistEntry>();
            foreach (var name in key.GetValueNames())
                if (key.GetValue(name) is byte[] data && UserAssistParser.Parse(name, data) is { } e) list.Add(e);
            return list;
        }
        catch (Exception e)
        {
            Log.Error("reading UserAssist failed", e);
            return [];
        }
    }

    private static Task RunOnSta(Action work)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var t = new Thread(() =>
        {
            try { work(); tcs.SetResult(); }
            catch (Exception e) { Log.Error("app index refresh failed", e); tcs.SetResult(); }
        }) { IsBackground = true, Name = "NotWin.AppIndex" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return tcs.Task;
    }
}
