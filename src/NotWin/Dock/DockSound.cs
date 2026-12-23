using NotWin.Panel;

namespace NotWin.Dock;

/// <summary>One app's own volume, for the wheel over its icon and the slider in its menu. Everything runs one after the other, off the UI thread.</summary>
internal sealed class DockSound(SoundHands hands)
{
    private readonly Lock _gate = new();
    private Task _last = Task.CompletedTask;

    /// <summary>The volume of the programs in <paramref name="exes"/>; null: none of them has sound.</summary>
    public Task<int?> ReadAsync(IReadOnlyCollection<string> exes) => Queue(() => Find(exes)?.Percent);

    public Task SetAsync(IReadOnlyCollection<string> exes, int percent) => Queue(() =>
    {
        if (Find(exes) is { } f) Put(f.Pids, percent);
        return 0;
    });

    /// <summary>Louder or quieter by <paramref name="by"/>; the new volume, or null when there is no sound to change.</summary>
    public Task<int?> StepAsync(IReadOnlyCollection<string> exes, int by) => Queue<int?>(() =>
    {
        if (Find(exes) is not { } f) return null;
        var to = Math.Clamp(f.Percent + by, 0, 100);
        Put(f.Pids, to);
        return to;
    });

    private void Put(uint[] pids, int percent)
    {
        hands.Volume(pids, percent);
        if (percent > 0) hands.Mute(pids, false);
    }

    private (uint[] Pids, int Percent)? Find(IReadOnlyCollection<string> exes)
    {
        var mine = hands.Read().Where(s => s.Pid != 0 && exes.Contains(hands.About(s.Pid).File, StringComparer.OrdinalIgnoreCase)).ToList();
        return mine.Count == 0 ? null : (mine.Select(s => s.Pid).Distinct().ToArray(), mine.All(s => s.Muted) ? 0 : mine.Max(s => s.Percent));
    }

    private Task<T> Queue<T>(Func<T> act)
    {
        lock (_gate)
        {
            var next = _last.ContinueWith(_ => act(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            _last = next;
            return next;
        }
    }
}
