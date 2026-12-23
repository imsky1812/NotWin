namespace NotWin.Core.Launcher;

/// <summary>
/// What the keyboard hook should do with one key event.
/// <see cref="InjectMaskFirst"/>: send the mask key (VK 0xE8) before the Win keyup goes on, so Windows
/// sees "Win + something" and does not open Start. <see cref="Swallow"/>: the key never reaches Windows (the A/N of
/// Win+A / Win+N, so Windows' own Quick Settings / Notification Center do not open). <see cref="OpenPanel"/>: open
/// NotWin's quick-settings panel. <see cref="OpenFiles"/>: Win+E, open NotWin Files.
/// <see cref="OpenClipboard"/>: Win+V. <see cref="OpenShot"/>: Win+Shift+S. <see cref="AppNumber"/>: Win+1 to 9, the dock's app
/// (0: none); with Shift a <see cref="NewWindow"/>.
/// </summary>
public readonly record struct KeyVerdict(bool Swallow, bool InjectMaskFirst, bool OpenLauncher, bool OpenPanel = false, bool OpenFiles = false,
    bool OpenClipboard = false, bool OpenShot = false, int AppNumber = 0, bool NewWindow = false);

/// <summary>
/// Detects a lone Win tap (press and release with no other key involved) from low-level key events.
/// Not thread-safe: fed from the single hook thread.
/// </summary>
public sealed class LoneWinDetector
{
    private const uint LWin = 0x5B, RWin = 0x5C, KeyA = 0x41, KeyN = 0x4E, KeyE = 0x45, KeyV = 0x56, KeyS = 0x53;
    private static readonly KeyVerdict Nothing = new(false, false, false);
    private static readonly KeyVerdict SwallowOnly = new(Swallow: true, InjectMaskFirst: false, OpenLauncher: false);

    private readonly HashSet<uint> _held = [];
    private readonly HashSet<uint> _swallowed = []; // A/N/E/V/S keys swallowed on keydown: their keyups are swallowed too
    private readonly Func<uint, bool>? _isPhysicallyDown;
    private bool _winDown;
    private bool _chorded;
    private bool _panelUsed;
    private volatile bool _filesKey, _clipboardKey, _shotKey, _numberKeys;

    /// <summary>Win+1 to 9 are ours. Set from any thread.</summary>
    public bool NumberKeys { get => _numberKeys; set => _numberKeys = value; }

    /// <summary>Win+V is ours. Set from any thread.</summary>
    public bool ClipboardKey { get => _clipboardKey; set => _clipboardKey = value; }

    /// <summary>Win+Shift+S is ours. Set from any thread.</summary>
    public bool ShotKey { get => _shotKey; set => _shotKey = value; }

    /// <summary>Win+E is ours (NotWin Files is installed and on). Set from any thread.</summary>
    public bool FilesKey { get => _filesKey; set => _filesKey = value; }

    /// <param name="isPhysicallyDown">
    /// Optional check (GetAsyncKeyState in the app) used to drop keys whose keyup the hook never saw,
    /// e.g. the L of Win+L released on the lock screen. Without it such a key would block lone Win forever.
    /// </param>
    public LoneWinDetector(Func<uint, bool>? isPhysicallyDown = null) => _isPhysicallyDown = isPhysicallyDown;

    public KeyVerdict OnKey(uint vk, bool down, bool injectedByUs)
    {
        if (injectedByUs) return Nothing; // our own mask key

        if (vk is LWin or RWin)
        {
            if (down)
            {
                // "Win already down" but Win is not physically down: its keyup was missed (released on the lock
                // screen after Win+L, Ctrl+Alt+Del or a UAC prompt). In an LL hook the async state updates after
                // the hook returns, so a real auto-repeat reads "down" and a fresh press reads "up".
                if (_winDown && _isPhysicallyDown is not null && !_isPhysicallyDown(vk)) _winDown = false;
                if (!_winDown)
                {
                    if (_isPhysicallyDown is not null) _held.RemoveWhere(k => !_isPhysicallyDown(k));
                    _winDown = true;
                    _chorded = _held.Count > 0; // another key already held: Win is part of a combo
                }
                return Nothing; // auto-repeat downs change nothing
            }

            var lone = _winDown && !_chorded;
            var panelUsed = _panelUsed;
            _winDown = false;
            _chorded = false;
            _panelUsed = false;
            // Win+A/N/E swallowed the letter, so Windows saw Win down + Win up alone: mask it or Start would open.
            if (panelUsed) return new KeyVerdict(Swallow: false, InjectMaskFirst: true, OpenLauncher: false);
            return lone ? new KeyVerdict(Swallow: false, InjectMaskFirst: true, OpenLauncher: true) : Nothing;
        }

        if (vk is KeyA or KeyN or KeyE or KeyV or KeyS || IsNumber(vk))
        {
            if (down && _swallowed.Contains(vk)) return SwallowOnly; // auto-repeat of a swallowed letter
            if (!down && _swallowed.Remove(vk)) return SwallowOnly;  // even if Win was released first
            if (down && _winDown && Ours(vk))
            {
                _swallowed.Add(vk);
                _chorded = true;
                _panelUsed = true;
                return new KeyVerdict(Swallow: true, InjectMaskFirst: false, OpenLauncher: false, OpenPanel: vk is KeyA or KeyN, OpenFiles: vk == KeyE,
                    OpenClipboard: vk == KeyV, OpenShot: vk == KeyS, AppNumber: IsNumber(vk) ? (int)vk - 0x30 : 0, NewWindow: IsNumber(vk) && _held.Any(IsShift));
            }
        }

        if (down)
        {
            _held.Add(vk);
            if (_winDown) _chorded = true;
        }
        else
        {
            _held.Remove(vk);
        }
        return Nothing;
    }

    private bool Ours(uint vk) => vk switch
    {
        KeyS => _shotKey && _held.Any(IsShift) && !_held.Any(k => IsModifier(k) && !IsShift(k)),
        KeyV => _clipboardKey && !ModifierHeld(),
        KeyE => _filesKey && !ModifierHeld(),
        >= 0x31 and <= 0x39 => _numberKeys && !_held.Any(k => IsModifier(k) && !IsShift(k)),
        _ => !ModifierHeld(),
    };

    // Shift / Ctrl / Alt (generic and left/right codes): Win+Shift+A etc. are other shortcuts, not ours.
    private bool ModifierHeld() => _held.Any(IsModifier);
    private static bool IsNumber(uint k) => k is >= 0x31 and <= 0x39;
    private static bool IsModifier(uint k) => k is >= 0x10 and <= 0x12 or >= 0xA0 and <= 0xA5;
    private static bool IsShift(uint k) => k is 0x10 or 0xA0 or 0xA1;
}
