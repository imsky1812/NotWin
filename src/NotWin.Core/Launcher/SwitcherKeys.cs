namespace NotWin.Core.Launcher;

public enum SwitchDo { Nothing, Next, Previous, Left, Right, Up, Down, Pick, Close, Take, Leave }

/// <param name="Mask">Send the mask key first: Alt pressed and let go alone would open the app's menu bar.</param>
public readonly record struct SwitchVerdict(bool Swallow, SwitchDo Do = SwitchDo.Nothing, int Number = 0, bool Mask = false, bool Stays = false);

/// <summary>
/// Alt+Tab as Windows has it: Tab goes on, Shift+Tab back, letting Alt go takes the window, Esc leaves; Ctrl+Alt+Tab stays
/// open until Enter. While it is open every other key is held back from the app underneath. Hook thread only, except
/// <see cref="Enabled"/> and <see cref="Shut"/>.
/// </summary>
public sealed class SwitcherKeys(Func<uint, bool> isDown)
{
    private const uint Tab = 0x09, Shift = 0x10, Ctrl = 0x11, Alt = 0x12, LWin = 0x5B, RWin = 0x5C;
    private readonly HashSet<uint> _held = []; // swallowed on the way down: the way up is too
    private volatile bool _enabled, _open, _stays;
    private bool _mask;

    public bool Enabled { get => _enabled; set => _enabled = value; }
    public bool Open => _open;

    /// <summary>The switcher closed by itself (a click).</summary>
    public void Shut() => _open = _stays = false;

    public SwitchVerdict OnKey(uint vk, bool down, bool ours)
    {
        if (ours) return default;
        if (!down && _held.Remove(vk)) return new(true);
        if (vk is 0xA4 or 0xA5 or Alt && !down)
        {
            var (take, mask) = (_open && !_stays, _mask);
            _mask = false;
            if (take) _open = false;
            return new(false, take ? SwitchDo.Take : SwitchDo.Nothing, Mask: mask);
        }
        if (!down) return default;
        if (vk == Tab && _enabled && (_open || isDown(Alt)) && !isDown(LWin) && !isDown(RWin))
        {
            _held.Add(vk);
            if (!_open) { _open = true; _stays = isDown(Ctrl); }
            _mask |= isDown(Alt);
            return new(true, isDown(Shift) ? SwitchDo.Previous : SwitchDo.Next, Stays: _stays);
        }
        if (!_open || vk is Shift or Ctrl or Alt or >= 0xA0 and <= 0xA5 or >= 0xAD and <= 0xB7) return default; // volume and media keys keep working
        _held.Add(vk);
        var act = vk switch
        {
            0x25 => SwitchDo.Left, 0x26 => SwitchDo.Up, 0x27 => SwitchDo.Right, 0x28 => SwitchDo.Down,
            0x2E => SwitchDo.Close, 0x1B => SwitchDo.Leave, 0x0D or 0x20 => SwitchDo.Take,
            >= 0x31 and <= 0x39 or >= 0x61 and <= 0x69 => SwitchDo.Pick, _ => SwitchDo.Nothing,
        };
        if (act is SwitchDo.Take or SwitchDo.Leave or SwitchDo.Pick) Shut();
        return new(true, act, act == SwitchDo.Pick ? (int)(vk & 0xF) : 0);
    }
}
