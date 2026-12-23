using System.Windows.Threading;
using NotWin.Core;
using NotWin.Core.Launcher;
using NotWin.Core.Notch;

namespace NotWin;

/// <summary>NotWin's own parts in place of Windows' (2026-12-23). Each is guarded: one that fails leaves its keys to Windows.</summary>
public partial class App
{
    private Switcher.WindowSwitcher? _switcher;
    private Panel.BrightnessWatcher? _brightness;
    private Native.BrightnessBarHook? _brightnessBar;
    private Panel.SlidersSection? _sliders;
    private readonly BrightnessSteps _brightnessSteps = new();
    private Widgets.DeviceBatteryService? _soundBattery;
    private DispatcherTimer? _soundBatteryEnd;
    private string? _soundDevice;
    private Clips.ClipboardPanel? _clipPanel;
    private Tools.ToolRunner? _tools;

    private void StartParts()
    {
        Part("level card", StartLevel);
        Part("dock extras", StartDockExtras);
        Part("window switcher", StartSwitcher);
        Part("window snapping", StartSnapper);
        if (Launcher.FilesLink.Installed && _controller is { } settings)
            Part("device arrivals", () => _devices = new(() => settings.Settings.OwnDevices, args => Launcher.FilesLink.Start(args)));
        if (_launcher is { } launcher) launcher.CopyAnswer = value =>
        {
            for (var i = 0; ; i++) // another program may be holding the clipboard
            {
                try { System.Windows.Clipboard.SetText(value); break; }
                catch (System.Runtime.InteropServices.COMException) when (i < 5) { Thread.Sleep(30); }
                catch (System.Runtime.InteropServices.COMException) { return; }
            }
            _notch?.NotifyLocal("Calculator", "Copied", "clip");
        };
        if (_tools is { } tools && _winKeys is { } w) w.ShotRequested += tools.Shot;
        if (_clips is { } clips && _winKeys is { } k)
        {
            _clipPanel = new(clips);
            k.ClipboardRequested += () => Part("clipboard panel", _clipPanel.Toggle);
        }
        if (_winKeys is { } t) t.TasksRequested += () => Launcher.PartLink.Open("Tasks");
        if (_launcher is { } search && _controller is { } own)
        {
            search.WindowsOf = own.WindowsOf;
            search.SwitchTo = own.SwitchTo;
            search.CloseWindows = own.CloseWindows;
            search.Note = StartNote;
            search.HasCommand = what => what switch { "shot" => _tools is not null, "clips" => _clipPanel is not null, "quick" => _panel is not null, _ => true };
            search.RunCommand = DoCommand;
            search.OwnOn = part => own.Settings.OwnInSearch && part switch
            {
                "Files" => Launcher.FilesLink.Installed,
                "Shot" => _tools is not null,
                _ => Launcher.PartLink.Installed(part),
            };
            search.OpenOwn = part => part switch
            {
                "Files" => Launcher.FilesLink.Start(""),
                "Shot" => Shoot(),
                _ => Launcher.PartLink.Open(part),
            };
        }
        if (_controller is { } c) UseParts(c.Settings);
    }

    private void StartDockExtras()
    {
        if (_controller is not { } dock) return;
        if (_winKeys is { } keys) keys.AppNumberPressed += dock.OpenNumber;
        if (_notch is { } notch) dock.ShowLevel = notch.ShowLevel;
        if (_mouse is { } mouse) mouse.Moved += dock.OnCursorMoved;
        dock.TrayIcons = _trayIcons = new();
        if (_taskbar is { } bar) bar.TaskbarRecreated += _trayIcons.Raise;
        if (_dock is { } window)
        {
            if (_launcher is { } launcher) launcher.SurfaceChanged += window.ShowOpen;
            if (_tray is { } tray && _notch is { } level)
                window.VolumeWheel += steps =>
                {
                    var now = (Percent: tray.VolumePercent, tray.Muted);
                    for (var i = 0; i < Math.Abs(steps); i++) now = tray.OnVolumeKey(steps > 0 ? Core.Launcher.VolumeKey.Up : Core.Launcher.VolumeKey.Down);
                    if (dock.Settings.LevelCard) level.ShowLevel(new(LevelKind.Volume, now.Percent, now.Muted));
                };
        }
        if (_notifications is not { } notes) return;
        var (reading, again) = (false, false);
        async void Read()
        {
            if (reading) { again = true; return; } // several at once: one more reading at the end is enough
            reading = true;
            try
            {
                do { again = false; dock.SetNotifications(await notes.GetAllAsync()); } while (again);
            }
            catch (Exception e) { Log.Error("dock unread failed", e); }
            finally { reading = false; }
        }
        notes.ListChanged += Read;
    }

    // The next alarm within a day, and a battery that is running low.
    private string? StartNote()
    {
        var now = DateTime.Now;
        var parts = new List<string>();
        if (_alarms is { } a && Core.Alarms.AlarmRules.Next(a.Alarms, now) is { } next && next.At - now < TimeSpan.FromHours(24)) parts.Add("Alarm " + next.At.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture));
        if (_tray is { HasBattery: true, BatteryPercent: <= 20 } t) parts.Add($"Battery {t.BatteryPercent}%");
        return parts.Count == 0 ? null : string.Join("   ", parts);
    }

    private void DoCommand(string what)
    {
        switch (what)
        {
            case "lock": Native.PowerNative.Lock(); break;
            case "shot": Shoot(); break;
            case "clips": _ = Dispatcher.BeginInvoke(async () => { await Task.Delay(150); _clipPanel?.Toggle(); }); break; // it pastes into the window in front: that one must be back first
            case "quick": _panel?.Open(); break;
            case "dark": _ = SwitchTheme(); break;
        }
    }

    private async Task SwitchTheme()
    {
        try
        {
            using var theme = new Widgets.DarkModeToggle(BuildDarkWallpaper());
            await theme.SetAsync(Widgets.WidgetTheme.Light);
        }
        catch (Exception e) { Log.Error("theme switch failed", e); }
    }

    private bool Shoot()
    {
        if (_tools is not { } t) return false;
        _ = Dispatcher.BeginInvoke(async () => { await Task.Delay(250); t.Shot(); }); // the launcher is out of the picture by then
        return true;
    }

    private static void Part(string name, Action start)
    {
        try { start(); }
        catch (Exception e) { Log.Error($"{name} failed", e); }
    }

    /// <summary>The Settings switches, at the start and after one was moved.</summary>
    private void UseParts(ShellSettings s)
    {
        Theme.Clicks.On = s.Clicks;
        if (_winKeys is not { } keys) return;
        keys.VolumeKeys = s.LevelCard && _notch is not null && _tray is not null;
        keys.ClipboardKey = s.ClipboardPanel && _clipPanel is not null;
        keys.UseShotKey(s.ShotTool && _tools is not null, PrintScreenSnips());
        keys.NumberKeys = s.DockNumbers;
        _controller?.PaintMarks();
        _trayIcons?.Use(s.OwnTray);
        keys.TasksKey = s.TasksKey && Launcher.PartLink.Installed("Tasks");
        keys.Switcher.Enabled = s.WindowSwitcher && _switcher is not null;
    }

    /// <summary>The Settings card: NotWin's part or Windows' own, one by one.</summary>
    private Settings.SettingsWindow.PartOptions PartSwitches(Dock.DockController dock)
    {
        Settings.SettingsWindow.PartSwitch Row(string label, Func<ShellSettings, bool> get, Func<ShellSettings, bool, ShellSettings> with) =>
            new(label, () => get(dock.Settings), on => { dock.UpdateSettings(s => with(s, on)); UseParts(dock.Settings); });
        var rows = new List<Settings.SettingsWindow.PartSwitch>
        {
            Row("Volume and brightness in the notch", s => s.LevelCard, (s, on) => s with { LevelCard = on }),
            Row("Win+1 to 9 open the dock's apps", s => s.DockNumbers, (s, on) => s with { DockNumbers = on }),
            Row("Unread numbers on the dock's icons", s => s.DockUnread, (s, on) => s with { DockUnread = on }),
            Row("Quiet clicks for switches and the timer", s => s.Clicks, (s, on) => s with { Clicks = on }),
            Row("Recent files in Start", s => s.StartRecent, (s, on) => s with { StartRecent = on }),
            Row("Hidden icons in NotWin's own list", s => s.OwnTray, (s, on) => s with { OwnTray = on }),
            Row("Alt+Tab: NotWin's windows", s => s.WindowSwitcher, (s, on) => s with { WindowSwitcher = on }),
            Row("Drag a window to the notch for layouts", s => s.SnapFromNotch, (s, on) => s with { SnapFromNotch = on }),
            Row("Win+V: NotWin's clipboard", s => s.ClipboardPanel, (s, on) => s with { ClipboardPanel = on }),
            Row("Win+Shift+S: NotWin's screenshots", s => s.ShotTool, (s, on) => s with { ShotTool = on }),
        };
        if (Launcher.PartLink.Installed("Tasks")) rows.Add(Row("Ctrl+Shift+Esc opens NotWin Tasks", s => s.TasksKey, (s, on) => s with { TasksKey = on }));
        if (Launcher.PartLink.Installed("Photos")) rows.Add(Row("Files opens photos, videos and notes in NotWin", s => s.OwnPrograms, (s, on) => s with { OwnPrograms = on }));
        if (Launcher.FilesLink.Installed) rows.Add(Row("Phones and pen drives open in NotWin Files", s => s.OwnDevices, (s, on) => s with { OwnDevices = on }));
        if (Launcher.FilesLink.Installed) rows.Add(Row("Search opens NotWin's apps, not Windows'", s => s.OwnInSearch, (s, on) => s with { OwnInSearch = on }));
        return new(rows, Launcher.PartLink.Installed("Photos") ? name => Native.ShellLinkNative.Open("ms-settings:defaultapps?registeredAppMachine=" + Uri.EscapeDataString("NotWin " + name)) : null) { WindowsSnapBar = () => Native.ShellLinkNative.Open("ms-settings:multitasking") };
    }

    // "Use the Print screen key to open screen capture": on unless the user turned it off in Windows' settings.
    private static bool PrintScreenSnips()
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard");
        return k?.GetValue("PrintScreenKeyForSnippingEnabled") is not int v || v != 0;
    }

    // ---- volume, brightness and the sound's device, in the notch

    private void StartLevel()
    {
        if (_tray is not { } tray || _notch is not { } notch || _winKeys is not { } keys || _controller is not { } dock) return;
        keys.VolumePressed += key =>
        {
            var (percent, muted) = tray.OnVolumeKey(key);
            notch.ShowLevel(new(LevelKind.Volume, percent, muted));
        };
        var outputs = new Panel.AudioOutputService();
        outputs.Refresh();
        _soundDevice = outputs.CurrentId;
        tray.DefaultDeviceChanged += () =>
        {
            outputs.Refresh();
            if (outputs.CurrentId == _soundDevice) return;
            _soundDevice = outputs.CurrentId;
            if (dock.Settings.LevelCard && outputs.Current is { } now) ShowSoundDevice(notch, tray, now.Name);
        };
        tray.PropertyChanged += (_, e) =>
        {
            // Plugging in or out changes the brightness by itself.
            if (e.PropertyName == nameof(Dock.TrayStatusService.PluggedIn)) _brightnessSteps.Quiet(DateTimeOffset.Now.AddSeconds(4));
        };
        _brightness = new Panel.BrightnessWatcher();
        _brightness.Changed += percent => Dispatcher.BeginInvoke(() =>
        {
            _sliders?.ShowBrightness(percent);
            if (_brightnessSteps.IsKey(percent, DateTimeOffset.Now) && dock.Settings.LevelCard && _panel?.IsOpen != true) notch.ShowLevel(new(LevelKind.Brightness, percent));
        });
        // Windows' own bar comes at every press, also at 0 % and 100 % where no change is reported (user 2026-12-23).
        // One window serves both, so the volume bar (a headset's own buttons) is answered here too.
        var press = 0;
        var changed = 0L; // when a new brightness was last reported
        _brightness.Changed += _ => Volatile.Write(ref changed, Environment.TickCount64);
        void Answer(Native.WindowsBar bar)
        {
            if (_panel?.IsOpen == true) return; // its sliders show it
            if (bar == Native.WindowsBar.Volume) notch.ShowLevel(new(LevelKind.Volume, tray.VolumePercent, tray.Muted));
            else if (bar == Native.WindowsBar.Brightness && _brightnessSteps.Last is { } at) notch.ShowLevel(new(LevelKind.Brightness, at));
        }
        _brightnessBar = new Native.BrightnessBarHook(() => dock.Settings.LevelCard, () => Dispatcher.BeginInvoke(async () =>
        {
            var mine = ++press;
            await Task.Delay(60); // its size and the new level are known about now
            var bar = _brightnessBar?.Settle() ?? Native.WindowsBar.None;
            if (bar == Native.WindowsBar.None) return;
            if (Environment.TickCount64 - Volatile.Read(ref changed) < 300) bar = Native.WindowsBar.Brightness;
            Answer(bar);
            await Task.Delay(220);
            if (mine == press && _brightnessBar?.Current is Native.WindowsBar.Volume or Native.WindowsBar.Brightness && _brightnessBar.Current != bar) Answer(_brightnessBar.Current);
        }));
        Log.Info($"brightness bar hook installed={_brightnessBar.Installed}");
        _ = Task.Run(async () =>
        {
            var at = await new Panel.BrightnessService().GetAsync().ConfigureAwait(false);
            if (at is { } p) _ = Dispatcher.BeginInvoke(() => { _brightnessSteps.IsKey(p, DateTimeOffset.Now); _brightness?.Start(); });
        });
    }

    // The battery follows a moment later: Bluetooth devices report it only when asked.
    private void ShowSoundDevice(Notch.NotchController notch, Dock.TrayStatusService tray, string full)
    {
        var name = LevelCard.ShortName(full);
        notch.ShowLevel(new(LevelKind.Device, 0, Name: name));
        EndSoundBattery();
        var asked = _soundBattery = new Widgets.DeviceBatteryService(tray);
        asked.Changed += () =>
        {
            if (asked != _soundBattery || asked.Devices.FirstOrDefault(d => !d.IsLaptop && d.Percent is not null && d.Name.Length > 2 && full.Contains(d.Name, StringComparison.OrdinalIgnoreCase)) is not { Percent: { } p }) return;
            if (notch.ShowsLevel) notch.ShowLevel(new(LevelKind.Device, 0, Name: name, Battery: p));
            Dispatcher.BeginInvoke(EndSoundBattery);
        };
        _soundBatteryEnd = new() { Interval = TimeSpan.FromSeconds(5) };
        _soundBatteryEnd.Tick += (_, _) => EndSoundBattery();
        _soundBatteryEnd.Start();
    }

    private void EndSoundBattery()
    {
        _soundBatteryEnd?.Stop();
        _soundBattery?.Dispose();
        _soundBattery = null;
    }

    // ---- Alt+Tab

    private void StartSwitcher()
    {
        if (_controller is not { } dock || _winKeys is not { } keys) return;
        var switcher = new Switcher.WindowSwitcher(() => dock.OpenWindows, dock.AppName, keys.Switcher);
        dock.WindowsChanged += switcher.WindowsChanged;
        keys.SwitchPressed += switcher.On;
        _switcher = switcher;
    }

    // ---- a window dragged to the notch

    private Dock.TrayIconService? _trayIcons;
    private Snap.WindowSnapper? _snapper;
    private Shell.DeviceOpener? _devices;

    private void StartSnapper()
    {
        if (_controller is not { } dock || _mouse is not { } mouse || _notch is not { } notch) return;
        _snapper = new(mouse, () => dock.Settings.SnapFromNotch, notch.SetSnapping);
    }

    private void StopParts()
    {
        _trayIcons?.Dispose();
        _snapper?.Dispose();
        _devices?.Dispose();
        _switcher?.Dispose();
        _brightness?.Dispose();
        _brightnessBar?.Dispose();
        EndSoundBattery();
    }
}
