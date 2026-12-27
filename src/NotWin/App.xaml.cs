using System.IO;
using System.Windows;
using NotWin.Core;
using NotWin.Dock;
using NotWin.Interop;
using NotWin.Native;
using NotWin.Shell;
using NotWin.Startup;

namespace NotWin;

public partial class App : Application
{
    private TaskbarController? _taskbar;
    private SessionWatcher? _session;
    private DockWindow? _dock;
    private DockReveal? _reveal;
    private MouseEdgeHook? _mouse;
    private FullscreenMonitor? _fullscreen;
    private DockController? _controller;
    private TrayStatusService? _tray;
    private DockAppBar? _appBar;
    private HookThread? _hooks;
    private Launcher.WinKeyListener? _winKeys;
    private Widgets.SnakeWidget? _snake;
    private Launcher.LauncherController? _launcher;
    private Launcher.AppIndex? _index;
    private Notch.NotchController? _notch;
    private Timing.TimerService? _timer;
    private Clips.ClipboardService? _clips;
    private readonly Power.KeepAwakeService _awake = new();
    private Widgets.ScreenTimeTracker? _screenTime;
    private Tasks.AppUseTracker? _appUse;

    // Light / dark switches NotWin's wallpaper too, with a cross-fade (Plan 13 follow-up; the Dark mode tile and
    // Settings › Theme): the user's custom wallpaper per theme when one is set (Plan 15), otherwise the soft Lucent pair.
    // The tile outlives a wallpaper change, so which file to show is decided at the click, not when the tile is built.
    private Widgets.DarkModeWallpaperHost BuildDarkWallpaper()
    {
        var walls = Path.Combine(AppContext.BaseDirectory, "Wallpapers");
        string dark = Path.Combine(walls, "nothing_lucent_dark.png"), light = Path.Combine(walls, "nothing_lucent_light.png");
        return new Widgets.DarkModeWallpaperHost(p => Native.WallpaperNative.ApplyFaded(CustomWallpaperNow(p == light) ?? p), dark, light, File.Exists);
    }

    // The custom wallpaper for that theme, or null when none is set (or its file is gone).
    private string? CustomWallpaperNow(bool light)
    {
        if (_controller?.Settings is not { CustomWallpaper.Length: > 0 } s) return null;
        var file = CustomWallpaperFile(light, s.CustomWallpaperGen);
        return File.Exists(file) ? file : null;
    }

    private string WallpaperDir => Path.Combine(DataDir, "wallpaper");
    private string CustomWallpaperFile(bool light, int gen) => Path.Combine(WallpaperDir, $"custom_{(light ? "light" : "dark")}_{gen}.png");

    // Pick a picture: generate a blurred, dotted wallpaper for light and dark, remember it, and apply the current theme's.
    private void SetCustomWallpaper(string source)
    {
        if (_controller is not { } ctl) return;
        var gen = ctl.Settings.CustomWallpaperGen + 1;
        if (GenerateWallpapers(source, gen)) UseCustomWallpaper(source, gen);
        else Log.Error("custom wallpaper: could not generate", null);
    }

    private bool GenerateWallpapers(string source, int gen)
    {
        var screen = Native.DockWindowNative.GetPrimaryMonitor().Bounds;
        int w = screen.Right - screen.Left, h = screen.Bottom - screen.Top;
        if (w <= 0 || h <= 0) (w, h) = (1600, 900);
        return Widgets.CustomWallpaper.Generate(source, false, CustomWallpaperFile(false, gen), w, h)
               && Widgets.CustomWallpaper.Generate(source, true, CustomWallpaperFile(true, gen), w, h);
    }

    private void UseCustomWallpaper(string source, int gen)
    {
        if (_controller is not { } ctl) return;
        ctl.UpdateSettings(s => s with { CustomWallpaper = source, CustomWallpaperGen = gen });
        CleanOldWallpapers(gen);
        Log.Info("custom wallpaper set"); // never the path
        var file = CustomWallpaperFile(Widgets.WidgetTheme.Light, gen);
        Task.Run(() => Native.WallpaperNative.ApplyFaded(file));
    }

    // A wallpaper applied in Windows (Settings, a photo's "Set as background", another app) gets the blur and dots by itself
    // (user 2026-12-22). Windows announces one change several times, so wait for it to settle.
    private readonly System.Windows.Threading.DispatcherTimer _wallpaperSettled = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _adoptingWallpaper;

    private void FollowWindowsWallpaper()
    {
        _wallpaperSettled.Tick += (_, _) => { _wallpaperSettled.Stop(); AdoptWallpaper(); };
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnWallpaperPreference;
        AdoptWallpaper(); // one applied while NotWin was not running
    }

    private void OnWallpaperPreference(object? sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (Microsoft.Win32.UserPreferenceCategory.Desktop or Microsoft.Win32.UserPreferenceCategory.General)) return;
        Dispatcher.BeginInvoke(() => { _wallpaperSettled.Stop(); _wallpaperSettled.Start(); });
    }

    private void AdoptWallpaper()
    {
        if (_adoptingWallpaper || _controller is not { } ctl) return;
        var source = Native.WallpaperNative.CurrentPicture();
        if (!Core.Widgets.WallpaperAdoption.ShouldAdopt(source, WallpaperDir) || !File.Exists(source)) return;
        _adoptingWallpaper = true;
        var gen = ctl.Settings.CustomWallpaperGen + 1;
        // Off the UI thread: a screen-sized picture takes a moment. WPF drawing wants an STA thread.
        var t = new Thread(() =>
        {
            var made = GenerateWallpapers(source, gen);
            System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
            Dispatcher.BeginInvoke(() =>
            {
                _adoptingWallpaper = false;
                if (!made) return; // already logged; the user's own picture stays
                // Changed again, or one picked in Settings, while this one was being made: that one wins.
                var stale = _controller?.Settings.CustomWallpaperGen != gen - 1
                            || !string.Equals(Native.WallpaperNative.CurrentPicture(), source, StringComparison.OrdinalIgnoreCase);
                if (stale) AdoptWallpaper();
                else UseCustomWallpaper(source, gen);
            });
        }) { IsBackground = true, Name = "wallpaper" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    private void ClearCustomWallpaper()
    {
        if (_controller is not { } ctl) return;
        ctl.UpdateSettings(s => s with { CustomWallpaper = null });
        Log.Info("custom wallpaper cleared; back to the Lucent wallpaper");
        var walls = Path.Combine(AppContext.BaseDirectory, "Wallpapers");
        var lucent = Path.Combine(walls, Widgets.WidgetTheme.Light ? "nothing_lucent_light.png" : "nothing_lucent_dark.png");
        if (File.Exists(lucent)) Task.Run(() => Native.WallpaperNative.ApplyFaded(lucent));
    }

    // The theme changed while a custom wallpaper is set (Windows' own switch too, not just the tile): show its matching file.
    private void ApplyCustomWallpaperForTheme()
    {
        if (_controller?.Settings is not { CustomWallpaper.Length: > 0 } s) return;
        var file = CustomWallpaperFile(Widgets.WidgetTheme.Light, s.CustomWallpaperGen);
        if (File.Exists(file)) Task.Run(() => Native.WallpaperNative.ApplyFaded(file));
    }

    private void CleanOldWallpapers(int keepGen)
    {
        try
        {
            if (!Directory.Exists(WallpaperDir)) return;
            foreach (var f in Directory.EnumerateFiles(WallpaperDir, "custom_*.png"))
                if (!Path.GetFileNameWithoutExtension(f).EndsWith("_" + keepGen, StringComparison.Ordinal))
                    try { File.Delete(f); } catch (IOException) { }
        }
        catch (Exception e) { Log.Error("cleaning old wallpapers failed", e); }
    }

    // On startup, regenerate the custom wallpaper files if they went missing (e.g. after a reinstall), so theme toggles work.
    private void EnsureCustomWallpaper()
    {
        if (_controller?.Settings is not { CustomWallpaper.Length: > 0 } s || !File.Exists(s.CustomWallpaper)) return;
        var dark = CustomWallpaperFile(false, s.CustomWallpaperGen);
        var light = CustomWallpaperFile(true, s.CustomWallpaperGen);
        if (File.Exists(dark) && File.Exists(light)) return;
        GenerateWallpapers(s.CustomWallpaper, s.CustomWallpaperGen);
    }
    private Forecast.WeatherService? _weather;
    private GoogleCalendar.GoogleCalendarService? _calendar;
    private Notch.Dashboard.SharedNotes? _notes; // the notch tile and the desktop widget share one note (Plan 9)
    private Alarms.AlarmService? _alarms;
    private readonly System.Windows.Threading.DispatcherTimer _alarmTick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly System.Windows.Threading.DispatcherTimer _alarmQuiet = new() { Interval = TimeSpan.FromSeconds(60) };
    private System.Windows.Media.MediaPlayer? _alarmSound;
    private readonly System.Windows.Threading.DispatcherTimer _alarmBeep = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private Alarms.AlarmRingWindow? _ringWindow;
    private Sync.SyncService? _sync;
    private string _syncStatus = "OFF";
    private System.IO.FileSystemWatcher? _syncWatch;
    private readonly System.Windows.Threading.DispatcherTimer _syncTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly System.Windows.Threading.DispatcherTimer _syncSoon = new() { Interval = TimeSpan.FromSeconds(2) };
    private Widgets.DesktopWidgets? _widgets;
    private readonly Core.Widgets.SnakeKeyGate _snakeGate = new(); // one gate for whichever snake is on the desktop
    private Dock.AppIconCache? _folderIcons; // shared by every app folder
    private Widgets.FaviconCache? _favicons; // shared by every bookmarks folder

    private static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NotWin");
    private Media.MediaSessionService? _media;
    private Notifications.NotificationService? _notifications;
    private Panel.QuickPanelController? _panel;
    private Update.UpdateService? _update;
    private readonly System.Net.Http.HttpClient _updateHttp = new();
    private readonly System.Windows.Threading.DispatcherTimer _updateStartupCheck = new() { Interval = TimeSpan.FromSeconds(5) };
    private bool _secondInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        DllSearch.Restrict(); // only the app folder and System32 (security review 2026-11-21)
        base.OnStartup(e);
        // `--quit`: ask the running shell to quit cleanly, then exit (never becomes a shell itself).
        if (QuitCommand.IsRequested(e.Args))
        {
            _secondInstance = true;
            Shutdown(QuitCommand.Run());
            return;
        }
        // A shell restarted after a cancelled shutdown waits for the old one to finish exiting first.
        if (NotWin.Core.Shell.RestartArgs.WaitFor(e.Args) is int previous) WaitForExit(previous);
        Theme.WheelGlide.Install();
        // 1. Single instance: a second copy exits before any UI; opened from Start, it asks the running one for its window.
        if (!SingleInstance.TryAcquire())
        {
            if (NotWin.Core.Shell.OpenArgs.Wanted(e.Args)) OpenCommand.AskRunning();
            _secondInstance = true;
            Shutdown(0);
            return;
        }
        // Plan 12: never run next to a still-running Nothing Shell (two docks, and its folder would be copied while it is
        // still writing it). install.ps1 stops it first; any other start just exits.
        if (SingleInstance.IsHeld(NotWin.Startup.LegacyNames.InstanceMutex))
        {
            Log.Info("Nothing Shell is still running: exiting (install.ps1 replaces it)");
            _secondInstance = true;
            SingleInstance.Release();
            Shutdown(0);
            return;
        }
        // Plan 12: carry the data over from the old name once, before anything writes into the new folder.
        MigrateFromNothingShell();

        // Diagnoses slow teardown: compare with the "exit" line in the log.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Log.Info("process exit");

        // Software rendering: the shell's surfaces are small, flat and mostly idle. Measured on the dev PC (Release,
        // ~60 s idle): working set 96 -> 68 MB, private 50 -> 25 MB, same idle CPU (0) and the same reveal frame
        // pacing (~19 ms average frame gap) as hardware rendering. Must be set before any window is created.
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

        // Register crash/exit restore paths before the taskbar is touched. The appbar goes first: a leaked
        // reservation leaves a dead strip at the bottom of the screen until Explorer restarts.
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            try { RestoreShell(); }
            finally { Log.Error("unhandled exception", args.ExceptionObject as Exception); }
        };
        DispatcherUnhandledException += (_, args) =>
        {
            try { RestoreShell(); }
            finally { Log.Error("dispatcher unhandled exception", args.Exception); }
            // Not marked handled: the crash continues.
        };
        // Session end (user 2026-11-27): give the taskbar back when Windows asks to end the session, and come back if
        // that shutdown or sign-out is then cancelled (before, NotWin stayed running with the Windows taskbar back).
        _session = new SessionWatcher();
        _session.GiveBack += RestoreShell;
        _session.Resume += RestartShell;
        try { _session.Start(); }
        catch (Exception ex) { Log.Error("session watcher failed to start", ex); SessionEnding += (_, _) => RestoreShell(); }

        var uiAccess = TokenInfo.GetUiAccess() ? 1 : 0;
        Log.Info($"startup uiAccess={uiAccess} pid={Environment.ProcessId}");
        if (RelaunchForUiAccess(uiAccess == 1, e.Args)) return;
        var hasIdentity = PackageIdentity.HasIdentity(out var packageName);
        Log.Info($"package identity={hasIdentity} name={packageName ?? "(none)"}");

        // 2. Conflict gate: nothing touches the taskbar while Fenn is running.
        if (!ConflictGate.CheckOrWait())
        {
            Log.Info("conflict gate: user quit");
            Shutdown(0);
            return;
        }

        // 3. Taskbar.
        _taskbar = new TaskbarController();
        _taskbar.Start();
        _appBar = new DockAppBar();
        // Explorer restarted: the taskbar was just hidden again; now re-claim the reserved strip.
        // Both events follow Explorer being busy, which is when Windows may have dropped the LL mouse hook: renew it.
        _taskbar.TaskbarRecreated += () =>
        {
            _taskbar.AppBarReRegistered = _appBar.ReRegister();
            _mouse?.Reinstall();
            _widgets?.Rebuild(); // backup for the widget windows' own loss signal
        };
        _taskbar.TaskbarReHidden += () => _mouse?.Reinstall();
        _taskbar.QuitRequested += () => Shutdown(); // `NotWin.exe --quit`: same exit path as the menu's Quit
        _taskbar.OpenRequested += ShowOpened;

#if DEBUG
        Theme.FontCheck.Run(Resources);
#endif
        // App launches go through Explorer (normal integrity); report any fallback.
        ShellLinkNative.OnError = (message, ex) => { if (ex is null) Log.Info(message); else Log.Error(message, ex); };

        // Low-level hooks (mouse edge, Win key) run on their own message-loop thread so a busy UI thread can't
        // make Windows drop them.
        _hooks = new HookThread("NotWin.Hooks");

        // App index (launcher search, pin names): first build in the background; nothing waits for it.
        _index = new Launcher.AppIndex(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NotWin"));
        _ = _index.RefreshIfStaleAsync(TimeSpan.Zero);

        // 4. Dock, then 5. StartWithWindows (only from settings that were actually read).
        SyncAtStart(); // Plan 9: a newer copy from another PC is in place before anything reads the settings
        var (settings, loadedOk) = StartDock();
        ApplyStartWithWindows(settings, loadedOk);

        // 6. Lone Win key -> launcher. LL hooks live on their own thread so a busy UI thread can't lose them.
        StartLauncher();
        if (NotWin.Core.Shell.OpenArgs.Wanted(e.Args))
        {
            try { OpenWindow.Welcome(); }
            catch (Exception ex) { Log.Error("the greeting failed", ex); }
        }
    }

    private void StartLauncher()
    {
        var index = _index!;
        _launcher = new Launcher.LauncherController(index, new Launcher.FileSearchService());
        // Launcher right-click "Pin to taskbar" / "Unpin from taskbar" toggles the dock's own pinned-apps list. The
        // dock (_controller) is built by StartDock() before this runs; the lambdas are only invoked on a menu click, so
        // the null-conditional is just belt and braces.
        _launcher.PinToTaskbar = (appId, name, target) => _controller?.PinApp(appId, name, target);
        _launcher.UnpinFromTaskbar = appId => _controller?.UnpinApp(appId);
        _launcher.IsPinnedToTaskbar = appId => _controller?.IsAppPinned(appId) ?? false;
        _launcher.ShowRecent = () => _controller?.Settings.StartRecent ?? true;
        _launcher.Weather = () => _weather?.Current is { } r && !Core.Forecast.WeatherRules.IsStale(r, DateTimeOffset.Now)
            ? new(Core.Forecast.WeatherRules.Glyph(r.Kind, r.IsDay).ToString(), r.Temp + "°", Widgets.WeatherWidget.Condition(r.Kind)) : null;
        // Notch (spec §6.4): resting time/battery, "Opening ‹name›…" after a launch; hidden in full screen.
        try
        {
            var dockCtl = _controller;
            _notch = new Notch.NotchController(_tray!, _mouse,
                dockCtl is null ? null : () => dockCtl.Settings,
                dockCtl is null ? null : dockCtl.UpdateSettings);
            _notch.SetFullscreen(NotchCovered());

            // The shared timer (spec §6.6): notch tile + live state now, the desktop widget in Plan 5.
            var minutes = dockCtl?.Settings.TimerMinutes ?? 25;
            _timer = new Timing.TimerService(minutes, m => dockCtl?.UpdateSettings(s => s with { TimerMinutes = m }));
            _notch.AttachTimer(_timer);
            _weather = new Forecast.WeatherService(DataDir);
            _notch.SettingsRequested += ShowSettings;
            if (dockCtl is not null)
            {
                dockCtl.SettingsRequested += ShowSettings;
                dockCtl.AddProgramRequested += () => { if (_index is { } ix && BrowseForProgram(ix) is { } item) dockCtl.PinProgram(item.Id, item.Name); };
            }
            _weather.Start(dockCtl?.Settings.Weather);
            // Alarms (Plan 9): checked every second; guarded like the calendar.
            try { StartAlarms(); }
            catch (Exception e) { Log.Error("alarms failed to start", e); }
            // Google Calendar (Plan 6): guarded, a failure leaves the calendar widget showing plain dates.
            try
            {
                _calendar = new GoogleCalendar.GoogleCalendarService(DataDir);
                _calendar.Start();
            }
            catch (Exception e) { Log.Error("google calendar failed to start", e); }
            try { _clips = new Clips.ClipboardService(DataDir); }
            catch (Exception e) { Log.Error("clipboard history failed to start", e); }
            var timer = _timer;
            var tools = _tools = new Tools.ToolRunner(_notch, () => _notch?.RequestSettings(), DataDir);
            _notch.TileFactory = kind => kind switch
            {
                Core.Notch.TileKind.Timer => new Notch.Dashboard.Tiles.TimerTile(timer),
                Core.Notch.TileKind.Media when _media is not null => new Notch.Dashboard.Tiles.MediaTile(_media),
                Core.Notch.TileKind.Clipboard when _clips is not null => new Notch.Dashboard.Tiles.ClipboardTile(_clips, () => _notch!),
                Core.Notch.TileKind.Notes => new Notch.Dashboard.Tiles.NotesTile(_notes ??= new Notch.Dashboard.SharedNotes(new NotesStore(DataDir)), () => _notch!),
                Core.Notch.TileKind.KeepAwake => new Notch.Dashboard.Tiles.KeepAwakeTile(_awake),
                Core.Notch.TileKind.Weather when _weather is not null => new Notch.Dashboard.Tiles.WeatherTile(_weather, () => _notch?.RequestSettings()),
                Core.Notch.TileKind.Shelf => new Notch.Dashboard.Tiles.ShelfTile(new Core.Shelving.ShelfStore(DataDir)),
                Core.Notch.TileKind.GrabText or Core.Notch.TileKind.Color or Core.Notch.TileKind.Snip
                    or Core.Notch.TileKind.Phone or Core.Notch.TileKind.Draw or Core.Notch.TileKind.Settings
                    => new Notch.Dashboard.Tiles.ToolTile(kind, tools.Run),
                _ => new Notch.Dashboard.PlaceholderTile(kind),
            };
            // The notch hides when the screen is covered: a true-fullscreen app, or a maximized window in front
            // (user 2026-12-03: the notch floated over a maximized window). The dock already uses the same signals.
            _fullscreen!.Changed += _ => _notch?.SetFullscreen(NotchCovered());
            _fullscreen.MaximizedChanged += _ => _notch?.SetFullscreen(NotchCovered());
            _launcher.Launched += name => _notch?.Opening(name);

            // Music state: the system media session (Changed arrives on this UI thread).
            _media = new Media.MediaSessionService();
            _media.Changed += snap => _notch?.SetMusic(snap);
            _ = _media.StartAsync();

            // Notifications: shown in the notch for 3.6 s (and listed in the panel, Task 12).
            _notifications = new Notifications.NotificationService();
            var notchIcons = new Dock.AppIconCache();
            _notifications.Added += item =>
            {
                // The "notifs" toggle: when on, redact the body in the notch (the app name / icon still shows). The panel
                // list is unaffected — privacy is only about the glanceable notch peek.
                var n = new Core.Notch.NotchNotification(item.AppId, item.AppName, item.Text);
                if (_controller?.Settings.NotificationPrivacy == true) n = n.Redacted();
                _notch?.Notify(n, string.IsNullOrEmpty(item.AppId) ? null : notchIcons.Get(item.AppId, 40));
            };
            _ = _notifications.StartAsync();
            var notifications = _notifications;
            _timer.Finished += () =>
            {
                Log.Info("timer finished");
                _notch?.NotifyLocal("Timer", "Time is up", "timer");
                notifications.AddLocal("Timer", "Time is up"); // kept in the panel, also when full screen hid the notch
            };
        }
        catch (Exception e) { Log.Error("notch failed to start", e); }

        // Update checker (2026-12-04): quietly ask GitHub for a newer release a few seconds after start, and on a
        // click of the panel row download + run its installer. Guarded: a failure must never take the shell down.
        try
        {
            if (_controller is { } dock && _notifications is { } notifications)
            {
                _updateHttp.DefaultRequestHeaders.UserAgent.ParseAdd("NotWin-UpdateCheck");
                _updateHttp.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                _update = new Update.UpdateService(
                    currentVersion: () => System.Reflection.Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0),
                    getSettings: () => dock.Settings,
                    updateSettings: f => dock.UpdateSettings(f),
                    notify: text => { _notch?.NotifyLocal("NotWin", text, "timer"); notifications.AddUpdate(text); },
                    httpGetJson: (url, ct) => _updateHttp.GetStringAsync(url, ct),
                    downloadToTemp: async (url, progress, ct) =>
                    {
                        // Stream so the update window can show a real progress bar instead of a frozen "Update now".
                        using var resp = await _updateHttp.GetAsync(url, System.Net.Http.HttpCompletionOption.ResponseHeadersRead, ct);
                        resp.EnsureSuccessStatusCode();
                        var total = resp.Content.Headers.ContentLength ?? 0L;
                        var path = Path.Combine(Path.GetTempPath(), "NotWin-Setup.exe");
                        await using (var src = await resp.Content.ReadAsStreamAsync(ct))
                        await using (var dst = File.Create(path))
                        {
                            var buffer = new byte[81920];
                            long read = 0;
                            int n;
                            while ((n = await src.ReadAsync(buffer, ct)) > 0)
                            {
                                await dst.WriteAsync(buffer.AsMemory(0, n), ct);
                                read += n;
                                if (total > 0) progress?.Report((double)read / total);
                            }
                        }
                        progress?.Report(1.0);
                        return path;
                    },
                    // Run the installer quietly (no native "Install NotWin?" / "installed" boxes — those steps live in the
                    // styled update window now) and drop a flag so the freshly-restarted NotWin can show "Updated to X".
                    launch: path =>
                    {
                        try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "NotWin-updated.flag"), ""); } catch (Exception) { }
                        using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true, Arguments = "--quiet" });
                    });
                var update = _update;
                notifications.UpdateClicked += () =>
                {
                    if (update.Available is { } info)
                        Update.UpdateWindow.ShowOrActivate(info, (progress, onPhase, ct) => update.DownloadAndRunAsync(progress, onPhase, ct));
                };
                _updateStartupCheck.Tick += (_, _) => { _updateStartupCheck.Stop(); _ = update.CheckAsync(manual: false); };
                _updateStartupCheck.Start();

                // Just updated: the quiet installer restarted us, so show the "done" confirmation here (styled notch card)
                // in place of setup's old native "installed and running" box.
                try
                {
                    var flag = Path.Combine(Path.GetTempPath(), "NotWin-updated.flag");
                    if (File.Exists(flag))
                    {
                        File.Delete(flag);
                        var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
                        var shown = $"Updated to {new Version(v.Major, v.Minor, Math.Max(v.Build, 0))}";
                        _notch?.NotifyLocal("NotWin", shown, "timer");
                        notifications.AddUpdate(shown);
                    }
                }
                catch (Exception e) { Log.Error("update: post-update notice failed", e); }
            }
        }
        catch (Exception e) { Log.Error("update checker failed to start", e); }

        if (_dock is not null)
        {
            _dock.StartClicked += () => _launcher.Toggle(Launcher.LauncherSurface.Start);
            _dock.SearchClicked += () => _launcher.Toggle(Launcher.LauncherSurface.Search);
        }
        _fullscreen!.Changed += fs => { if (fs) { _launcher?.Close(); _panel?.Close(); } };
        _launcher.VisibleChanged += _ => UpdateNotchCover();

        // Desktop widgets (spec §6.5): on the desktop layer, sharing the timer / media / weather services. Guarded: a
        // failure here must never take the dock, launcher or notch down.
        // Screen time counts from launch, whether or not its widget is on the desktop (Plan 13).
        try
        {
            _screenTime = new Widgets.ScreenTimeTracker(DataDir, () => DateTime.Now, Native.SystemNative.IdleTime);
            _screenTime.Start();
            _appUse = new Tasks.AppUseTracker(DataDir);
        }
        catch (Exception e) { Log.Error("screen time failed to start", e); }
        // Widget cards follow Windows' light / dark app theme (Plan 13 follow-up).
        try
        {
            // The dock follows too (user 2026-11-26: "everything should softly blend").
            Widgets.WidgetTheme.Changed += () => // first: the old look is kept while everything changes beneath it
            {
                if (_widgets is not null && _fullscreen?.IsFullscreen != true) Theme.CrossFade.Begin();
                Theme.ShellTheme.Apply(Resources, Widgets.WidgetTheme.Light);
            };
            Theme.Accent.Use(_controller?.Settings.Accent);
            Widgets.WidgetTheme.FollowWindows();
            Theme.ShellTheme.Apply(Resources, Widgets.WidgetTheme.Light);
            var lightWas = Widgets.WidgetTheme.Light;
            Widgets.WidgetTheme.Changed += () => // the wallpaper follows the theme (Plan 15), but not the accent
            {
                if (lightWas == Widgets.WidgetTheme.Light) return;
                lightWas = Widgets.WidgetTheme.Light;
                ApplyCustomWallpaperForTheme();
            };
            EnsureCustomWallpaper(); // regenerate the custom wallpaper files if they went missing
            FollowWindowsWallpaper(); // blur and dot whatever picture the user applies in Windows
        }
        catch (Exception e) { Log.Error("widget theme failed to start", e); }
        try { StartWidgets(); }
        catch (Exception e) { Log.Error("desktop widgets failed to start", e); }

        try { StartSync(); }
        catch (Exception e) { Log.Error("sync failed to start", e); }

        // Quick-settings panel (spec §6.3): Win+A / Win+N (below) and the dock tray. Guarded like the notch: a failure
        // here must never take the dock and launcher down with it (Win+A / Win+N then simply do nothing).
        try
        {
            var panel = new Panel.QuickPanelController(_reveal);
            var tiles = new Panel.TilesSection(panel.Window.TilesHost);
            panel.Opening += tiles.Refresh;
            var settings = _controller;
            var quick = new Panel.QuickToggles(panel.Window.TogglesHost, id => Widgets.ToggleBackends.For(id, _awake, id == "dark" ? BuildDarkWallpaper() : null,
                (() => settings?.Settings.NotificationPrivacy == true, on => settings?.UpdateSettings(s => s with { NotificationPrivacy = on }))),
                () => settings?.Settings.QuickSwitches, ids => settings?.UpdateSettings(s => s with { QuickSwitches = ids }));
            panel.Opening += quick.Refresh;
            panel.Closed += quick.Closed;
            panel.Window.ChooseWanted += () => quick.Choose(!quick.Choosing);
            panel.Window.SettingsWanted += () => { panel.Close(); ShowSettings(); };
            panel.Opening += () => panel.Window.ShowBattery(_tray!.HasBattery, _tray.BatteryPercent, _tray.Charging);
            var sliders = _sliders = new Panel.SlidersSection(panel.Window.SlidersHost, _tray!, new Panel.BrightnessService());
            panel.Opening += sliders.Refresh;
            panel.Closed += sliders.Rest;
            if (_notifications is not null && _controller is not null)
            {
                var controller = _controller;
                var notes = new Panel.NotificationsSection(panel.Window.NotificationsHost, _notifications,
                    () => controller.Settings, controller.UpdateSettings, panel.Close, () => panel.IsOpen);
                panel.Opening += () => _ = notes.RefreshAsync();
            }
            _panel = panel;
            panel.Window.IsVisibleChanged += (_, _) => UpdateNotchCover(); // after it is really shown / hidden
            if (_dock is not null) _dock.TrayClicked += panel.Toggle;
        }
        catch (Exception e) { Log.Error("quick-settings panel failed to start", e); }

        try
        {
            _winKeys = new Launcher.WinKeyListener(_hooks!, Dispatcher);
            _winKeys.LauncherRequested += _launcher.Toggle;
            _winKeys.PanelRequested += () => _panel?.Toggle();
            _winKeys.FilesRequested += Launcher.FilesLink.OpenNew;
            UseFiles(_controller?.Settings.FilesExplorer ?? true);
            StartParts();
            _winKeys.EscapePressed += () => _widgets?.EndEdit();
            _winKeys.SnakeGate = _snakeGate;
            _winKeys.SnakeKeyPressed += key => _snake?.OnKey(key);
            _winKeys.SnakeReleased += () => _snake?.Release();
        }
        catch (Exception e)
        {
            // Without the hook Win simply opens Windows' Start, which is a safe fallback.
            Log.Error("win key hook failed; Win opens Windows' Start", e);
        }
    }

    // The open dashboard must never sit on top of the launcher or the panel (user feedback 2026-11-19).
    private void UpdateNotchCover() =>
        _notch?.SetCovered(_launcher?.IsOpen == true || _panel?.IsOpen == true);

    private void StartWidgets()
    {
        var dock = _controller;
        if (dock is null || _timer is null) return;
        var widgets = new Widgets.DesktopWidgets(() => dock.Settings, dock.UpdateSettings, (p, save) => CreateWidget(p, save, dock));
        _widgets = widgets;
        _widgets.EditingChanged += editing =>
        {
            if (_winKeys is not null) _winKeys.EscapeWanted = editing; // Esc ends edit mode
            if (editing) _snake?.Release();                            // the snake never keeps the keys while editing
        };
        if (_fullscreen is not null)
        {
            _fullscreen.Changed += fs => _widgets?.SetFullscreen(fs);
            if (_fullscreen.IsFullscreen) widgets.SetFullscreen(true);
            _fullscreen.MaximizedChanged += on => _widgets?.SetCovered(on);
            widgets.SetCovered(_fullscreen.IsMaximizedFront);
        }
        widgets.Start();
    }

    // One widget object per desktop instance (Plan 5b); a removed instance's object is disposed by DesktopWidgets.
    private Widgets.IDesktopWidget? CreateWidget(Core.Widgets.WidgetPlacement p, Action<Core.Widgets.WidgetConfig> save, Dock.DockController dock)
    {
        switch (p.Kind)
        {
            case Core.Widgets.WidgetKind.Clock: return new Widgets.ClockWidget();
            case Core.Widgets.WidgetKind.Toggle:
            {
                return new Widgets.ToggleWidget(id => Widgets.ToggleBackends.For(id, _awake, BuildDarkWallpaper(),
                    (() => dock.Settings.NotificationPrivacy, on => dock.UpdateSettings(s => s with { NotificationPrivacy = on }))),
                    uri => Native.ShellLinkNative.Open(uri));
            }
            case Core.Widgets.WidgetKind.AnalogClock: return new Widgets.AnalogClockWidget(() => DateTime.Now);
            case Core.Widgets.WidgetKind.WorldClock: return new Widgets.WorldClockWidget(() => DateTime.UtcNow);
            case Core.Widgets.WidgetKind.StackedClock: return new Widgets.StackedClockWidget(() => DateTime.Now);
            case Core.Widgets.WidgetKind.Stopwatch:
                return new Widgets.StopwatchWidget(() => TimeSpan.FromTicks(System.Diagnostics.Stopwatch.GetTimestamp() * TimeSpan.TicksPerSecond / System.Diagnostics.Stopwatch.Frequency));
            case Core.Widgets.WidgetKind.SystemMeters: return new Widgets.SystemMetersWidget(() => new Widgets.MeterSampler(Widgets.MeterSampler.ReadSystem));
            case Core.Widgets.WidgetKind.ScreenTime: return _screenTime is null ? null : new Widgets.ScreenTimeWidget(_screenTime);
            case Core.Widgets.WidgetKind.SunCompass:
                if (_weather is not { } weather) return null;
                return new Widgets.SunCompassWidget(() => weather.Place, h => weather.Changed += h, h => weather.Changed -= h, () => DateTime.UtcNow);
            case Core.Widgets.WidgetKind.Timer: return _timer is null ? null : new Widgets.TimerWidget(_timer);
            case Core.Widgets.WidgetKind.Calendar: return new Widgets.CalendarWidget(_calendar, () => _widgets?.Editing == true);
            case Core.Widgets.WidgetKind.Agenda: return new Widgets.AgendaWidget(_calendar);
            case Core.Widgets.WidgetKind.Glance: return new Widgets.GlanceWidget(() => DateTime.Now, _weather, _calendar);
            case Core.Widgets.WidgetKind.Life: return new Widgets.LifeInDotsWidget(() => DateTime.Now);
            case Core.Widgets.WidgetKind.Notes: return new Widgets.NotesWidget(_notes ??= new Notch.Dashboard.SharedNotes(new NotesStore(DataDir)));
            case Core.Widgets.WidgetKind.Alarm: return _alarms is null ? null : new Alarms.AlarmWidget(_alarms);
            case Core.Widgets.WidgetKind.TicTacToe:
                return new Widgets.TicTacToeWidget(() => dock.Settings.TicTacToeScore, score => dock.UpdateSettings(s => s with { TicTacToeScore = score }));
            case Core.Widgets.WidgetKind.Snake:
                return _snake = new Widgets.SnakeWidget(_snakeGate, dock.Settings.SnakeBest,
                    best => dock.UpdateSettings(s => s with { SnakeBest = Math.Max(s.SnakeBest, best) }));
            case Core.Widgets.WidgetKind.Weather: return _weather is null ? null : new Widgets.WeatherWidget(_weather);
            case Core.Widgets.WidgetKind.Media: return _media is null ? null : new Widgets.MediaWidget(_media);
            case Core.Widgets.WidgetKind.Battery:
                // The Bluetooth watcher runs only while a battery widget is on the desktop (the widget owns it).
                return _tray is null ? null : new Widgets.BatteryWidget(new Widgets.DeviceBatteryService(_tray), ownsSource: true);
            case Core.Widgets.WidgetKind.Photo:
            {
                return new Widgets.PhotoFrameWidget(p.Id, p.Config, new Widgets.PhotoStore(Path.Combine(DataDir, "frames")), save);
            }
            case Core.Widgets.WidgetKind.Folder:
                if (_index is not { } index) return null;
                _folderIcons ??= new Dock.AppIconCache();
                return new Widgets.FolderWidget(p.Id, p.Config, () => index.Apps, index.FindApp, _folderIcons, save,
                    browse: () => BrowseForProgram(index));
            case Core.Widgets.WidgetKind.Bookmarks:
                _favicons ??= new Widgets.FaviconCache(DataDir);
                return new Widgets.BookmarksWidget(p.Config, _favicons, save, uri => Native.ShellLinkNative.Open(uri));
            case Core.Widgets.WidgetKind.Files:
                _folderIcons ??= new Dock.AppIconCache();
                return new Widgets.FilesWidget(p.Config, _folderIcons, save, path => Native.ShellLinkNative.Open(path), PickFile, PickFolder);
            default: return null;
        }
    }

    // ---- Sync (Plan 9) ----

    private static void SyncAtStart()
    {
        try
        {
            var folder = new SettingsStore(DataDir).Load().SyncFolder;
            if (folder is null) return;
            var outcome = new Sync.SyncService(DataDir, () => folder).RunOnce();
            Log.Info($"sync at start: reached={outcome.Reached}");
        }
        catch (Exception e) { Log.Error("sync at start failed", e); }
    }

    private void StartSync()
    {
        _sync = new Sync.SyncService(DataDir, () => _controller?.Settings.SyncFolder);
        _syncTimer.Tick += (_, _) => SyncNow();
        _syncSoon.Tick += (_, _) => { _syncSoon.Stop(); SyncNow(); };
        _syncTimer.Start();
        WatchSyncFolder();
        SyncNow();
    }

    // The folder's copy changed (another PC, through OneDrive): sync two seconds after the last change.
    private void WatchSyncFolder()
    {
        _syncWatch?.Dispose();
        _syncWatch = null;
        if (_controller?.Settings.SyncFolder is null || _sync is null) return;
        try
        {
            if (_sync.WatchDirectory() is not { } dir) return; // the folder is gone: never recreated; the 30 s check reports it
            var watch = new System.IO.FileSystemWatcher(dir) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
            void Soon(object? s, FileSystemEventArgs e) => Dispatcher.BeginInvoke(() => { _syncSoon.Stop(); _syncSoon.Start(); });
            watch.Changed += Soon;
            watch.Created += Soon;
            watch.Renamed += (s, e) => Soon(s, e);
            watch.EnableRaisingEvents = true;
            _syncWatch = watch;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Log.Info("sync: the folder cannot be watched (" + e.GetType().Name + "), checking every 30 s");
        }
    }

    private void SyncNow()
    {
        if (_sync is null || _controller is not { } dock) return;
        if (dock.Settings.SyncFolder is null) { _syncStatus = "OFF"; return; }
        Sync.SyncOutcome outcome;
        try { outcome = _sync.RunOnce(); }
        catch (Exception e) { Log.Error("sync failed", e); _syncStatus = "SYNC FAILED"; return; }
        _syncStatus = Sync.SyncStatus.Text(dock.Settings.SyncFolder, outcome.Reached, outcome.Reached ? DateTime.Now : null, Sync.SyncStatus.OneDriveRoots());
        if (outcome.Pulled.Contains("settings.json"))
        {
            var before = dock.Settings;
            var pulled = new SettingsStore(DataDir).Load();
            dock.ApplyExternal(pulled);
            UseAccent();
            if (_widgets is { } widgets)
            {
                if (pulled.WidgetScale != before.WidgetScale) widgets.SetScale(pulled.WidgetScale);
                if (pulled.WidgetList is { } layout) widgets.Replace(layout);
            }
            if (!Equals(pulled.Weather, before.Weather)) _weather?.Start(pulled.Weather);
        }
        if (outcome.Pulled.Contains("notes.txt")) _notes?.Reload();
        if (outcome.Pulled.Contains(Core.Alarms.AlarmStore.FileName)) _alarms?.Reload();
    }

    private void UseAccent()
    {
        if (Theme.Accent.Use(_controller?.Settings.Accent)) Widgets.WidgetTheme.Recolour();
    }

    // The desktop, the notch, their size and the accent at once; the settings window builds itself again.
    private void UseLayout(Func<ShellSettings, ShellSettings> change)
    {
        if (_controller is not { } dock) return;
        dock.UpdateSettings(change);
        _widgets?.EndEdit();
        _widgets?.Rebuild();
        _widgets?.ForgetRemoved(); // another arrangement: what came before it cannot be undone
        _notch?.LayoutChanged();
        if (Theme.Accent.Use(dock.Settings.Accent)) Widgets.WidgetTheme.Recolour();
        else Theme.ShellTheme.Apply(Resources, Widgets.WidgetTheme.Light); // the open windows show the new state
    }

    private void SetSyncFolder(string? folder)
    {
        _controller?.UpdateSettings(s => s with { SyncFolder = folder });
        WatchSyncFolder();
        SyncNow();
    }

    // Alarms (Plan 9): a ring loops Windows' alarm sound for up to a minute, shows in the notch and the panel's list, and
    // puts the Snooze / Stop card at the top of the screen (after full screen ends, if it is still ringing then).
    private void StartAlarms()
    {
        var alarms = new Alarms.AlarmService(new Core.Alarms.AlarmStore(DataDir), () => DateTime.Now);
        _alarms = alarms;
        _alarmTick.Tick += (_, _) =>
        {
            try { alarms.Check(); }
            catch (Exception e) { Log.Error("alarm check failed", e); }
        };
        _alarmTick.Start();
        _alarmQuiet.Tick += (_, _) => { _alarmQuiet.Stop(); alarms.Stop(); };
        alarms.Ringing += alarm =>
        {
            var time = $"{alarm.Hour:00}:{alarm.Minute:00}";
            var sound = Core.Alarms.AlarmSound.Pick(Environment.GetFolderPath(Environment.SpecialFolder.Windows), File.Exists);
            var text = time;
            if (sound is null)
            {
                // Plan 10: never a silent alarm. Beep instead, and say why.
                Log.Info("alarm: no alarm sound file in the Windows Media folder, beeping");
                text = time + " · sound file missing, beeping";
                _alarmBeep.Start();
            }
            else
            {
                try
                {
                    _alarmSound ??= NewAlarmPlayer();
                    _alarmSound.Open(new Uri(sound));
                    _alarmSound.Play();
                }
                catch (Exception e) { Log.Error("alarm sound failed", e); _alarmBeep.Start(); }
            }
            _alarmQuiet.Stop();
            _alarmQuiet.Start();
            _notch?.NotifyLocal("Alarm", text, "timer");
            _notifications?.AddLocal("Alarm", text);
            if (_fullscreen?.IsFullscreen != true) ShowRing(alarm);
        };
        _alarmBeep.Tick += (_, _) => System.Media.SystemSounds.Exclamation.Play();
        alarms.Quiet += () =>
        {
            _alarmQuiet.Stop();
            _alarmBeep.Stop();
            try { _alarmSound?.Stop(); } catch (Exception e) { Log.Error("alarm sound stop failed", e); }
            var ring = _ringWindow;
            _ringWindow = null;
            try { ring?.Close(); } catch (InvalidOperationException) { }
        };
        if (_fullscreen is not null)
            _fullscreen.Changed += fs => { if (!fs && alarms.RingingNow is { } a && _ringWindow is null) ShowRing(a); };
    }

    private System.Windows.Media.MediaPlayer NewAlarmPlayer()
    {
        var player = new System.Windows.Media.MediaPlayer();
        player.MediaEnded += LoopAlarm;
        player.MediaFailed += (_, e) =>
        {
            // The file could not be played (damaged, no audio device): beep instead while it rings.
            Log.Info("alarm: the sound could not be played (" + e.ErrorException?.GetType().Name + "), beeping");
            if (_alarms?.RingingNow is not null) _alarmBeep.Start();
        };
        return player;
    }

    private void LoopAlarm(object? sender, EventArgs e)
    {
        if (_alarms?.RingingNow is null || _alarmSound is not { } p) return;
        p.Position = TimeSpan.Zero;
        p.Play();
    }

    private void ShowRing(Core.Alarms.Alarm alarm)
    {
        if (_alarms is not { } alarms) return;
        try
        {
            _ringWindow?.Close();
            _ringWindow = new Alarms.AlarmRingWindow(alarm, alarms.Snooze, alarms.Stop);
            _ringWindow.Show();
        }
        catch (Exception e) { Log.Error("alarm card failed", e); }
    }

    // Win+E and folder links: NotWin Files, or Windows' Explorer when it is off or missing.
    private void UseFiles(bool on)
    {
        Launcher.FilesLink.Use(on);
        if (_winKeys is not null) _winKeys.FilesKey = on && Launcher.FilesLink.Installed;
    }

    // Settings window (spec §6.7): the dock controller is the one settings writer.
    private void ShowSettings()
    {
        var dock = _controller;
        if (dock is null) { Log.Info("settings: no dock controller, nothing to edit"); return; }
        Settings.SettingsWindow.ShowOrActivate(() => dock.Settings, dock.SetStartWithWindows, dock.SetKeepVisible, _weather,
            place =>
            {
                dock.UpdateSettings(s => s with { Weather = place });
                _weather?.Start(place);
            },
            () => Shutdown(),
            new Settings.SettingsWindow.WidgetOptions(
                scale => { if (_widgets is null) dock.UpdateSettings(s => s with { WidgetScale = scale }); else _widgets.SetScale(scale); },
                () => _widgets?.BeginEdit(),
                () => !Widgets.WidgetTheme.Light,
                async dark =>
                {
                    // Settings › Theme: the same path as the Dark mode tile (Windows' theme + the Lucent wallpaper).
                    using var theme = new Widgets.DarkModeToggle(BuildDarkWallpaper());
                    await theme.SetAsync(dark);
                })
            {
                Accent = () => dock.Settings.Accent,
                SetAccent = id => { dock.UpdateSettings(s => s with { Accent = id }); UseAccent(); },
                Layouts = new(new LayoutShelf(DataDir), l => UseLayout(s => _widgets is { } w ? l.On(s, w.AreaFor(l.Scale).W, w.AreaFor(l.Scale).H) : s), () => UseLayout(SharedLayout.Back)),
            },
            new Settings.SettingsWindow.DockEffects(
                on => { dock.UpdateSettings(s => s with { WindowPreviews = on }); dock.PreviewsEnabled = on; },
                Launcher.FilesLink.Installed ? on => { dock.UpdateSettings(s => s with { FilesExplorer = on }); UseFiles(on); } : null, PartSwitches(dock)),
            _calendar,
            new Settings.SettingsWindow.SyncOptions(() => dock.Settings.SyncFolder, () => _syncStatus, SetSyncFolder),
            new Settings.SettingsWindow.WallpaperOptions(
                () => !string.IsNullOrEmpty(dock.Settings.CustomWallpaper), SetCustomWallpaper, ClearCustomWallpaper),
            _update is null ? null : new Settings.SettingsWindow.UpdateOptions(
                () => VersionNow.ToString(), () => CheckNow(_update), () => ShowUpdate()));
    }

    private static Version VersionNow => System.Reflection.Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

    private static async Task<string> CheckNow(Update.UpdateService update)
    {
        var r = await update.CheckAsync(manual: true);
        return r.Outcome switch
        {
            Update.UpdateService.CheckOutcome.UpToDate => "You're on the latest version.",
            // Only the phrasing with "is available" reveals the What's new… pill. Use it only when the
            // update is actually openable (a trusted installer asset exists, so Available is set); a
            // newer release with no asset is reported without arming a pill that would dead-end.
            Update.UpdateService.CheckOutcome.UpdateAvailable when update.Available is not null => $"NotWin {r.Latest} is available.",
            Update.UpdateService.CheckOutcome.UpdateAvailable => $"A newer version ({r.Latest}) is on GitHub.",
            _ => "Couldn't check for updates right now.",
        };
    }

    private bool ShowUpdate()
    {
        if (_update is not { Available: { } info } update) return false;
        Update.UpdateWindow.ShowOrActivate(info, (progress, onPhase, ct) => update.DownloadAndRunAsync(progress, onPhase, ct));
        return true;
    }

    // NotWin was opened from Start while it runs (user 2026-12-27).
    private void ShowOpened()
    {
        var uninstaller = Path.Combine(AppContext.BaseDirectory, "uninstall.exe");
        try
        {
            OpenWindow.ShowOrActivate($"{VersionNow.Major}.{VersionNow.Minor}.{VersionNow.Build}", new(
                async () =>
                {
                    if (_update is not { } update) return "Couldn't check for updates right now.";
                    var says = await CheckNow(update);
                    return ShowUpdate() ? null : says;
                },
                RestartShell, ShowSettings, File.Exists(uninstaller) ? () => Uninstall(uninstaller) : null));
        }
        catch (Exception e) { Log.Error("the NotWin window failed to open", e); }
    }

    // The question was asked in NotWin's own window, so the uninstaller only says when it is done. It ends this process.
    private static Task<bool> Uninstall(string exe) => Task.Run(() =>
    {
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true, Arguments = "--uninstall --asked" });
            Log.Info("uninstaller started");
            return true;
        }
        catch (Exception e) { Log.Error("the uninstaller did not start (or UAC was cancelled)", e); return false; }
    });

    // Plan 12 (renamed to NotWin): %AppData%\NothingShell is copied into %AppData%\NotWin when the new folder has no
    // data yet, and a leftover "NothingShell" start-with-Windows value is removed. Never fails start-up.
    private static void MigrateFromNothingShell()
    {
        try
        {
            var old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), NotWin.Startup.LegacyNames.DataFolder);
            if (DataMigration.Plan(Directory.Exists(old), DataMigration.HasData(DataDir)) == MigrationStep.Copy)
            {
                var (copied, failed) = DataMigration.Run(old, DataDir);
                Log.Info($"data migrated from the old folder (copied {copied}, failed {failed})");
            }
        }
        catch (Exception e) { Log.Error("data migration failed", e); }
        try { if (NotWin.Startup.StartupRegistration.RemoveLegacyRunValue()) Log.Info("removed the old start-with-Windows entry"); }
        catch (Exception e) { Log.Error("removing the old start-with-Windows entry failed", e); }
    }

    private static void ApplyStartWithWindows(ShellSettings settings, bool loadedOk)
    {
        if (!loadedOk) { Log.Info("start-with-windows: settings load failed, leaving the Run entry alone"); return; }
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe)) return;
        try
        {
            StartupRegistration.SetEnabled(settings.StartWithWindows, exe);
            Log.Info($"start-with-windows={settings.StartWithWindows}");
        }
        catch (Exception ex) { Log.Error("applying start-with-windows failed", ex); }
    }

    // A fresh copy of the shell takes over (through Explorer's launch path, so it gets uiAccess like a normal start)
    // once this one has exited. Simpler and safer than rebuilding the taskbar, appbar and watchdog in place.
    private void RestartShell()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe)) { Log.Error("restart: no process path", null); return; }
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Arguments = string.Join(' ', NotWin.Core.Shell.RestartArgs.For(Environment.ProcessId)),
            });
            Log.Info("restart: new shell started, this one exits");
        }
        catch (Exception ex)
        {
            Log.Error("restart failed; quit and start NotWin again", ex);
            return;
        }
        Dispatcher.BeginInvoke(() => Shutdown());
    }

    // The installed copy came up without uiAccess (user 2026-11-27: twice after a reboot, from the start-with-Windows
    // entry; the dock then cannot stay on top and NotWin looks closed). Relaunch through Explorer, the route a manual
    // start takes, after a short wait; give up after two tries and carry on as before. Nothing is touched yet.
    private bool RelaunchForUiAccess(bool uiAccess, string[] args)
    {
        var exe = Environment.ProcessPath;
        var installDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NotWin");
        var installed = !string.IsNullOrEmpty(exe) && StartupPolicy.ShouldWriteRunValue(exe, installDir);
        var attempt = NotWin.Core.Shell.UiAccessRetry.Attempt(args);
        if (!NotWin.Core.Shell.UiAccessRetry.ShouldRelaunch(uiAccess, installed, attempt))
        {
            if (!uiAccess && installed) Log.Info($"still without uiAccess after {attempt} relaunches: carrying on");
            return false;
        }
        var wait = NotWin.Core.Shell.UiAccessRetry.Delay(attempt);
        Log.Info($"started without uiAccess: relaunching through Explorer in {wait.TotalSeconds:F0} s (try {attempt + 1})");
        Thread.Sleep(wait);
        var next = string.Join(' ', NotWin.Core.Shell.UiAccessRetry.Next(Environment.ProcessId, attempt, NotWin.Core.Shell.OpenArgs.Wanted(args)));
        if (!UnelevatedShell.Open(exe!, next, Path.GetDirectoryName(exe), (m, ex) => Log.Error("uiAccess relaunch: " + m, ex)))
        {
            Log.Info("uiAccess relaunch failed: carrying on without it");
            return false;
        }
        _secondInstance = true; // nothing to tear down yet
        SingleInstance.Release();
        Shutdown(0);
        return true;
    }

    private static void WaitForExit(int pid)
    {
        try
        {
            using var old = System.Diagnostics.Process.GetProcessById(pid);
            if (!old.WaitForExit(TimeSpan.FromSeconds(20))) Log.Info($"restart: previous shell {pid} still running after 20 s");
        }
        catch (ArgumentException) { } // already gone
        catch (Exception ex) { Log.Error("restart: waiting for the previous shell failed", ex); }
    }

    private void RestoreShell()
    {
        try { _appBar?.Dispose(); }
        finally { _taskbar?.Dispose(); }
    }

    // The notch is hidden when the screen is covered: a fullscreen app or a maximized window in front (user 2026-12-03).
    private bool NotchCovered() => _fullscreen is { } fs && (fs.IsFullscreen || fs.IsMaximizedFront);

    // "Add a program from your PC…" (Plan 14, user 2026-11-27: a game on D: that the launcher couldn't see). Picks an
    // exe or shortcut, remembers it (so search and folders find it from now on), and returns it to drop into the folder.
    private static Core.Launcher.LaunchItem? BrowseForProgram(Launcher.AppIndex index)
    {
        var file = PickProgramFile();
        Log.Info($"add program: dialog {(file is null ? "cancelled" : "chose a file")}"); // never the path
        return file is null ? null : index.AddCustomApp(file);
    }

    // The file picker needs a visible, foreground owner: without one it opens behind NotWin's always-on-top windows and
    // the user sees nothing (user 2026-11-28: "no window opens"). A tiny transparent topmost window, centred on screen,
    // owns and fronts it.
    private static string? PickProgramFile()
    {
        var area = SystemParameters.WorkArea;
        var owner = new Window
        {
            Width = 1, Height = 1, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent,
            Topmost = true, ShowActivated = true,
            Left = area.Left + area.Width / 2, Top = area.Top + area.Height / 2,
        };
        try
        {
            owner.Show();
            ForegroundNative.Activate(new System.Windows.Interop.WindowInteropHelper(owner).Handle);
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Add a program",
                Filter = "Programs (*.exe;*.lnk)|*.exe;*.lnk|All files (*.*)|*.*",
                CheckFileExists = true,
            };
            return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
        }
        catch (Exception e) { Log.Error("add program: the file picker failed", e); return null; }
        finally { try { owner.Close(); } catch (Exception) { } }
    }

    // A transparent topmost owner so a native picker fronts above NotWin's always-on-top windows (same reason as
    // PickProgramFile). Used by the Files folder's "Add file…" / "Add folder…".
    private static string? PickWithOwner(Func<Window, string?> show)
    {
        var area = SystemParameters.WorkArea;
        var owner = new Window
        {
            Width = 1, Height = 1, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent,
            Topmost = true, ShowActivated = true,
            Left = area.Left + area.Width / 2, Top = area.Top + area.Height / 2,
        };
        try { owner.Show(); owner.Activate(); return show(owner); }
        catch (Exception e) { Log.Error("files: picker failed", e); return null; }
        finally { try { owner.Close(); } catch (Exception) { } }
    }

    private static string? PickFile() => PickWithOwner(owner =>
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Add a file", CheckFileExists = true };
        var chosen = dialog.ShowDialog(owner) == true ? dialog.FileName : null;
        Log.Info($"files: file picker {(chosen is null ? "cancelled" : "chose a file")}"); // never the path
        return chosen;
    });

    private static string? PickFolder() => PickWithOwner(owner =>
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Add a folder" };
        var chosen = dialog.ShowDialog(owner) == true ? dialog.FolderName : null;
        Log.Info($"files: folder picker {(chosen is null ? "cancelled" : "chose a folder")}"); // never the path
        return chosen;
    });

    private (ShellSettings Settings, bool LoadedOk) StartDock()
    {
        var settingsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NotWin");
        var store = new SettingsStore(settingsDir);
        var loaded = store.Load();
        // A corrupt file is renamed to .bad and counts as a successful load, so defaults (StartWithWindows=true) apply.
        var loadedOk = store.LastLoadSucceeded;
        var settings = PinnedAppsImporter.ApplyFirstRun(loaded, store);

        var vm = new DockViewModel();
        _tray = vm.Tray;
        _tray.Start();
        _dock = new DockWindow(vm);
        _dock.Initialize();
        _dock.Closing += (_, _) => _appBar?.Dispose(); // every close path (WM_CLOSE, Shutdown) gives the strip back first
        _dock.Closed += (_, _) => Shutdown(); // WM_CLOSE to the (usually hidden) dock window quits the shell

        var dock = _dock;
        _reveal = new DockReveal(vm, () => dock.Placement);
        _dock.HoverChanged += _reveal.SetHoverDock;
        _dock.PlacementChanged += _reveal.Refresh;

        _controller = new DockController(_dock, vm, _reveal, store, settings, _appBar!, Shutdown, id => _index?.FindApp(id)?.Name);
        // Plan 7: dock window previews (switchable in Settings). Minimizing uses Windows' own animation (user, 2026-11-21).
        _controller.PreviewsEnabled = _controller.Settings.WindowPreviews;
        _controller.Start();

        _fullscreen = new FullscreenMonitor();
        _reveal.SetFullscreen(_fullscreen.IsFullscreen);
        // A maximized app in front lets a kept-visible dock slide down (user, 2026-11-21).
        _reveal.SetMaximizedFront(_fullscreen.IsMaximizedFront);
        _fullscreen.MaximizedChanged += maximized => _reveal?.SetMaximizedFront(maximized);

        var selfTest = false;
#if DEBUG
        var mode = DockSelfTest.Mode;
        selfTest = mode is not null;
        if (selfTest) DockSelfTest.Run(_dock, _reveal, vm, hold: mode == "hold");
#endif
        if (!selfTest)
        {
            _mouse = new MouseEdgeHook(_hooks!, startPaused: _fullscreen.IsFullscreen);
            _mouse.Moved += _reveal.OnCursorMoved;
        }

        _fullscreen.Changed += fullscreen =>
        {
            Log.Info($"fullscreen={fullscreen}");
            if (_mouse is not null) _mouse.Paused = fullscreen; // no hook cost while a game/video is in front
            if (fullscreen) _controller?.ClosePopups();          // a menu left open would sit over the game/video
            _reveal?.SetFullscreen(fullscreen, fullscreen ? null : DockWindowNative.GetCursorPos());
        };

        Log.Info($"dock ready keepVisible={settings.KeepDockVisible} fullscreen={_fullscreen.IsFullscreen} selfTest={selfTest}");
        return (settings, loadedOk);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_secondInstance) { base.OnExit(e); return; }
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnWallpaperPreference;
        try
        {
            _appBar?.Dispose();
            _winKeys?.Dispose();
            StopParts();
            _launcher?.Dispose();
            _media?.Dispose();
            _notifications?.Dispose();
            _panel?.Dispose();
            _updateStartupCheck.Stop();
            _updateHttp.Dispose();
            _notch?.Dispose();
            _timer?.Dispose();
            _clips?.Dispose();
            _awake.Dispose(); // keep awake never outlives the shell
            _weather?.Dispose();
            _calendar?.Dispose();
            _alarmTick.Stop();
            _alarmBeep.Stop();
            _syncTimer.Stop();
            _syncWatch?.Dispose();
            try { _alarmSound?.Stop(); } catch { /* exiting */ }
            _widgets?.Dispose();
            _screenTime?.Dispose(); // saves today's minutes
            _appUse?.Dispose();
            _controller?.Dispose();
            _tray?.Dispose();
            _mouse?.Dispose();
            _fullscreen?.Dispose();
            _reveal?.Dispose();
            _hooks?.Dispose();
        }
        catch (Exception ex) { Log.Error("dock shutdown failed", ex); }
        _taskbar?.Dispose();
        _session?.Dispose();
        Log.Info("exit");
        SingleInstance.Release();
        base.OnExit(e);
    }
}
