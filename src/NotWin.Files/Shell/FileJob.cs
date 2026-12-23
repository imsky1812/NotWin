using NotWin.Core.Files;

namespace NotWin.Files.Shell;

/// <summary>
/// One running copy, move, delete or ZIP: how far it is, and the user's pause and cancel. The worker calls
/// <see cref="Report"/> and <see cref="Gate"/> from its own thread; the window reads the rest.
/// </summary>
internal sealed class FileJob(string title)
{
    private readonly ManualResetEventSlim _go = new(true);
    private readonly Queue<(long At, long Bytes)> _recent = new();
    private readonly Lock _lock = new();
    private volatile bool _cancelled;

    public string Title { get; } = title;
    public double Share { get; private set; }
    public bool Paused => !_go.IsSet;
    public bool Cancelled => _cancelled;

    public void Pause(bool on)
    {
        if (on) _go.Reset();
        else
        {
            lock (_lock) _recent.Clear(); // the pause would count as slowness
            _go.Set();
        }
    }

    public void Cancel() { _cancelled = true; _go.Set(); }

    /// <summary>Waits while paused. False: stop.</summary>
    public bool Gate() { _go.Wait(); return !_cancelled; }

    public void Report(double share, long bytes, long total)
    {
        lock (_lock)
        {
            Share = Math.Clamp(share, Share, 1); // Windows revises its estimate; the bar never runs back
            var now = Environment.TickCount64;
            if (_recent.Count > 0 && now - _recent.Last().At < 100) return;
            _recent.Enqueue((now, bytes));
            while (_recent.Count > 2 && now - _recent.Peek().At > 4000) _recent.Dequeue();
            _left = total - bytes;
        }
    }

    private long _left;

    /// <summary>"84 MB/s, 12 s left".</summary>
    public string Pace
    {
        get
        {
            if (Paused) return "Paused";
            lock (_lock)
            {
                if (_recent.Count < 2) return "";
                var (a, b) = (_recent.Peek(), _recent.Last());
                var perSecond = (b.Bytes - a.Bytes) * 1000.0 / Math.Max(1, b.At - a.At);
                if (perSecond < 1) return "";
                var left = FileText.Left(_left / perSecond);
                return FileText.Size((long)perSecond) + "/s" + (left.Length > 0 ? ", " + left : "");
            }
        }
    }
}
