using System.Windows.Threading;
using NotWin.Core.Launcher;
using NotWin.Native;

namespace NotWin.Launcher;

/// <summary>Which face of the launcher is shown: Start (top, apps/pins) or Search (rises from the bottom).</summary>
public enum LauncherSurface { Start, Search }

/// <summary>
/// Opens, closes and toggles the launcher (Win key, dock start/search buttons), launches the chosen item and
/// runs the power actions. The window is created on first use and only hidden afterwards; a one-shot timer
/// trims memory once the launcher has stayed closed for a while.
/// </summary>
public sealed class LauncherController : IDisposable
{
    private static readonly TimeSpan IndexMaxAge = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan TrimAfter = TimeSpan.FromMinutes(5);

    private readonly AppIndex _index;
    private readonly FileSearchService _files;
    private readonly DispatcherTimer _trim;
    private LauncherViewModel? _vm;
    private LauncherWindow? _window;
    private bool _windowClosed;
    private bool _disposed;
    private DateTime _hiddenAt; // when the launcher last hid, so a start-button click that dismissed it doesn't reopen it
    private LauncherSurface _openSurface = LauncherSurface.Start; // which surface is currently shown
    private LauncherSurface _hiddenSurface = LauncherSurface.Start; // the surface of the just-dismissed launcher

    // Clicking the dock start button while the launcher is open deactivates it (Dismissed -> Close) before the click's
    // MouseUp reaches Toggle; without this, Toggle would see it already closed and open it straight back. Treat a toggle
    // within this window of a hide as "it was open, leave it closed".
    private static readonly TimeSpan JustHidden = TimeSpan.FromMilliseconds(250);

    /// <summary>Raised after a launch with the item's display name (Plan 3's notch shows "Opening ‹name›…").</summary>
    public event Action<string>? Launched;

    /// <summary>The launcher was shown (true) or hidden (false), by any path (Win, Esc, a launch, losing focus).</summary>
    public event Action<bool>? VisibleChanged;

    /// <summary>Which of the two is open now; null: none.</summary>
    public event Action<LauncherSurface?>? SurfaceChanged;

    /// <summary>Pins an app to the taskbar/dock — (appId, display name, launch target). Wired by the app to the dock;
    /// null until then.</summary>
    public Action<string, string, string>? PinToTaskbar { get; set; }

    /// <summary>Unpins an app from the taskbar/dock by its id. Wired by the app to the dock.</summary>
    public Action<string>? UnpinFromTaskbar { get; set; }

    /// <summary>True when an app id is pinned to the taskbar/dock. Wired by the app to the dock; null reads as not pinned.</summary>
    public Func<string, bool>? IsPinnedToTaskbar { get; set; }

    /// <summary>The weather for Start's corner (null: none yet) and whether Start lists recent files. Wired by the app.</summary>
    public Func<StartWeather?>? Weather { get; set; }
    public Func<bool>? ShowRecent { get; set; }

    /// <summary>A short line for Start: the next alarm, a low battery. Null: nothing to say.</summary>
    public Func<string?>? Note { get; set; }

    /// <summary>An app's open windows (by its id): how many, the next one to the front, close them all. Wired by the app to the dock.</summary>
    public Func<string, int>? WindowsOf { get; set; }
    public Action<string>? SwitchTo { get; set; }
    public Action<string>? CloseWindows { get; set; }

    /// <summary>Does one of <see cref="Commands"/>, once the launcher is gone; and whether this PC has it.</summary>
    public Action<string>? RunCommand { get; set; }
    public Func<string, bool>? HasCommand { get; set; }

    /// <summary>Whether NotWin's part of this name stands for Windows' app, and how it is opened. Wired by the app.</summary>
    public Func<string, bool>? OwnOn { get; set; }
    public Func<string, bool>? OpenOwn { get; set; }

    private IReadOnlyList<LaunchItem> Own(IReadOnlyList<LaunchItem> items) => OwnOn is { } on ? OwnApps.Swap(items, _index.Apps, on) : items;

    // A pin of Windows' app keeps its place and opens NotWin's.
    private bool Launch(LaunchItem item) =>
        _index.Launch(item, OwnApps.PartFor(item.Id) is { } part && OwnOn?.Invoke(part) == true && OpenOwn is { } open ? () => open(part) : null);

    public LauncherController(AppIndex index, FileSearchService files)
    {
        _index = index;
        _files = files;
        _trim = new DispatcherTimer { Interval = TrimAfter };
        _trim.Tick += (_, _) =>
        {
            _trim.Stop();
            GC.Collect(1, GCCollectionMode.Optimized, blocking: false);
        };
    }

    public bool IsOpen => _window?.IsVisible == true && !_window.Hiding; // fading out counts as closed

    // Parameterless Toggle/Open keep opening Start (used by code paths that don't care about the surface).
    public void Toggle() => Toggle(LauncherSurface.Start);
    public void Open() => Open(LauncherSurface.Start);

    public void Toggle(LauncherSurface surface)
    {
        if (IsOpen)
        {
            if (surface == _openSurface) { Close(); return; } // same dock button -> close
            _openSurface = surface;
            _window!.SetSurface(surface); // the other dock button -> switch surface in place
            SurfaceChanged?.Invoke(surface);
            return;
        }
        // The dock button that dismissed it (focus-loss Close) fires its click a beat later; swallow only a repeat of the
        // SAME surface, so clicking the OTHER dock button right after still switches/opens.
        if (DateTime.UtcNow - _hiddenAt < JustHidden && surface == _hiddenSurface) return;
        Open(surface);
    }

    public void Open(LauncherSurface surface)
    {
        if (_disposed || IsOpen) return;
        try
        {
            _trim.Stop();
            _openSurface = surface;
            _ = _index.RefreshIfStaleAsync(IndexMaxAge);
            EnsureWindow().ShowAndFocus(surface);
            SurfaceChanged?.Invoke(surface);
        }
        catch (Exception e)
        {
            Log.Error("opening the launcher failed", e);
            try { _window?.HideNow(); } catch { }
        }
    }

    public void Close()
    {
        if (_window is null || !IsOpen) return;
        _window.HideNow();
        SurfaceChanged?.Invoke(null);
        _hiddenAt = DateTime.UtcNow;
        _hiddenSurface = _openSurface;
        _trim.Stop();
        _trim.Start();
    }

    private LauncherWindow EnsureWindow()
    {
        // Belt and braces for I2: if the window was ever destroyed anyway, build a new one instead of failing forever.
        if (_window is not null && !_windowClosed) return _window;
        _windowClosed = false;
        _vm = new LauncherViewModel(new LauncherSources(
            Searchable: () => [.. Own(_index.All), .. Commands.All.Where(c => RunCommand is not null && (HasCommand?.Invoke(c.Target) ?? true))],
            MostUsed: () => Own(_index.MostUsed()),
            AllApps: () => Own(_index.Apps),
            Usage: _index.Usage,
            FileSearch: _files.SearchAsync,
            Pinned: () => _index.Pinned,
            IsPinned: _index.IsPinned,
            IsPinnedToTaskbar: id => IsPinnedToTaskbar?.Invoke(id) ?? false,
            Recent: () => ShowRecent?.Invoke() == false ? Task.FromResult<IReadOnlyList<LaunchItem>>([]) : _files.RecentAsync(4),
            Windows: id => WindowsOf?.Invoke(id) ?? 0), TimeSpan.FromMilliseconds(150));
        _vm.LaunchRequested += OnLaunchRequested;
        _window = new LauncherWindow(_vm) { Weather = () => Weather?.Invoke(), Note = () => Note?.Invoke() };
        _window.SwitchRequested += i => { Close(); SwitchTo?.Invoke(i.Id); };
        _window.CloseWindowsRequested += i => { Close(); CloseWindows?.Invoke(i.Id); };
        _window.Closed += (_, _) => _windowClosed = true;
        _window.IsVisibleChanged += (_, e) => VisibleChanged?.Invoke((bool)e.NewValue);
        _window.Dismissed += Close;
        _window.PowerRequested += OnPower;
        _window.CalculatorRequested += sum => { Close(); PartLink.Open("Calculator", sum); };
        _window.RunAsAdminRequested += OnRunAsAdmin;
        _window.RevealRequested += OnReveal;
        _window.PinRequested += OnPin;
        _window.UnpinRequested += OnUnpin;
        _window.TaskbarPinRequested += OnTaskbarPin;
        _window.TaskbarUnpinRequested += OnTaskbarUnpin;
        _window.StartReorderRequested += OnStartReorder;
        _window.UninstallRequested += OnUninstall;
        return _window;
    }

    /// <summary>Copies an answer (the app wires the notch's word about it).</summary>
    public Action<string>? CopyAnswer { get; set; }

    private void OnLaunchRequested(LaunchItem item)
    {
        Close();
        if (item.Kind == LaunchKind.Answer) { CopyAnswer?.Invoke(item.Target); return; }
        if (item.Kind == LaunchKind.Address) { ShellLinkNative.Open(item.Target); return; } // not remembered
        if (item.Kind == LaunchKind.Command)
        {
            if (item.Target is "sleep" or "restart" or "shutdown") { OnPower(item.Target); return; }
            try { RunCommand?.Invoke(item.Target); Log.Info($"command {item.Target}"); }
            catch (Exception e) { Log.Error($"command {item.Target} failed", e); }
            return;
        }
        if (Launch(item))
        {
            try { Launched?.Invoke(item.Name); }
            catch (Exception e) { Log.Error("Launched handler failed", e); }
        }
    }

    private void OnRunAsAdmin(LaunchItem item)
    {
        Close();
        if (_index.LaunchElevated(item))
        {
            try { Launched?.Invoke(item.Name); }
            catch (Exception e) { Log.Error("Launched handler failed", e); }
        }
    }

    // Pin/Unpin keep the launcher open so the user can keep organising; the Start grid refreshes in place.
    private void OnPin(LaunchItem item) { _index.Pin(item.Id); _vm?.RefreshPinned(); }

    private void OnUnpin(LaunchItem item) { _index.Unpin(item.Id); _vm?.RefreshPinned(); }

    // Taskbar pin/unpin go to the dock (a separate pin list from Start). The dock rebuilds itself; the launcher stays
    // open, and the menu's label refreshes from the dock's live state the next time it is opened.
    private void OnTaskbarPin(LaunchItem item) => PinToTaskbar?.Invoke(item.Id, item.Name, item.Target);

    private void OnTaskbarUnpin(LaunchItem item) => UnpinFromTaskbar?.Invoke(item.Id);

    // Drag-rearrange a Start pin: reorder the index's pin list and refresh the grid in place (the launcher stays open).
    private void OnStartReorder(LaunchItem item, int targetIndex) { _index.MovePin(item.Id, targetIndex); _vm?.RefreshPinned(); }

    // "Open file location": open the app/file's containing folder through Explorer (unelevated, like every other launch).
    private void OnReveal(LaunchItem item)
    {
        Close();
        // The menu only offers this for a rooted, existing file, so select it in Explorer (the real "Open file
        // location"); if selection fails, fall back to just opening the containing folder.
        try
        {
            if (System.IO.Path.IsPathRooted(item.Target) && System.IO.File.Exists(item.Target))
            {
                if (ShellLinkNative.Reveal(item.Target)) return;
                var dir = System.IO.Path.GetDirectoryName(item.Target);
                if (!string.IsNullOrEmpty(dir) && System.IO.Directory.Exists(dir)) ShellLinkNative.Open(dir);
            }
        }
        catch (Exception e) { Log.Error("open file location failed", e); } // never the path (privacy)
    }

    // "Uninstall": there is no per-app uninstall we can run safely, so open Windows' Apps settings (the real Start does the same).
    private void OnUninstall(LaunchItem item)
    {
        Close();
        ShellLinkNative.Open("ms-settings:appsfeatures");
    }

    private void OnPower(string what)
    {
        Close();
        var ok = what switch
        {
            "sleep" => PowerNative.Sleep(),
            "restart" => PowerNative.Restart(),
            "shutdown" => PowerNative.ShutDown(),
            _ => false,
        };
        Log.Info($"power {what} ok={ok}");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _trim.Stop();
        try { _window?.CloseForGood(); } catch { }
    }
}
