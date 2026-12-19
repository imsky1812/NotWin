namespace NotWin.Core.Notch;

/// <summary>
/// The "hold at the top edge to bring the hidden notch down" gesture (user 2026-12-19). When auto-hide is enabled the
/// notch is hidden; resting the pointer in the top-edge zone for <see cref="Dwell"/> reveals it, and it hides again
/// <see cref="CloseDelay"/> after the pointer leaves — unless something holds it (the dashboard open, editing). Turning
/// auto-hide on while the pointer is already up there waits for it to leave once, so the notch does not pop straight
/// back. Pure: the caller passes a monotonic clock and whether the pointer is in the zone.
/// </summary>
public sealed class NotchReveal
{
    public static readonly TimeSpan Dwell = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan CloseDelay = TimeSpan.FromMilliseconds(400);

    private bool _enabled, _over, _held, _mustLeave;
    private TimeSpan? _edgeSince, _leftSince;

    /// <summary>The notch is temporarily shown (the dwell completed and it has not re-hidden yet).</summary>
    public bool Revealed { get; private set; }

    /// <summary>Turns auto-hide on or off. Turning on with the pointer already in the zone waits for it to leave once.</summary>
    public void SetEnabled(bool on)
    {
        if (_enabled == on) return;
        _enabled = on;
        Revealed = false;
        _edgeSince = _leftSince = null;
        _mustLeave = on && _over;
    }

    /// <summary>Whether the pointer is in the reveal zone (the top-edge area where the notch sits).</summary>
    public void Pointer(bool over)
    {
        _over = over;
        if (!over) _mustLeave = false;
    }

    /// <summary>Something wants the revealed notch kept down (the dashboard is open, or editing).</summary>
    public void SetHeld(bool held) => _held = held;

    /// <summary>Applies the rules at <paramref name="now"/>; true when <see cref="Revealed"/> changed.</summary>
    public bool Update(TimeSpan now)
    {
        if (!_enabled)
        {
            if (!Revealed) return false;
            Revealed = false;
            _edgeSince = _leftSince = null;
            return true;
        }
        if (!Revealed)
        {
            _leftSince = null;
            if (!_over || _mustLeave) { _edgeSince = null; return false; }
            _edgeSince ??= now;
            if (now - _edgeSince < Dwell) return false;
            Revealed = true;
            _edgeSince = null;
            return true;
        }
        _edgeSince = null;
        if (_over || _held) { _leftSince = null; return false; }
        _leftSince ??= now;
        if (now - _leftSince < CloseDelay) return false;
        Revealed = false;
        _leftSince = null;
        return true;
    }

    /// <summary>When <see cref="Update"/> could next change something, or null if nothing is pending.</summary>
    public TimeSpan? NextCheckAt =>
        !_enabled ? null
        : !Revealed ? (_over && !_mustLeave && _edgeSince is { } s ? s + Dwell : null)
        : !_over && !_held && _leftSince is { } l ? l + CloseDelay : null;
}
