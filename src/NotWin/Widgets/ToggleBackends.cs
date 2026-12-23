using Microsoft.Win32;
using NotWin.Core.Widgets;
using NotWin.Native;
using NotWin.Panel;
using NotWin.Power;
using Windows.Devices.Radios;

namespace NotWin.Widgets;

/// <summary>
/// What a toggle tile switches (Plan 13). <see cref="Changed"/> may fire on any thread; the widget marshals it. Nothing
/// is changed except by <see cref="FlipAsync"/>, which only a click on the tile calls.
/// </summary>
public interface IToggleBackend : IDisposable
{
    Task<ToggleState> ReadAsync();

    Task FlipAsync();

    /// <summary>Where a click goes when the tile is unavailable or blocked by the machine-wide switch.</summary>
    string SettingsUri { get; }

    event Action? Changed;
}

public static class ToggleBackends
{
    /// <summary>The backend for a toggle id (<see cref="WidgetChoices.Toggles"/>).</summary>
    /// <param name="notifPrivacy">Reads / writes the notification-privacy shell setting (for the "notifs" toggle).</param>
    public static IToggleBackend For(string id, KeepAwakeService awake, DarkModeWallpaperHost? wallpaper = null,
        (Func<bool> Get, Action<bool> Set)? notifPrivacy = null) => id switch
    {
        "bluetooth" => new RadioToggle(RadioKind.Bluetooth, "ms-settings:bluetooth"),
        "dark" => new DarkModeToggle(wallpaper),
        "awake" => new KeepAwakeToggle(awake),
        "mic" => new PrivacyToggle("microphone"),
        "camera" => new PrivacyToggle("webcam"),
        "nightlight" => new NightLightToggle(),
        "saver" => new SaverToggle(),
        "notifs" => new NotificationPrivacyToggle(notifPrivacy?.Get ?? (() => false), notifPrivacy?.Set ?? (_ => { })),
        _ => new RadioToggle(RadioKind.WiFi, "ms-settings:network-wifi"),
    };
}

/// <summary>
/// Night light via Windows' undocumented CloudStore blob (2026-12-05). There is no public API, so this reproduces the
/// exact byte change Windows itself makes: flip the state byte (0x13 off / 0x15 on) and insert/remove the 2-byte
/// <c>10 00</c> marker after the blob's second header, then rewrite the "state changed at" Unix-seconds timestamp
/// (<see cref="Stamp"/>) to now. The timestamp is the part that matters: the bluelightreduction service compares it with
/// the state it has already applied and ignores a write that is not newer, so without a fresh stamp the toggle never
/// re-tints the screen (user 2026-12-05). The write is always a valid, reversible blob — worst case it simply doesn't
/// take effect on an unusual build (benign), never corrupting the setting. Any unexpected shape, or no blob yet (night
/// light never set up), reads as Unavailable and the tile opens Settings. A <see cref="RegistryWatch"/> keeps the tile
/// current when Settings changes it.
/// </summary>
public sealed class NightLightToggle : IToggleBackend
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";
    private readonly RegistryWatch _watch;

    public NightLightToggle()
    {
        _watch = new RegistryWatch(Key);
        _watch.Changed += () => Changed?.Invoke();
    }

    public string SettingsUri => "ms-settings:nightlight";
    public event Action? Changed;

    public Task<ToggleState> ReadAsync() => Task.FromResult(StateOf(Read()));

    public Task FlipAsync()
    {
        var data = Read();
        var state = StateOf(data);
        if (state == ToggleState.Unavailable) return Task.CompletedTask;
        var next = state == ToggleState.On ? Transform(data!, on: false) : Transform(data!, on: true);
        if (next is null) return Task.CompletedTask;
        Write(Stamp(next, DateTimeOffset.UtcNow.ToUnixTimeSeconds()) ?? next); // fresh timestamp so Windows applies it
        return Task.CompletedTask;
    }

    private static ToggleState StateOf(byte[]? d) =>
        !Valid(d) ? ToggleState.Unavailable : d![18] == 0x15 ? ToggleState.On : ToggleState.Off;

    // The blob Windows writes: "CB" magic at 0, a second "CB" header at 19, and the state byte at 18 (0x13 off / 0x15 on).
    private static bool Valid(byte[]? d) =>
        d is { Length: >= 24 } && d[0] == 0x43 && d[1] == 0x42
        && d[19] == 0x43 && d[20] == 0x42 && d[21] == 0x01 && d[22] == 0x00
        && d[18] is 0x13 or 0x15;

    /// <summary>Produces the ON or OFF blob from the other, or null when it is already in that state.</summary>
    internal static byte[]? Transform(byte[] d, bool on)
    {
        if (!Valid(d)) return null;
        var list = new List<byte>(d);
        if (on)
        {
            if (list[18] == 0x15) return null; // already on
            list[18] = 0x15;
            list.InsertRange(23, [0x10, 0x00]);
        }
        else
        {
            if (list[18] == 0x13) return null; // already off
            list[18] = 0x13;
            if (list.Count >= 25 && list[23] == 0x10 && list[24] == 0x00) list.RemoveRange(23, 2);
        }
        return [.. list];
    }

    /// <summary>
    /// Rewrites the "state changed at" timestamp (Unix seconds, the 5-byte little-endian varint at bytes 10-14, right
    /// after the <c>2A 06</c> marker) to <paramref name="unixSeconds"/>, leaving every other byte and the length
    /// untouched. Returns null for an unexpected shape, or when the time no longer fits 5 bytes (year > ~3058), so the
    /// caller falls back to writing the un-stamped (still valid) blob. 5 bytes hold any current date, so offsets never move.
    /// </summary>
    internal static byte[]? Stamp(byte[] d, long unixSeconds)
    {
        if (!Valid(d) || d[8] != 0x2A || d[9] != 0x06) return null;
        var v = Varint5(unixSeconds);
        if (v is null) return null;
        var copy = (byte[])d.Clone();
        Array.Copy(v, 0, copy, 10, 5);
        return copy;
    }

    // A value as a 5-byte little-endian base-128 varint, or null if it does not occupy exactly 5 bytes (so the blob's
    // fixed layout is preserved). 5 bytes cover 0 .. 2^35-1 seconds, i.e. every date up to the year ~3058.
    private static byte[]? Varint5(long value)
    {
        if (value < 0 || value >= 1L << 35) return null;
        var b = new byte[5];
        for (var i = 0; i < 5; i++)
        {
            b[i] = (byte)(value & 0x7F);
            value >>= 7;
            if (i < 4) b[i] |= 0x80; // continuation bit on all but the last byte
        }
        return b;
    }

    private static byte[]? Read()
    {
        try { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue("Data") as byte[]; }
        catch (Exception) { return null; }
    }

    private static void Write(byte[] data)
    {
        try { using var k = Registry.CurrentUser.OpenSubKey(Key, writable: true); k?.SetValue("Data", data, RegistryValueKind.Binary); }
        catch (Exception e) { Log.Error("night light write failed", e); }
    }

    public void Dispose() => _watch.Dispose();
}

/// <summary>
/// Notification privacy — a NotWin setting, not a Windows one. On hides notification bodies in the notch (only the app
/// name / icon shows); off shows the full content. On = private (a red tile). Reads and writes the shell setting through
/// the delegates it is given, so the state survives restarts. It is never Unavailable or Blocked, so the tile always flips.
/// </summary>
public sealed class NotificationPrivacyToggle(Func<bool> get, Action<bool> set) : IToggleBackend
{
    public string SettingsUri => "ms-settings:notifications";
    public event Action? Changed;

    public Task<ToggleState> ReadAsync() => Task.FromResult(get() ? ToggleState.On : ToggleState.Off);

    public Task FlipAsync()
    {
        set(!get());
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    public void Dispose() { }
}

/// <summary>Wi-Fi / Bluetooth radio, the same calls as quick settings.</summary>
public sealed class RadioToggle(RadioKind kind, string settingsUri) : IToggleBackend
{
    private Radio? _radio;
    private bool _disposed;

    public string SettingsUri => settingsUri;
    public event Action? Changed;

    public async Task<ToggleState> ReadAsync()
    {
        if (_radio is null)
        {
            _radio = await RadioService.FindAsync(kind);
            if (_radio is null) return ToggleState.Unavailable;
            if (_disposed) return ToggleState.Unavailable;
            _radio.StateChanged += OnStateChanged;
        }
        return _radio.State == RadioState.On ? ToggleState.On : ToggleState.Off;
    }

    public async Task FlipAsync()
    {
        var on = await ReadAsync() == ToggleState.On;
        await RadioService.SetAsync(kind, !on);
    }

    private void OnStateChanged(Radio sender, object args) => Changed?.Invoke();

    public void Dispose()
    {
        _disposed = true;
        if (_radio is not null) _radio.StateChanged -= OnStateChanged;
    }
}

/// <summary>
/// What the Dark mode tile needs to swap the wallpaper (Plan 13 follow-up): a way to set it, NotWin's dark and white dot
/// wallpapers and a file-exists check.
/// </summary>
public sealed record DarkModeWallpaperHost(Action<string> Apply, string DarkPath, string LightPath, Func<string, bool> Exists);

/// <summary>
/// Windows' app and system theme together (HKCU Personalize), then the theme-change broadcast. With a
/// <see cref="DarkModeWallpaperHost"/>, the wallpaper follows: NotWin's dark dot wallpaper in dark mode, its white one in
/// light mode (<see cref="DarkModeWallpaper"/>); only this click ever changes the wallpaper.
/// </summary>
public sealed class DarkModeToggle : IToggleBackend
{
    private const string DefaultKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private readonly DarkModeWallpaperHost? _wallpaper;
    private readonly string _key;
    private readonly bool _broadcast;

    /// <param name="themeKey">The Personalize key under HKCU (tests use a throwaway key).</param>
    /// <param name="broadcast">Tell running apps the theme changed (off in tests).</param>
    public DarkModeToggle(DarkModeWallpaperHost? wallpaper = null, string themeKey = DefaultKey, bool broadcast = true)
    {
        _wallpaper = wallpaper;
        _key = themeKey;
        _broadcast = broadcast;
        SystemEvents.UserPreferenceChanged += OnPreference;
    }

    public string SettingsUri => "ms-settings:colors";
    public event Action? Changed;

    public Task<ToggleState> ReadAsync()
    {
        using var k = Registry.CurrentUser.OpenSubKey(_key);
        if (k is null) return Task.FromResult(ToggleState.Unavailable);
        return Task.FromResult(k.GetValue("AppsUseLightTheme") is int light && light == 0 ? ToggleState.On : ToggleState.Off);
    }

    public async Task FlipAsync() => await SetAsync(dark: await ReadAsync() != ToggleState.On);

    /// <summary>
    /// Light or dark (the tile, and Settings › Theme): Windows' theme, the broadcast, then the matching Lucent
    /// wallpaper. Nothing happens when that theme is already on.
    /// </summary>
    public async Task SetAsync(bool dark)
    {
        if ((await ReadAsync() == ToggleState.On) == dark) return;
        using (var k = Registry.CurrentUser.CreateSubKey(_key))
        {
            var light = dark ? 0 : 1;
            k.SetValue("AppsUseLightTheme", light, RegistryValueKind.DWord);
            k.SetValue("SystemUsesLightTheme", light, RegistryValueKind.DWord);
        }
        if (_broadcast) await Task.Run(() => SystemNative.BroadcastSettingChange("ImmersiveColorSet"));
        if (_wallpaper is { } w)
        {
            var apply = DarkModeWallpaper.For(dark, w.DarkPath, w.LightPath, w.Exists);
            if (apply is not null)
            {
                var path = apply;
                await Task.Run(() => w.Apply(path));
            }
            Log.Info($"dark mode -> {(dark ? "on" : "off")}, wallpaper changed={apply is not null}");
        }
        Changed?.Invoke();
    }

    private void OnPreference(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle) Changed?.Invoke();
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnPreference;
}

/// <summary>Keep awake: the app's one <see cref="KeepAwakeService"/>, so the tile and quick settings stay in step.</summary>
public sealed class KeepAwakeToggle : IToggleBackend
{
    private readonly KeepAwakeService _awake;

    public KeepAwakeToggle(KeepAwakeService awake)
    {
        _awake = awake;
        _awake.Changed += OnChanged;
    }

    public string SettingsUri => "ms-settings:powersleep";
    public event Action? Changed;

    public Task<ToggleState> ReadAsync() => Task.FromResult(_awake.On ? ToggleState.On : ToggleState.Off);

    public Task FlipAsync()
    {
        _awake.Set(!_awake.On);
        return Task.CompletedTask;
    }

    private void OnChanged() => Changed?.Invoke();

    public void Dispose() => _awake.Changed -= OnChanged;
}

/// <summary>
/// Mic / camera access for this user (<see cref="PrivacyConsent"/>): blocking writes Deny to both the apps and the
/// desktop-apps switch, allowing writes Allow to both. When the machine-wide switch is off nothing is written; the tile
/// opens Settings instead. A registry watch keeps the tile current when Settings changes it.
/// </summary>
public sealed class PrivacyToggle : IToggleBackend
{
    private const string DefaultRoot = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";
    private readonly string _key;
    private readonly Func<string?> _machine;
    private readonly RegistryWatch _watch, _watchDesktopApps;

    /// <param name="userRoot">The consent store under HKCU (tests use a throwaway key).</param>
    /// <param name="machine">The machine-wide value (default: read from HKLM).</param>
    public PrivacyToggle(string capability, string? userRoot = null, Func<string?>? machine = null)
    {
        _key = (userRoot ?? DefaultRoot) + @"\" + capability;
        _machine = machine ?? (() => Registry.LocalMachine.OpenSubKey(DefaultRoot + @"\" + capability)?.GetValue("Value") as string);
        SettingsUri = capability == "webcam" ? "ms-settings:privacy-webcam" : "ms-settings:privacy-microphone";
        // The two switches only: the key's own values and NonPackaged's (not the per-app "last used" subkeys).
        _watch = new RegistryWatch(_key);
        _watch.Changed += () => Changed?.Invoke();
        _watchDesktopApps = new RegistryWatch(_key + @"\NonPackaged");
        _watchDesktopApps.Changed += () => Changed?.Invoke();
    }

    public string SettingsUri { get; }
    public event Action? Changed;

    public Task<ToggleState> ReadAsync()
    {
        using var k = Registry.CurrentUser.OpenSubKey(_key);
        using var np = k?.OpenSubKey("NonPackaged");
        return Task.FromResult(PrivacyConsent.State(SafeMachine(), k?.GetValue("Value") as string, np?.GetValue("Value") as string));
    }

    public async Task FlipAsync()
    {
        var state = await ReadAsync();
        if (state is ToggleState.Blocked or ToggleState.Unavailable) return;
        var value = state == ToggleState.On ? "Deny" : "Allow";
        using (var k = Registry.CurrentUser.CreateSubKey(_key))
        {
            k.SetValue("Value", value, RegistryValueKind.String);
            using var np = k.CreateSubKey("NonPackaged");
            np.SetValue("Value", value, RegistryValueKind.String);
        }
        Changed?.Invoke();
    }

    private string? SafeMachine()
    {
        try { return _machine(); }
        catch (Exception) { return null; } // unreadable: treat as Windows' default (allowed)
    }

    public void Dispose()
    {
        _watch.Dispose();
        _watchDesktopApps.Dispose();
    }
}
