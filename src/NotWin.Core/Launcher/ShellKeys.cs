namespace NotWin.Core.Launcher;

public enum VolumeKey { None, Mute, Down, Up }

/// <summary>The volume keys, Ctrl+Shift+Esc and Print Screen, held back from Windows only while NotWin answers them.</summary>
public sealed class ShellKeys(Func<uint, bool> isDown)
{
    private volatile bool _volume, _tasks, _print, _escHeld, _printHeld;
    public bool Volume { get => _volume; set => _volume = value; }
    public bool Tasks { get => _tasks; set => _tasks = value; }

    public bool Print { get => _print; set => _print = value; }

    public (bool Swallow, VolumeKey Volume, bool Tasks, bool Shot) OnKey(uint vk, bool down)
    {
        if (vk is >= 0xAD and <= 0xAF && _volume) return (true, down ? vk switch { 0xAD => VolumeKey.Mute, 0xAE => VolumeKey.Down, _ => VolumeKey.Up } : VolumeKey.None, false, false);
        if (vk == 0x2C)
        {
            if (!down) { var held = _printHeld; _printHeld = false; return (held, VolumeKey.None, false, false); }
            if (_printHeld) return (true, VolumeKey.None, false, false);
            if (!_print || isDown(0x10) || isDown(0x11) || isDown(0x12) || isDown(0x5B) || isDown(0x5C)) return default; // Alt and Win with it are Windows'
            _printHeld = true;
            return (true, VolumeKey.None, false, true);
        }
        if (vk != 0x1B) return default;
        if (!down) { var held = _escHeld; _escHeld = false; return (held, VolumeKey.None, false, false); }
        if (_escHeld) return (true, VolumeKey.None, false, false);
        if (!_tasks || !isDown(0x11) || !isDown(0x10) || isDown(0x12) || isDown(0x5B) || isDown(0x5C)) return default;
        _escHeld = true;
        return (true, VolumeKey.None, true, false);
    }
}
