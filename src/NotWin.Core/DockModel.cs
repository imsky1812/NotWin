namespace NotWin.Core;

/// <summary>
/// A pinned app. <paramref name="TargetExe"/> (lower-case exe path, optional) is a fallback match key for when a running
/// window's AppId differs from the pin's (e.g. the shortcut has no AUMID but the window does, or vice versa).
/// </summary>
public sealed record PinnedApp(string AppId, string DisplayName, string LaunchPath, string? TargetExe = null);

/// <summary>A top-level window the dock tracks. <paramref name="AppId"/> is the AUMID, or the lower-case exe path.</summary>
public sealed record AppWindow(nint Handle, string AppId, string Title, string ExePath, bool IsForeground);

public sealed record DockItem(
    string AppId, string DisplayName, string? LaunchPath, bool Pinned, IReadOnlyList<AppWindow> Windows)
{
    public bool Running => Windows.Count > 0;
    public bool Focused => Windows.Any(w => w.IsForeground);
}

public enum DockClickAction { Launch, Activate, Minimize, ShowWindowList }

public static class DockItemsBuilder
{
    /// <summary>
    /// The id apps are matched by, so the same app is one dock item however it was named:
    /// <list type="bullet">
    /// <item>a Store app's exe path under WindowsApps → <c>package:Family</c> (no version folder, no exe), so a pin made
    /// before the app updated itself still matches its windows (user report 2026-11-21: two Spotify icons);</item>
    /// <item>a Store app's AUMID (<c>Family!AppId</c>) → the same <c>package:Family</c>, so an app pinned by its AUMID
    /// (launcher "Pin to taskbar") and its running window (tracked by exe path) are one item, not two (user report
    /// 2026-12-16: a second Spotify icon after pinning from the launcher);</item>
    /// <item>any other id as it is.</item>
    /// </list>
    /// Reducing to the package family (not the exe) means two apps in one package share a dock item — acceptable and rare
    /// for consumer Store apps, and the price of making the AUMID and the exe match.
    /// </summary>
    public static string MatchKey(string id)
    {
        if (PackagedApps.FromExePath(id) is { } p) return "package:" + p.Family;
        var bang = id.IndexOf('!');
        if (bang > 0 && !System.IO.Path.IsPathRooted(id) && !id.Contains('\\')) return "package:" + id[..bang];
        return id;
    }

    /// <summary>Two app ids name the same app (case-insensitive, Store apps across versions).</summary>
    public static bool SameApp(string a, string b) => string.Equals(MatchKey(a), MatchKey(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Pinned apps first (pinned order), then running unpinned apps in order of first appearance.
    /// Windows with an empty title are skipped. App ids compare case-insensitively, Store apps across versions.
    /// </summary>
    public static IReadOnlyList<DockItem> Build(IReadOnlyList<PinnedApp> pinned, IReadOnlyList<AppWindow> windows)
    {
        var byApp = new Dictionary<string, List<AppWindow>>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        foreach (var w in windows)
        {
            if (string.IsNullOrEmpty(w.Title)) continue;
            var key = MatchKey(w.AppId);
            if (!byApp.TryGetValue(key, out var list))
            {
                byApp[key] = list = [];
                order.Add(key);
            }
            list.Add(w);
        }

        var items = new List<DockItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pinnedIds = new HashSet<string>(pinned.Select(p => MatchKey(p.AppId)), StringComparer.OrdinalIgnoreCase);
        var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // running app keys absorbed by a pin
        foreach (var p in pinned)
        {
            var pinKey = MatchKey(p.AppId);
            if (!seen.Add(pinKey)) continue;
            List<AppWindow>? ws = null;
            if (byApp.TryGetValue(pinKey, out var exact)) { ws = exact; claimed.Add(pinKey); }
            else if (!string.IsNullOrEmpty(p.TargetExe))
            {
                // Fallback: an unpinned running app launched from the same exe belongs to this pin.
                foreach (var id in order)
                {
                    if (pinnedIds.Contains(id) || claimed.Contains(id)) continue;
                    var first = byApp[id][0];
                    if (!string.Equals(first.AppId, first.ExePath, StringComparison.OrdinalIgnoreCase)) continue; // has its own AUMID
                    if (!string.Equals(MatchKey(first.ExePath), MatchKey(p.TargetExe), StringComparison.OrdinalIgnoreCase)) continue;
                    ws = byApp[id]; claimed.Add(id);
                    break;
                }
            }
            items.Add(new DockItem(p.AppId, p.DisplayName, p.LaunchPath, true, ws ?? []));
        }

        foreach (var id in order)
        {
            if (claimed.Contains(id) || !seen.Add(id)) continue;
            var ws = byApp[id];
            items.Add(new DockItem(ws[0].AppId, DisplayNameFor(ws[0]), ws[0].ExePath, false, ws));
        }

        return items;
    }

    public static DockClickAction DecideClick(DockItem item)
    {
        if (!item.Running) return DockClickAction.Launch;
        if (item.Windows.Count > 1) return DockClickAction.ShowWindowList;
        return item.Focused ? DockClickAction.Minimize : DockClickAction.Activate;
    }

    private static string DisplayNameFor(AppWindow w)
    {
        var name = Path.GetFileNameWithoutExtension(w.ExePath);
        return string.IsNullOrEmpty(name) ? w.AppId : name;
    }
}
