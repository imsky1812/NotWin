namespace NotWin.Core.Panel;

/// <summary>One Windows notification as the shell keeps it (text stays in memory; never logged).</summary>
public sealed record NotificationItem(uint Id, string AppId, string AppName, string Text, DateTimeOffset Time);

/// <summary>A panel row: one app's notifications (count, newest text, and every item newest-first so the row can expand), spec §6.3.</summary>
public sealed record NotificationGroup(string AppId, string AppName, int Count, string LatestText, DateTimeOffset LatestTime,
    IReadOnlyList<uint> Ids, IReadOnlyList<NotificationItem> Items);

public static class NotificationGroups
{
    /// <summary>Groups by app (case-insensitive id), newest group first; each group carries its newest text.</summary>
    public static IReadOnlyList<NotificationGroup> Build(IEnumerable<NotificationItem> items) =>
        items
            .GroupBy(i => i.AppId, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var items = g.OrderByDescending(i => i.Time).ToList();
                var newest = items[0];
                return new NotificationGroup(newest.AppId, newest.AppName, items.Count, newest.Text, newest.Time,
                    items.Select(i => i.Id).ToList(), items);
            })
            .OrderByDescending(g => g.LatestTime)
            .ToList();
}
