using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NotWin.Core;
using NotWin.Core.Dock;
using NotWin.Core.Notch;
using NotWin.Core.Panel;
using NotWin.Launcher;
using NotWin.Native;
using NotWin.Panel;
using NotWin.Theme;

namespace NotWin.Dock;

/// <summary>What Windows' taskbar does and the dock did not (2026-12-23), without another look: new windows, each app's
/// volume, a file held over an icon, Win+1 to 9, recent files, unread numbers and windows that ask for attention.</summary>
public sealed partial class DockController
{
    private const int MostRecent = 6, WheelStep = 4;
    private static readonly TimeSpan MenuWait = TimeSpan.FromMilliseconds(250); // the menu never waits longer for what goes in it
    private readonly DockSound _sound = new(new SoundHands());
    private readonly UnreadCounts _unread = new(DateTimeOffset.Now);
    private readonly AttentionList _attention = new();
    private readonly DragDwell _drag = new();
    private readonly DispatcherTimer _dragTimer = new(DispatcherPriority.Input);
    private IReadOnlyList<NotificationItem> _notes = [];
    private int _menu; // the newest menu asked for: a slower, older one is dropped
    private PointI _dragAt;

    /// <summary>Shows a volume the wheel changed (the notch).</summary>
    public Action<LevelCard>? ShowLevel { get; set; }

    private void StartExtras()
    {
        _dock.ItemNewWindow += (vm, admin) => Guard("new window", () => NewWindow(vm.Item, admin));
        _dock.ItemWheel += (vm, steps) => _ = WheelAsync(vm.Item, steps);
        _dock.BarContext += at => Guard("bar menu", () => ShowBarMenu(at));
        _dock.WindowFlashed += w =>
        {
            if (_attention.Ask(w, _tracker.Current)) PaintMarks();
        };
        _dragTimer.Tick += (_, _) => { _dragTimer.Stop(); PumpDrag(); };
    }

    private static void Guard(string what, Action act)
    {
        try { act(); }
        catch (Exception e) { Log.Error($"dock {what} failed", e); }
    }

    // ---- red numbers and windows that ask for attention

    /// <summary>The notifications there are now.</summary>
    public void SetNotifications(IReadOnlyList<NotificationItem> all)
    {
        _notes = all;
        PaintMarks();
    }

    /// <summary>After the list of apps, the window in front, the notifications or the switch changed.</summary>
    internal void PaintMarks()
    {
        _attention.Keep(_tracker.Current);
        var now = DateTimeOffset.Now;
        foreach (var vm in _vm.Items)
        {
            var unread = _unread.Count(_notes, vm.Item, now); // counted also while the numbers are off: what was seen stays seen
            vm.Badge = _settings.DockUnread ? DockRules.Badge(unread) : null;
            vm.Attention = _attention.Wants(vm.Item);
        }
    }

    // ---- another window, Win+1 to 9

    private void NewWindow(DockItem item, bool admin)
    {
        ClosePreview();
        ClosePopup();
        if (admin && ProgramOf(item) is { } exe) RunElevated(exe);
        else Launch(item);
    }

    // Waits for the user's answer to Windows' question: never on the UI thread.
    private static void RunElevated(string exe) => OnSta(() => ShellLinkNative.OpenElevated(exe));

    /// <summary>Win+<paramref name="number"/>: starts the app in that place, or brings its next window forward (one window that is in front goes away, as with a click).</summary>
    public void OpenNumber(int number, bool newWindow)
    {
        if (number < 1 || number > _vm.Items.Count) return;
        ClosePreview();
        ClosePopup();
        var item = _vm.Items[number - 1].Item;
        if (newWindow || !item.Running) Launch(item);
        else if (item.Windows.Count == 1 && item.Focused) WindowListNative.Minimize(item.Windows[0].Handle);
        else if (DockRules.Next(item.Windows) is { } next) Activate(next);
    }

    // ---- for Search and Start

    private DockItem? OpenItem(string appId) => _vm.Items.Select(v => v.Item).FirstOrDefault(i => i.Running && DockItemsBuilder.SameApp(i.AppId, appId));

    /// <summary>How many windows this app has open.</summary>
    public int WindowsOf(string appId) => OpenItem(appId)?.Windows.Count ?? 0;

    /// <summary>Brings the app's next window to the front.</summary>
    public void SwitchTo(string appId)
    {
        if (OpenItem(appId) is { } item && DockRules.Next(item.Windows) is { } next) Activate(next);
    }

    /// <summary>Asks every window of the app to close, as its own X does (it may ask about unsaved work).</summary>
    public void CloseWindows(string appId)
    {
        foreach (var w in OpenItem(appId)?.Windows ?? []) WindowListNative.RequestClose(w.Handle);
    }

    // ---- the app's own volume

    private static IReadOnlyCollection<string> ExesOf(DockItem item) =>
        item.Windows.Select(w => w.ExePath).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private async Task WheelAsync(DockItem item, int steps)
    {
        try
        {
            if (!item.Running) return;
            if (await _sound.StepAsync(ExesOf(item), steps * WheelStep) is { } now)
                ShowLevel?.Invoke(new(LevelKind.Volume, now, now == 0, item.DisplayName));
        }
        catch (Exception e) { Log.Error("dock volume failed", e); }
    }

    // ---- a file held over an icon

    /// <summary>The pointer moved (from the mouse hook: while a file is dragged, no window of ours hears of it).</summary>
    public void OnCursorMoved(PointI p)
    {
        _dragAt = p;
        PumpDrag();
    }

    private void PumpDrag()
    {
        try
        {
            var over = _vm.IsVisible && In(_dock.Placement.Pill, _dragAt) && DragNative.Dragging() ? AppAt(_dragAt) : null;
            if (over is null && _drag.NextCheckAt is null) return;
            if (_drag.Update(over?.AppId, _previewClock.Elapsed) && over is { Running: true } && DockRules.Next(over.Item.Windows) is { IsForeground: false } w) Activate(w);
            _dragTimer.Stop();
            if (_drag.NextCheckAt is not { } at) return;
            var wait = at - _previewClock.Elapsed;
            _dragTimer.Interval = (wait > TimeSpan.Zero ? wait : TimeSpan.Zero) + TimeSpan.FromMilliseconds(5);
            _dragTimer.Start();
        }
        catch (Exception e) { Log.Error("dock drag failed", e); }
    }

    private DockItemViewModel? AppAt(PointI p) => _vm.Items.FirstOrDefault(v => _dock.IconRect(v.AppId) is { } r && In(r, p));

    private static bool In(RectI r, PointI p) => p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;

    // ---- the menus

    private async void ShowItemMenu(DockItemViewModel vm, FrameworkElement el)
    {
        try
        {
            ClosePreview();
            ClosePopup();
            var item = vm.Item;
            var mine = ++_menu;
            _reveal.SetPanelOpen("menu", true); // the dock stays while the menu is made
            try
            {
                var recent = OnSta(() => RecentNative.Read(RecentIdsOf(item), MostRecent));
                var sound = item.Running ? _sound.ReadAsync(ExesOf(item)) : Task.FromResult<int?>(null);
                await Task.WhenAny(Task.WhenAll(recent, sound), Task.Delay(MenuWait));
                if (mine != _menu || !el.IsVisible) return;
                ShowPopup(el, ItemRows(item, recent.IsCompletedSuccessfully ? recent.Result : [], sound.IsCompletedSuccessfully ? sound.Result : null));
            }
            finally { if (mine == _menu) _reveal.SetPanelOpen("menu", false); }
        }
        catch (Exception e) { Log.Error("dock menu failed", e); }
    }

    internal List<PopupRow> ItemRows(DockItem item, IReadOnlyList<RecentItem> recent, int? volume)
    {
        var rows = new List<PopupRow>();
        void Add(string text, Action act, bool line = false) => rows.Add(new(text, act, Line: line && rows.Count > 0));
        if (recent.Count > 0)
        {
            rows.Add(new("", () => { }, Part: PanelParts.Mono("Recent", 10.5, "Dock.Dim")));
            foreach (var r in recent) Add(r.Name, () => OpenRecent(item, r));
        }
        if (volume is { } v) rows.Add(new("", () => { }, Line: rows.Count > 0, Part: VolumeRow(item, v)));
        if (item.LaunchPath is { Length: > 0 }) Add(item.Running ? "New window" : "Open", () => Launch(item), line: true);
        if (ProgramOf(item) is { } exe) Add("Run as administrator", () => RunElevated(exe));
        if (item.Pinned) Add("Unpin from dock", () => Unpin(item));
        else if (CanPin(item)) Add("Pin to dock", () => Pin(item));
        if (item.Running)
            Add(item.Windows.Count > 1 ? "Close all windows" : "Close window", () =>
            {
                foreach (var w in item.Windows) WindowListNative.RequestClose(w.Handle);
            }, line: true);
        return rows;
    }

    private FrameworkElement VolumeRow(DockItem item, int percent)
    {
        var slider = new PanelSlider { Width = 150 };
        System.Windows.Automation.AutomationProperties.SetName(slider, "Volume of this app");
        slider.SetValueSilently(percent);
        var says = PanelParts.Mono(Look.Count(percent), 11, "Dock.Text");
        says.TextAlignment = TextAlignment.Right;
        var exes = ExesOf(item);
        slider.ValueChanged += v =>
        {
            says.Text = Look.Count(v);
            _ = _sound.SetAsync(exes, v);
        };
        return Look.Columns("16 10 150 10 26", PanelParts.Icon("vol", 15, "Dock.Text"), new Border(), slider, new Border(), says);
    }

    private void ShowBarMenu(Point at)
    {
        ClosePreview();
        ClosePopup();
        var keep = _settings.KeepDockVisible;
        ShowPopupAt(at.X,
        [
            new("Task Manager", () => { if (!PartLink.Installed("Tasks") || !PartLink.Open("Tasks")) ShellLinkNative.Open(Path.Combine(Environment.SystemDirectory, "Taskmgr.exe")); }),
            new("Task view", () => TrayInputNative.SendTaskView()),
            new("Show desktop", () => TrayInputNative.SendShowDesktop()),
            new("Keep taskbar visible", () => SetKeepVisible(!keep), keep, Line: true),
            new("Settings…", () => SettingsRequested?.Invoke()),
        ]);
    }

    // ---- the tray's icons

    /// <summary>Other programs' tray icons; null or not running: the arrow opens Windows' own list.</summary>
    public TrayIconService? TrayIcons { get; set; }
    private bool _trayOpen;

    private void ToggleTray()
    {
        var wasOpen = _trayOpen;
        ClosePreview();
        ClosePopup();
        if (wasOpen) return; // the arrow closes it again
        if (TrayIcons is not { Running: true } tray || tray.Icons() is not { Count: > 0 } icons) { OverflowOpener.Open(); return; }
        var menu = new TrayMenu(() => { ClosePopup(); OverflowOpener.Open(); });
        menu.Show(icons);
        menu.Pressed += (icon, press, at) => TrayHostNative.Send(icon, press, (int)at.X, (int)at.Y);
        menu.CloseAsked += ClosePopup;
        void Again()
        {
            if (tray.Icons() is { Count: > 0 } now) menu.Show(now);
            else ClosePopup();
        }
        tray.Changed += Again;
        var popup = ShowPopupAt(_dock.ArrowCentre, [new("", () => { }, Part: menu)]);
        _trayOpen = true;
        _dock.TurnArrow(true);
        popup.Dismissed += () =>
        {
            tray.Changed -= Again;
            menu.Done();
            _trayOpen = false;
            _dock.TurnArrow(false);
        };
    }

    // ---- recent files

    private static readonly (string Path, string Id)[] KnownFolders =
    [
        (Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "{6D809377-6AF0-444B-8957-A3773F02200E}"),
        (Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}"),
        (Environment.GetFolderPath(Environment.SpecialFolder.System), "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}"),
        (Environment.GetFolderPath(Environment.SpecialFolder.Windows), "{F38BF404-1D43-42F2-9305-67DE0B28FC23}"),
    ];

    private static bool IsOurFiles(string? exe) => string.Equals(Path.GetFileName(exe), "NotWin.Files.exe", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<string> RecentIdsOf(DockItem item)
    {
        var exe = ExeOf(item);
        if (IsOurFiles(exe)) return ["Microsoft.Windows.Explorer"]; // folders are remembered under Windows' Explorer
        return [.. item.Windows.Select(w => w.AppId).Append(item.AppId).Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(id => DockRules.RecentIds(id, null, KnownFolders)), .. DockRules.RecentIds("", exe, KnownFolders)];
    }

    private static void OpenRecent(DockItem item, RecentItem r)
    {
        // With the app the menu belongs to; a Store app cannot be given a file this way, so Windows' choice for it opens it.
        if (ProgramOf(item) is { } exe && !IsOurFiles(exe))
        {
            ForegroundNative.AllowAnyForeground();
            if (UnelevatedShell.Open(exe, PartLink.Quoted(r.Target), Path.GetDirectoryName(exe), (m, e) => Log.Error($"recent: {m}", e))) return;
        }
        if (!ShellLinkNative.Open(r.Target)) Log.Info($"recent item failed error={ShellLinkNative.LastError}");
    }

    private static string? ExeOf(DockItem item)
    {
        if (item.Windows.Count > 0 && item.Windows[0].ExePath.Length > 0) return item.Windows[0].ExePath;
        var path = item.LaunchPath;
        if (path is { Length: > 0 } && path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) path = ShellLinkNative.Read(path)?.Target;
        return path is { Length: > 0 } && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Path.IsPathRooted(path) ? path : null;
    }

    /// <summary>The app's own .exe, when it is an ordinary desktop program that can be started by it.</summary>
    private static string? ProgramOf(DockItem item) =>
        ExeOf(item) is { } exe && PackagedApps.FromExePath(exe) is null && !item.AppId.Contains('!')
        && !exe.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) && File.Exists(exe) ? exe : null;

    private static Task<T> OnSta<T>(Func<T> act)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var t = new Thread(() =>
        {
            try { done.SetResult(act()); }
            catch (Exception e) { Log.Error("dock background work failed", e); done.SetException(e); }
        }) { IsBackground = true, Name = "dock" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        _ = done.Task.ContinueWith(x => _ = x.Exception, TaskContinuationOptions.OnlyOnFaulted); // the log has it
        return done.Task;
    }
}
