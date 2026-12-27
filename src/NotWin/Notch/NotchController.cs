using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core;
using NotWin.Core.Notch;
using NotWin.Dock;
using NotWin.Notch.Dashboard;
using NotWin.Shell;

namespace NotWin.Notch;

/// <summary>
/// Drives the notch: feeds the state machine (launcher opening, media, notifications, full screen) and shows what it
/// says. No polling: one timer is armed only for the end of a transient, and the clock follows the tray's minute tick.
/// Plan 4: the global mouse feed drives <see cref="NotchHover"/>, which opens the dashboard; a second timer is armed
/// only for the hover's next deadline (open dwell / close delay).
/// </summary>
public sealed class NotchController : IDisposable, IDashboardHost
{
    private readonly NotchStateMachine _machine = new();
    private readonly NotchWindow _window = new();
    private readonly TrayStatusService _tray;
    private readonly DispatcherTimer _transient;
    private NotchState _last = (NotchState)(-1);
    private bool? _plugged; // null until the first reading: the start-up value is not a plug event
    private readonly NotchHover _hover = new();
    private readonly NotchReveal _reveal = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _hoverTimer;
    private readonly DispatcherTimer _revealTimer;
    private bool _autoHide;        // the "hide notch" setting
    private PointI _lastMouse;     // last cursor position from the global feed (for the still-held reveal dwell)
    private bool _haveMouse;
    private readonly DashboardView _dash;
    private readonly MouseEdgeHook? _mouse;
    private readonly Func<ShellSettings>? _getSettings;
    private readonly Action<Func<ShellSettings, ShellSettings>>? _updateSettings;
    private DashboardLayout? _localLayout; // used only when there is no settings owner (dock failed to start)
    private int _page;
    private bool _editing;

    /// <param name="mouse">The global mouse feed (null: the dashboard never opens).</param>
    /// <param name="getSettings">Current settings (layout), from the one settings writer (DockController).</param>
    /// <param name="updateSettings">Applies and saves a settings change.</param>
    public NotchController(TrayStatusService tray, MouseEdgeHook? mouse = null, Func<ShellSettings>? getSettings = null,
        Action<Func<ShellSettings, ShellSettings>>? updateSettings = null)
    {
        _tray = tray;
        _mouse = mouse;
        _getSettings = getSettings;
        _updateSettings = updateSettings;
        _transient = new DispatcherTimer();
        _transient.Tick += (_, _) => { _transient.Stop(); Render(); };
        _hoverTimer = new DispatcherTimer(DispatcherPriority.Input);
        _hoverTimer.Tick += (_, _) => { _hoverTimer.Stop(); PumpHover(); };
        _revealTimer = new DispatcherTimer(DispatcherPriority.Input);
        _revealTimer.Tick += (_, _) => { _revealTimer.Stop(); PumpReveal(); };
        _dash = new DashboardView(k => TileFactory?.Invoke(k) ?? new PlaceholderTile(k));
        _dash.PageRequested += p => { _page = p; ShowDashboard(); };
        _dash.EditToggled += ToggleEdit;
        _dash.HideToggled += ToggleAutoHide;
        _dash.SizeChipClicked += i => UpdateLayout(l => l.CycleSize(_page, i));
        _dash.RemoveClicked += i => UpdateLayout(l => l.Remove(_page, i));
        _dash.AddClicked += () => UpdateLayout(l => l.AddBack(_page));
        _dash.OverlayChanged += () => _window.SetOpenContent(_dash.Root, _dash.Height);
        _dash.SettingsClicked += () => SettingsRequested?.Invoke();
        _window.EscPressed += Close;
        _window.TypingEnded += () => Hold("text", false);
        _window.FilesDropped += OnFilesDropped;
        _window.HorizontalScroll += OnHorizontalScroll;
        _dash.SwapRequested += (a, b) => UpdateLayout(l => l.Swap(_page, a, b));
        _dash.MoveToSpaceRequested += i => UpdateLayout(l => l.MoveToSpace(_page, i));
        _dash.MoveToPageRequested += (i, page) =>
        {
            var before = Layout;
            UpdateLayout(l => l.MoveToPage(_page, i, page));
            if (!ReferenceEquals(Layout, before) && Layout.Pages[page].Count != before.Pages[page].Count)
            {
                _page = page; // follow the tile to its new page (slides there)
                ShowDashboard();
            }
        };
        if (_mouse is not null) _mouse.Moved += OnMoved;
        _tray.PropertyChanged += OnTrayChanged;
        _tray.DefaultDeviceChanged += _window.RebindMeter;
        _window.Initialize();
        UpdateClockAndBattery();
        _plugged = _tray.HasBattery ? _tray.PluggedIn : null;
        _autoHide = _getSettings?.Invoke().NotchAutoHide ?? false;
        _reveal.SetEnabled(_autoHide);
        _machine.SetAutoHidden(_autoHide);
        Render();
    }

    public void Opening(string name)
    {
        _machine.Opening(name, DateTimeOffset.Now);
        if (_machine.OpeningName == name) _window.SetOpening(name);
        Render();
    }

    public void Notify(NotchNotification n, ImageSource? icon)
    {
        _machine.Notify(n, DateTimeOffset.Now);
        if (_machine.CurrentNotification == n) _window.SetNotification(n, icon);
        Render();
    }

    /// <summary>Volume, brightness or the sound's new device; in full screen too, and it restarts its time.</summary>
    public void ShowLevel(LevelCard card)
    {
        _window.SetLevel(card);
        _machine.LevelChanged(DateTimeOffset.Now);
        Render();
    }

    /// <summary>The card is showing the sound's new device (its battery may still come).</summary>
    public bool ShowsLevel => _last == NotchState.Level;

    /// <summary>NotWin's own card in the notch (timer, tools): same rules as a notification (3.6 s, hidden in full screen).</summary>
    public void NotifyLocal(string title, string text, string icon)
    {
        var n = new NotchNotification("", title, text);
        _machine.Notify(n, DateTimeOffset.Now);
        if (_machine.CurrentNotification == n) _window.SetNotification(n, null, icon);
        Render();
    }

    /// <summary>Follows the shared timer: the live Timer state while it runs (spec §6.4 priority).</summary>
    public void AttachTimer(Timing.TimerService timer)
    {
        _timer = timer;
        timer.Changed += OnTimerChanged;
        OnTimerChanged();
    }

    private Timing.TimerService? _timer;

    private void OnTimerChanged()
    {
        if (_timer is null) return;
        _window.SetTimer(_timer.Fraction, _timer.Text, _timer.FlashOn);
        _machine.SetTimerRunning(_timer.Running);
        Render();
    }

    public void SetMusic(Media.MediaSnapshot m)
    {
        _machine.SetMusicPlaying(m.Playing);
        _window.SetMusic(m);
        Render();
    }

    public void SetFullscreen(bool fullscreen)
    {
        var wasOpen = _hover.IsOpen;
        _hover.SetFullscreen(fullscreen);
        _machine.SetFullscreen(fullscreen);
        if (wasOpen && !_hover.IsOpen) ApplyOpen();
        else Render();
    }

    /// <summary>The launcher or the quick-settings panel is open: close the dashboard and keep it closed meanwhile.</summary>
    public void SetCovered(bool covered)
    {
        _uiCovered = covered;
        ApplyCover();
    }

    /// <summary>
    /// A screen tool is capturing or open: hide the notch entirely so it is neither over the tool's toolbar nor in its
    /// picture (user screenshot 2026-11-19), and keep the dashboard from opening meanwhile.
    /// </summary>
    public void SetSuppressed(bool suppressed)
    {
        _suppressed = suppressed;
        _machine.SetSuppressed(suppressed);
        ApplyCover();
        Render();
    }

    /// <summary>A window is dragged to the notch: the snap layouts are under it, so the dashboard stays shut.</summary>
    public void SetSnapping(bool snapping)
    {
        _snapping = snapping;
        ApplyCover();
    }

    private bool _uiCovered, _suppressed, _snapping;

    private void ApplyCover()
    {
        var wasOpen = _hover.IsOpen;
        _hover.SetCovered(_uiCovered || _suppressed || _snapping);
        if (wasOpen && !_hover.IsOpen) ApplyOpen();
        PumpHover();
    }

    // Two-finger sideways swipe: one page per gesture. Touchpads send many small deltas plus momentum, so the deltas
    // add up to a notch (120) and further input is ignored for 450 ms after a page change.
    private int _swipeSum;
    private TimeSpan _swipeQuietUntil;

    private void OnHorizontalScroll(int delta)
    {
        var now = _clock.Elapsed;
        if (now < _swipeQuietUntil) { _swipeSum = 0; return; }
        _swipeSum += delta;
        if (Math.Abs(_swipeSum) < 120) return;
        var direction = Math.Sign(_swipeSum); // positive = fingers swipe left / tilt right = next page
        _swipeSum = 0;
        _swipeQuietUntil = now + TimeSpan.FromMilliseconds(450);
        _dash.Swipe(direction);
    }

    // Anything dropped on the notch goes to the shelf (spec §6.4 file shelf), whose page is then shown.
    private void OnFilesDropped(string[] paths)
    {
        if (_dash.PageOf(TileKind.Shelf) < 0)
        {
            NotifyLocal("Shelf", "Add the Shelf tile in Edit to drop files", "shelf");
            return;
        }
        if (_dash.View(TileKind.Shelf) is IFileDropTarget shelf) shelf.AddFiles(paths);
        ShowPageOf(TileKind.Shelf);
    }

    // ---- dashboard ----

    /// <summary>Creates the view for a tile kind (set by the App; kinds without one show a placeholder).</summary>
    public Func<TileKind, ITileView>? TileFactory { get; set; }

    public DashboardView Dashboard => _dash;

    public bool IsOpen => _hover.IsOpen;

    /// <summary>The gear in the open notch's corner, or a tile asking for Settings (spec §6.7).</summary>
    public event Action? SettingsRequested;

    public void RequestSettings() => SettingsRequested?.Invoke();

    /// <summary>The dashboard opened (true) or closed (false).</summary>
    public event Action<bool>? OpenChanged;

    /// <summary>The current layout, sanitized (a bad saved layout never breaks the dashboard).</summary>
    public DashboardLayout Layout => DashboardLayout.Sanitize(_getSettings is null ? _localLayout : _getSettings().NotchLayout);

    public void UpdateLayout(Func<DashboardLayout, DashboardLayout> change)
    {
        var next = change(Layout);
        if (_updateSettings is null) _localLayout = next;
        else _updateSettings(s => s with { NotchLayout = next });
        ShowDashboard();
    }

    /// <summary>The saved layout was replaced from outside.</summary>
    public void LayoutChanged() { if (IsOpen) ShowDashboard(); }

    public bool Editing => _editing;

    /// <summary>Keeps the dashboard open while held ("edit", "text", "expand").</summary>
    public void Hold(string reason, bool on)
    {
        _hover.Hold(reason, on, _clock.Elapsed);
        PumpHover();
    }

    /// <summary>A text box wants the keyboard (Notes): makes the notch activatable and holds it open.</summary>
    public void BeginTyping()
    {
        Hold("text", true);
        _window.ActivateForTyping();
    }

    public void EndTyping()
    {
        _window.EndTyping();
        Hold("text", false);
    }

    // An overlay (clipboard list, notes editor) is not a hold: the notch still closes on leave (spec §6.4, review #2).
    public void ShowOverlay(FrameworkElement content, int rows = 2) => _dash.ShowOverlay(content, rows);

    public void CloseOverlay() => _dash.CloseOverlay();

    public void ShowPageOf(TileKind kind)
    {
        var page = _dash.PageOf(kind);
        if (page < 0 || page == _page || !_hover.IsOpen) return;
        _page = page;
        ShowDashboard();
    }

    /// <summary>Closes the dashboard now (Esc, a tool starting); it reopens only after the pointer leaves and returns.</summary>
    public void Close()
    {
        if (!_hover.IsOpen) return;
        _hover.Close();
        ApplyOpen();
        PumpHover();
    }

    private void OnMoved(PointI p)
    {
        _lastMouse = p;
        _haveMouse = true;
        if (_autoHide)
        {
            _reveal.Pointer(InRevealZone(p));
            PumpReveal();
        }
        // When truly hidden (auto-hide and not revealed) the dashboard-hover path is skipped; the reveal above owns it.
        if (_last == NotchState.Hidden && !_reveal.Revealed) return;
        _hover.Pointer(_window.OverPill(p), _window.OverOpenArea(p), _clock.Elapsed);
        PumpHover();
    }

    // The pointer is where the hidden notch would be (its pill footprint, or the open dashboard once revealed).
    private bool InRevealZone(PointI p) => _window.OverRevealZone(p) || _window.OverOpenArea(p);

    private void PumpReveal()
    {
        if (_reveal.Update(_clock.Elapsed))
        {
            _machine.SetRevealed(_reveal.Revealed);
            Render(); // brings the pill down, or hides it again
            if (_reveal.Revealed && _haveMouse)
            {
                // "come down and expand": the pointer is already on the pill, so start the dashboard-open dwell now.
                _hover.Pointer(_window.OverPill(_lastMouse), _window.OverOpenArea(_lastMouse), _clock.Elapsed);
                PumpHover();
            }
        }
        _revealTimer.Stop();
        if (_reveal.NextCheckAt is { } at)
        {
            var wait = at - _clock.Elapsed;
            _revealTimer.Interval = (wait > TimeSpan.Zero ? wait : TimeSpan.Zero) + TimeSpan.FromMilliseconds(5);
            _revealTimer.Start();
        }
    }

    /// <summary>The "hide notch" button on the dashboard: flips auto-hide and saves it.</summary>
    public void ToggleAutoHide()
    {
        _autoHide = !_autoHide;
        _updateSettings?.Invoke(s => s with { NotchAutoHide = _autoHide });
        _reveal.SetEnabled(_autoHide);
        _machine.SetAutoHidden(_autoHide);
        _machine.SetRevealed(_reveal.Revealed);
        Log.Info($"notch auto-hide={_autoHide}");
        if (_autoHide && _hover.IsOpen)
        {
            _hover.Close(); // close the dashboard now so the notch visibly animates up and away
            ApplyOpen();    // applies the closed state -> Render -> Hidden (animated)
        }
        else Render();
        PumpReveal();
    }

    public bool AutoHide => _autoHide;

    private void PumpHover()
    {
        if (_hover.Update(_clock.Elapsed)) ApplyOpen();
        _hoverTimer.Stop();
        if (_hover.NextCheckAt is { } at)
        {
            var wait = at - _clock.Elapsed;
            _hoverTimer.Interval = (wait > TimeSpan.Zero ? wait : TimeSpan.Zero) + TimeSpan.FromMilliseconds(5);
            _hoverTimer.Start();
        }
    }

    private void ApplyOpen()
    {
        var open = _hover.IsOpen;
        if (open) ShowDashboard();
        else
        {
            _editing = false;
            _window.EndTyping();
        }
        _machine.SetOpen(open);
        _dash.SetOpen(open);
        Render();
        OpenChanged?.Invoke(open);
        _reveal.SetHeld(open || _editing);
        if (_autoHide) PumpReveal();
    }

    private void ToggleEdit()
    {
        _editing = !_editing;
        _hover.Hold("edit", _editing, _clock.Elapsed);
        _reveal.SetHeld(_hover.IsOpen || _editing);
        ShowDashboard();
        PumpHover();
        if (_autoHide) PumpReveal();
    }

    private void ShowDashboard()
    {
        var layout = Layout;
        _page = Math.Clamp(_page, 0, Math.Max(0, layout.Pages.Count - 1));
        _dash.SetAutoHide(_autoHide);
        _dash.Show(layout, _page, _editing);
        _window.SetOpenContent(_dash.Root, _dash.Height);
    }

    private void OnTrayChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TrayStatusService.Time) or nameof(TrayStatusService.BatteryPercent)
            or nameof(TrayStatusService.Charging) or nameof(TrayStatusService.HasBattery)
            or nameof(TrayStatusService.PluggedIn))
        {
            UpdateClockAndBattery();
            CheckPlug();
        }
    }

    // Plug in / unplug: show the charging card once per change (desktops without a battery never show it).
    // Follows the charger (PowerSupplyStatus), not BatteryStatus: plugged in at 100 % or at a charge limit is "Idle".
    private void CheckPlug()
    {
        if (!_tray.HasBattery) { _plugged = null; return; }
        var plugged = _tray.PluggedIn;
        if (_plugged is { } was && was != plugged)
        {
            var now = DateTimeOffset.Now;
            _machine.PowerChanged(plugged, _tray.BatteryPercent, now);
            if (_machine.StateAt(now) == NotchState.Power && _machine.CurrentPower is { } p) _window.SetPower(p.Charging, p.Percent);
            Log.Info($"notch power plugged={plugged}");
            Render();
        }
        _plugged = plugged;
    }

    private void UpdateClockAndBattery()
    {
        _window.SetClock(DateTime.Now.ToString("HH:mm"));
        _window.SetBattery(_tray.HasBattery, _tray.BatteryPercent, _tray.Charging);
    }

    private void Render()
    {
        var now = DateTimeOffset.Now;
        var state = _machine.StateAt(now);
        _window.ShowState(state);
        if (state != _last) { Log.Info($"notch state={state}"); _last = state; }

        _transient.Stop();
        if (_machine.NextChangeAt(now) is { } at)
        {
            _transient.Interval = at - now + TimeSpan.FromMilliseconds(15);
            _transient.Start();
        }
    }

    public void Dispose()
    {
        _transient.Stop();
        _hoverTimer.Stop();
        _revealTimer.Stop();
        if (_mouse is not null) _mouse.Moved -= OnMoved;
        if (_timer is not null) _timer.Changed -= OnTimerChanged;
        _dash.Dispose();
        _tray.PropertyChanged -= OnTrayChanged;
        _tray.DefaultDeviceChanged -= _window.RebindMeter;
        try { _window.Close(); } catch { }
    }
}
