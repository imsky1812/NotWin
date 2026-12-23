using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using NotWin.Core;
using NotWin.Core.Notch;
using NotWin.Native;

namespace NotWin.Notch;

/// <summary>
/// The notch (spec §6.4): a black pill at the top centre of the primary display, 8 DIP from the top, that never takes
/// focus. The window is a fixed transparent band; the pill inside animates between the state sizes. Hidden while a
/// full-screen app is in front (the controller decides).
/// </summary>
public partial class NotchWindow : Window
{
    // DIPs: room for the open 770x326 pill (3 rows) plus its shadow. Click-through except while open, so the big band
    // costs nothing when closed.
    private const double BandWidth = 800, BandHeight = 360, PillTop = 8, DashboardWidth = 770;
    private const double HideRise = 52; // how far the pill slides up (off the top edge) when the screen is covered
    private readonly TranslateTransform _pillShift = new();
    private int _hideGen; // cancels a pending hide if the notch is asked back before the slide-up finishes
    private const double SmallBandWidth = 480, SmallBandHeight = 112; // closed states (420x64 notification + shadow)
    private bool _bigBand;
    private readonly DispatcherTimer _shrink = new() { Interval = TimeSpan.FromMilliseconds(360) };
    private const int WsExTransparent = 0x00000020;
    private static readonly Duration Resize = new(TimeSpan.FromMilliseconds(240)); // quicker (Plan 13 follow-up)
    private static readonly KeySpline Ease = new(0.2, 0.8, 0.2, 1);
    private static readonly TimeSpan FillDelay = TimeSpan.FromMilliseconds(300), FillStep = TimeSpan.FromMilliseconds(35);
    private readonly PillFaces _faces = new(); // what the closed states show
    private readonly DispatcherTimer _eq;
    private readonly DispatcherTimer _fill;
    private readonly DispatcherTimer _chase;
    private int _ticks; // of the equalizer, to count seconds
    private bool _charging;
    private readonly Random _rng = new();
    private readonly EqualizerModel _eqModel = new();
    private readonly AudioPeakMeter _meter = new();
    private double _fakeLevel; // only when the meter is unavailable
    private long _nextBind;
    private nint _hwnd;
    private NotchState _shown = NotchState.Resting;
    private RectI _band;
    private double _scale = 1;
    private double _pillW = 196, _pillH = 34;
    private double _openHeight = 232;
    private bool _typing;
    private nint _typingFrom; // the window that had the keyboard before Notes took it (final review #1)

    /// <summary>Right-click on the open notch (spec §6.7: Settings).</summary>
    public event Action? SettingsRequested;

    /// <summary>Esc while the notch has keyboard focus.</summary>
    public event Action? EscPressed;

    /// <summary>The window lost activation while typing (click elsewhere): the controller releases the "text" hold.</summary>
    public event Action? TypingEnded;

    /// <summary>Sideways scrolling over the open notch (WM_MOUSEHWHEEL: two-finger touchpad swipe, tilt wheel).</summary>
    public event Action<int>? HorizontalScroll;

    /// <summary>Files were dropped on the notch (WM_DROPFILES; works across UIPI from Explorer).</summary>
    public event Action<string[]>? FilesDropped;

    public NotchWindow()
    {
        InitializeComponent();
        for (var i = 0; i < _faces.Layers.Count; i++) Layers.Children.Insert(i, _faces.Layers[i]);
        Pill.RenderTransform = _pillShift; // used to slide the pill up off the top when the screen is covered
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            DockWindowNative.ApplyDockStyles(hwnd);
            // Click-through until the dashboard opens, so the pill's soft shadow never swallows clicks below it.
            DockWindowNative.AddExStyle(hwnd, WsExTransparent);
            // File drops from Explorer (Medium) into this uiAccess (High) process: WM_DROPFILES, not OLE (ND.9).
            FileDropNative.Enable(hwnd);
            HwndSource.FromHwnd(hwnd)?.AddHook(DropHook);
        };
        Pill.MouseRightButtonUp += (_, e) =>
        {
            if (_shown != NotchState.Open) return;
            e.Handled = true;
            SettingsRequested?.Invoke();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Escape) return;
            e.Handled = true;
            EscPressed?.Invoke();
        };
        Deactivated += (_, _) => { if (_typing) TypingEnded?.Invoke(); };

        // 20 fps while the music state is visible, off otherwise (spec §7).
        _eq = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
        _eq.Tick += (_, _) => StepEqualizer();
        _fill = new DispatcherTimer(DispatcherPriority.Render) { Interval = FillStep };
        _fill.Tick += (_, _) =>
        {
            _fill.Interval = FillStep;
            if (!_faces.StepPower()) _fill.Stop();
        };
        _chase = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(110) }; // only while an app opens
        _chase.Tick += (_, _) => _faces.StepOpening();
        _shrink.Tick += (_, _) =>
        {
            _shrink.Stop();
            if (_shown is NotchState.Open || !_bigBand) return;
            _bigBand = false;
            Place();
        };
        Theme.ShellTheme.Changed += ApplyTheme; // light / dark (user 2026-11-26)
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        Closed += (_, _) =>
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            Theme.ShellTheme.Changed -= ApplyTheme;
            _eq.Stop();
            _fill.Stop();
            _chase.Stop();
            _meter.Dispose();
        };
    }

    public void Initialize()
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        Place();
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(Place);

    private void Place()
    {
        if (_hwnd == 0) return;
        var (mon, dpi) = DockWindowNative.GetPrimaryMonitor();
        var s = dpi / 96.0;
        // The big band only while the dashboard is open: a layered window redraws its whole surface on every frame
        // (equalizer, scrolling title), so the closed states keep the small one.
        var w = (int)Math.Round((_bigBand ? BandWidth : SmallBandWidth) * s);
        var h = (int)Math.Round((_bigBand ? BandHeight : SmallBandHeight) * s);
        var x = mon.Left + (mon.Right - mon.Left - w) / 2;
        _band = new RectI(x, mon.Top, x + w, mon.Top + h);
        _scale = s;
        DockWindowNative.PlaceTopmost(_hwnd, _band);
    }

    // ---- hit areas (physical pixels, for the global mouse feed) ----

    /// <summary>
    /// The pill of the current state, extended up to the top of the screen (pushing the mouse against the top edge
    /// counts as resting on the notch), in physical pixels.
    /// </summary>
    public bool OverPill(PointI p) => Inside(p, _pillW, _pillH);

    /// <summary>The open dashboard's area (physical pixels), also extended to the top edge.</summary>
    public bool OverOpenArea(PointI p) => _shown == NotchState.Open && Inside(p, DashboardWidth, _openHeight);

    /// <summary>
    /// The top-edge zone that reveals a hidden notch (auto-hide): the resting pill's footprint, so pushing the pointer
    /// to the top-centre where the notch lives counts even while it is hidden. Uses the resting size so the zone is the
    /// same whatever state it hid from.
    /// </summary>
    public bool OverRevealZone(PointI p) => Inside(p, RestingPillWidth, RestingPillHeight);

    private const double RestingPillWidth = 196, RestingPillHeight = 34;

    private bool Inside(PointI p, double w, double h)
    {
        if (_band.Right <= _band.Left) return false;
        var cx = (_band.Left + _band.Right) / 2.0;
        var half = w * _scale / 2;
        var bottom = _band.Top + (PillTop + h) * _scale;
        return p.X >= cx - half && p.X < cx + half && p.Y >= _band.Top && p.Y < bottom;
    }

    // ---- open dashboard ----

    /// <summary>Sets the open layer's content and height (the pill animates to it while open).</summary>
    public void SetOpenContent(FrameworkElement root, double height)
    {
        if (!ReferenceEquals(OpenLayer.Content, root)) OpenLayer.Content = root;
        OpenLayer.Width = DashboardWidth;
        _openHeight = height;
        if (_shown != NotchState.Open) return;
        _pillH = height;
        Animate(Pill, HeightProperty, height);
    }

    /// <summary>Lets a text box in the dashboard take the keyboard: the window becomes activatable and comes to front.</summary>
    public void ActivateForTyping()
    {
        if (_hwnd == 0 || _typing) return;
        _typing = true;
        _typingFrom = ForegroundNative.Current();
        DockWindowNative.RemoveExStyle(_hwnd, DockWindowNative.WsExNoActivate);
        Focusable = true;
        ForegroundNative.Activate(_hwnd);
        Activate();
    }

    /// <summary>Back to a no-activate window (typing ended or the notch closed).</summary>
    public void EndTyping()
    {
        if (_hwnd == 0 || !_typing) return;
        _typing = false;
        System.Windows.Input.Keyboard.ClearFocus();
        Focusable = false;
        DockWindowNative.AddExStyle(_hwnd, DockWindowNative.WsExNoActivate);
        // Esc / closing must not leave the keyboard on the notch: give it back to the app the user was in.
        if (Core.Shell.ForegroundHandBack.Target(_typingFrom, ForegroundNative.Current(), _hwnd, ForegroundNative.Exists) is { } back)
            ForegroundNative.Activate(back);
        _typingFrom = 0;
    }

    // ---- content ----

    public void SetClock(string hhmm) => _faces.SetClock(hhmm);

    public void SetBattery(bool hasBattery, int percent, bool charging) => _faces.SetBattery(hasBattery, percent, charging);

    public void SetOpening(string name) => _faces.SetOpening(name);

    /// <summary>The live Timer state's content.</summary>
    public void SetTimer(double fraction, string text, bool flash) => _faces.SetTimer(fraction, text, flash);

    /// <summary>
    /// Fills the plugged-in / unplugged card (<paramref name="charging"/> = the charger is in). Plugging in fills the level
    /// dots column by column and the bolt pulses; unplugging shows the level at once.
    /// </summary>
    public void SetPower(bool charging, int percent)
    {
        _charging = charging;
        _fill.Stop();
        _faces.SetPower(charging, percent);
        if (!charging) return;
        _faces.EmptyPower();
        _fill.Interval = FillDelay; // the first dots light once the pill has widened and the card faded in
        _fill.Start();
        if (_shown == NotchState.Power) _faces.Pulse(true); // plugged in again while the card shows
    }

    public void SetLevel(LevelCard card) => _faces.SetLevel(card);

    public void SetMusic(Media.MediaSnapshot m) => _faces.SetMusic(m);

    /// <param name="icon">The app's icon; without one, the line icon <paramref name="iconName"/>.</param>
    public void SetNotification(NotchNotification n, ImageSource? icon, string? iconName = null) => _faces.SetNote(n, icon, iconName);

    /// <summary>Shows <paramref name="state"/>: resizes the pill and cross-fades the layers (Hidden hides the window).</summary>
    public void ShowState(NotchState state)
    {
        if (state == NotchState.Hidden)
        {
            SetClickThrough(true);
            EndTyping();
            StopEqualizer();
            StopPower();
            _chase.Stop();
            _faces.Scroll(false);
            if (_bigBand) { _shrink.Stop(); _shrink.Start(); } // shrink the window band back after hiding from the open dashboard
            if (!IsVisible) { _shown = state; return; } // already gone
            _shown = state;
            // Animate out: morph the pill into a small circle and push it up off the top edge, then hide the window once
            // the slide finishes (a re-show before then bumps _hideGen and cancels this).
            var gen = ++_hideGen;
            const double dot = 34; // collapse to a consistent circle whatever it hid from (resting, music, or the open dashboard)
            Animate(Pill, WidthProperty, dot);
            Animate(Pill, HeightProperty, dot);
            Pill.CornerRadius = new CornerRadius(dot / 2);
            AnimateShift(-HideRise);
            Fade(Pill, false);
            var finish = new DispatcherTimer { Interval = Resize.TimeSpan + TimeSpan.FromMilliseconds(40) };
            finish.Tick += (_, _) => { finish.Stop(); if (gen == _hideGen && _shown == NotchState.Hidden) Hide(); };
            finish.Start();
            return;
        }
        var wasHidden = _shown == NotchState.Hidden;
        if (!IsVisible) Show(); // ShowActivated=false: never steals focus
        if (state == _shown) return;
        var was = _shown;
        _shown = state;
        if (wasHidden)
        {
            _hideGen++; // cancel any pending hide
            _pillShift.BeginAnimation(TranslateTransform.YProperty, null);
            _pillShift.Y = -HideRise; // start up as a circle...
            Pill.BeginAnimation(OpacityProperty, null);
            Pill.Opacity = 1;
            AnimateShift(0); // ...and slide back down; the Width animation below morphs it back to a pill
        }
        if (state is NotchState.Open && !_bigBand) { _shrink.Stop(); _bigBand = true; Place(); }
        else if (state is not NotchState.Open && _bigBand) { _shrink.Stop(); _shrink.Start(); } // after the close animation

        var (w, h, r) = state switch
        {
            NotchState.Music => (PillFaces.MusicWide, PillFaces.Tall, 20.0),
            NotchState.Timer => (PillFaces.TimerWide, PillFaces.Tall, 20.0),
            NotchState.Opening => (PillFaces.OpeningWide, PillFaces.Tall, 20.0),
            NotchState.Power => (PillFaces.PowerWide, PillFaces.Tall, 20.0),
            NotchState.Notification => (PillFaces.NoteWide, PillFaces.NoteTall, 30.0),
            NotchState.Level => (PillFaces.LevelWide, PillFaces.LevelTall, 20.0),
            NotchState.Open => (DashboardWidth, _openHeight, 34.0),
            _ => (PillFaces.RestWide, PillFaces.Tall, 20.0),
        };
        _pillW = w;
        _pillH = h;
        SetClickThrough(state != NotchState.Open || _clickThroughHolds > 0);
        if (state != NotchState.Open) EndTyping();
        OpenLayer.IsHitTestVisible = state == NotchState.Open;
        Animate(Pill, WidthProperty, w);
        Animate(Pill, HeightProperty, h);
        Pill.CornerRadius = new CornerRadius(r);

        Fade(_faces.Rest, state == NotchState.Resting);
        Fade(_faces.Timer, state == NotchState.Timer);
        Fade(_faces.Opening, state == NotchState.Opening);
        Fade(_faces.Music, state == NotchState.Music);
        Fade(_faces.Note, state == NotchState.Notification);
        Fade(_faces.Power, state == NotchState.Power);
        Fade(_faces.Level, state == NotchState.Level);
        Fade(OpenLayer, state == NotchState.Open);

        if (state == NotchState.Power && _charging) _faces.Pulse(true);
        else if (state != NotchState.Power) StopPower(); // nothing animates once the card is gone (spec §7)

        if (state == NotchState.Music) StartEqualizer();
        else StopEqualizer(); // the equalizer and its meter only run while it is visible (spec §7)
        if (state == NotchState.Opening) _chase.Start();
        else _chase.Stop();
        _faces.Scroll(state == NotchState.Music);
    }

    private nint DropHook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        const int WmMouseHWheel = 0x020E;
        if (msg == WmMouseHWheel)
        {
            if (_shown == NotchState.Open) HorizontalScroll?.Invoke((short)((long)wParam >> 16 & 0xFFFF));
            handled = true;
            return 0;
        }
        if (msg != FileDropNative.WmDropFiles) return 0;
        handled = true;
        var paths = FileDropNative.Read(wParam);
        if (paths.Length > 0) FilesDropped?.Invoke(paths);
        return 0;
    }

    private int _clickThroughHolds;

    /// <summary>
    /// Holds the notch click-through (true) or lets go of a hold (false) while the drag helper takes a shelf drag over;
    /// with no hold left the notch is click-through exactly when its state says so (review, Plan 8: a blind restore
    /// made the resting pill swallow clicks).
    /// </summary>
    public void HoldClickThrough(bool hold)
    {
        _clickThroughHolds = Math.Max(0, _clickThroughHolds + (hold ? 1 : -1));
        SetClickThrough(_clickThroughHolds > 0 || _shown != NotchState.Open);
    }

    private void SetClickThrough(bool on)
    {
        if (_hwnd == 0) return;
        if (!on) FileDropNative.RevokeOle(_hwnd); // opening: make sure no OLE target shadows WM_DROPFILES
        if (on) DockWindowNative.AddExStyle(_hwnd, WsExTransparent);
        else DockWindowNative.RemoveExStyle(_hwnd, WsExTransparent);
    }

    private void StopPower()
    {
        _fill.Stop();
        _faces.Pulse(false);
    }

    private static void Animate(FrameworkElement el, DependencyProperty p, double to) =>
        el.BeginAnimation(p, new DoubleAnimationUsingKeyFrames
        {
            KeyFrames = { new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(Resize.TimeSpan), Ease) },
        });

    // Slides the pill vertically (its render transform, so layout and hit-testing are untouched): up to hide, back to 0.
    private void AnimateShift(double to) =>
        _pillShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimationUsingKeyFrames
        {
            KeyFrames = { new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(Resize.TimeSpan), Ease) },
        });

    private static void Fade(UIElement el, bool on) =>
        el.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0, new Duration(TimeSpan.FromMilliseconds(160)))
        {
            BeginTime = on ? TimeSpan.FromMilliseconds(100) : TimeSpan.Zero,
        });

    /// <summary>The default playback device changed: follow it if the equalizer is running.</summary>
    public void RebindMeter()
    {
        if (_eq.IsEnabled) _meter.Bind();
    }

    private void StartEqualizer()
    {
        _meter.Bind();
        StepEqualizer();
        _eq.Start();
    }

    private void StopEqualizer()
    {
        _eq.Stop();
        _meter.Unbind();
    }

    // Real output level from Core Audio; without a meter, a smoothed random level so it still looks alive.
    private void StepEqualizer()
    {
        var peak = _meter.Peak();
        if (peak is null && _eq.IsEnabled && Environment.TickCount64 >= _nextBind)
        {
            _nextBind = Environment.TickCount64 + 1000; // no device / device went away: retry at most once a second
            if (_meter.Bind()) peak = _meter.Peak();
        }
        if (peak is null)
        {
            _fakeLevel += (_rng.NextDouble() - _fakeLevel) * 0.35;
            peak = (float)Math.Pow(10, (_fakeLevel * 36 - 36) / 20);
        }
        _eqModel.Step(peak.Value);
        _faces.ShowSound(_eqModel);
        if (_ticks++ % 20 == 0) _faces.StepMusic(); // the progress ring, once a second
    }

    // The faces are drawn in the theme's colours; the pill itself uses DynamicResources (Shell.*).
    private void ApplyTheme()
    {
        _fill.Stop();
        _faces.Redraw();
        if (_shown == NotchState.Power && _charging) _faces.Pulse(true);
    }
}
