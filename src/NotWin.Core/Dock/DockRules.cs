using NotWin.Core.Panel;

namespace NotWin.Core.Dock;

/// <summary>What the dock's clicks, keys and menus decide, apart from the screen (2026-12-23: what Windows' taskbar has and the dock lacked).</summary>
public static class DockRules
{
    /// <summary>The window to bring forward next: the one after the one in front, else the first. Null: none is open.</summary>
    public static AppWindow? Next(IReadOnlyList<AppWindow> windows)
    {
        if (windows.Count == 0) return null;
        for (var i = 0; i < windows.Count; i++)
            if (windows[i].IsForeground) return windows[(i + 1) % windows.Count];
        return windows[0];
    }

    /// <summary>
    /// The ids Windows may keep a program's recent files under. A desktop program without an id of its own gets one made from
    /// its path, with the known folder written as its id.
    /// </summary>
    /// <param name="folders">Known folders (path, id); the longest that fits is used.</param>
    public static IReadOnlyList<string> RecentIds(string appId, string? exe, IEnumerable<(string Path, string Id)> folders)
    {
        var ids = new List<string>();
        if (appId.Length > 0 && !System.IO.Path.IsPathRooted(appId) && !appId.StartsWith("pid:", StringComparison.Ordinal)) ids.Add(appId);
        if (exe is { Length: > 0 } && System.IO.Path.IsPathRooted(exe))
        {
            var home = folders.Where(f => f.Path.Length > 0 && exe.StartsWith(f.Path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.Path.Length).FirstOrDefault();
            ids.Add(home.Path is null ? exe : home.Id + exe[home.Path.TrimEnd('\\').Length..]);
        }
        return ids;
    }

    /// <summary>What the red number says; null: nothing to show.</summary>
    public static string? Badge(int unread) => unread <= 0 ? null : unread > 9 ? "9+" : unread.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>How many notifications of an app came since the user last had it in front. UI thread only.</summary>
/// <param name="start">Notifications from before NotWin started are not counted: whether they were seen is not known.</param>
public sealed class UnreadCounts(DateTimeOffset start)
{
    private readonly Dictionary<string, DateTimeOffset> _seen = new(StringComparer.OrdinalIgnoreCase);

    public int Count(IReadOnlyList<NotificationItem> all, DockItem app, DateTimeOffset now)
    {
        var key = DockItemsBuilder.MatchKey(app.AppId);
        if (app.Focused)
        {
            _seen[key] = now;
            return 0;
        }
        var since = _seen.GetValueOrDefault(key, start);
        return all.Count(n => n.Time > since && From(n, app));
    }

    private static bool From(NotificationItem n, DockItem app) =>
        n.AppId.Length > 0 && (DockItemsBuilder.SameApp(n.AppId, app.AppId)
            || app.Windows.Any(w => DockItemsBuilder.SameApp(n.AppId, w.AppId))
            || string.Equals(n.AppName, app.DisplayName, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Apps whose window asked for attention, until one of the app's windows is in front or it is closed. UI thread only.</summary>
public sealed class AttentionList
{
    private readonly HashSet<nint> _asking = [];

    /// <summary>False: not one of the dock's windows, or already in front.</summary>
    public bool Ask(nint window, IReadOnlyList<AppWindow> windows) =>
        windows.Any(w => w.Handle == window && !w.IsForeground) && _asking.Add(window);

    public bool Wants(DockItem app)
    {
        if (app.Focused) foreach (var w in app.Windows) _asking.Remove(w.Handle);
        return app.Windows.Any(w => _asking.Contains(w.Handle));
    }

    /// <summary>Forgets closed windows (Windows gives their handles to others).</summary>
    public void Keep(IReadOnlyList<AppWindow> windows) => _asking.RemoveWhere(h => windows.All(w => w.Handle != h));
}

/// <summary>A file held over an app's icon brings its window forward after a moment, the next window after another.</summary>
public sealed class DragDwell
{
    public static readonly TimeSpan First = TimeSpan.FromMilliseconds(500), Again = TimeSpan.FromMilliseconds(1100);
    private string? _over;
    private TimeSpan _due;

    /// <summary>When to look again; null: nothing is held over an icon.</summary>
    public TimeSpan? NextCheckAt => _over is null ? null : _due;

    /// <summary>True: bring a window of <paramref name="app"/> forward now.</summary>
    public bool Update(string? app, TimeSpan now)
    {
        if (app != _over)
        {
            (_over, _due) = (app, now + First);
            return false;
        }
        if (app is null || now < _due) return false;
        _due = now + Again;
        return true;
    }
}
