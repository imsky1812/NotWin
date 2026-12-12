using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NotWin.Native;

namespace NotWin.Panel;

/// <summary>
/// Quick settings + notifications (spec §6.3): centred along the bottom, above the dock (user 2026-12-04), 400 wide,
/// activatable, topmost. Closes on Esc or when it loses focus. Sections live in <see cref="TilesHost"/>,
/// <see cref="SlidersHost"/> and <see cref="NotificationsHost"/> and are filled by their controllers.
/// </summary>
public partial class QuickPanelWindow : Window
{
    private const double BottomGap = 84; // DIPs: sits this far above the screen bottom, clearing the dock
    private bool _hiding;
    private bool _allowClose;

    /// <summary>Esc, focus lost, or Alt+F4: the panel should close.</summary>
    public event Action? Dismissed;

    public QuickPanelWindow()
    {
        InitializeComponent();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Dismissed?.Invoke(); } };
        Deactivated += (_, _) => { if (IsVisible && !_hiding) Dismissed?.Invoke(); };
        Closing += (_, e) => { if (_allowClose) return; e.Cancel = true; Dismissed?.Invoke(); }; // Alt+F4 = dismiss
        SizeChanged += (_, _) => PlaceBottomCentre();
        SourceInitialized += (_, _) => ApplyAcrylicBackdrop();
    }

    // DWM window attributes (dwmapi.dll). The system-backdrop API landed in Windows 11 22H2, which is this app's TFM
    // floor (net10.0-windows10.0.22621.0), so it is always present — no OS-version guard needed.
    private const int DwmwaSystemBackdropType = 38;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmsbtTransientWindow = 3; // acrylic, for transient surfaces like flyouts
    private const int DwmwcpRound = 2;

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);

    /// <summary>
    /// Gives the panel a DWM acrylic backdrop. A system backdrop needs a non-layered window
    /// (<c>AllowsTransparency=False</c>), so we clear the WPF composition background to let the blur show through the
    /// translucent <c>Shell.GlassAcrylic</c> fill, then round the window to match the panel's 8px corner. A DWM backdrop
    /// can't be clipped to a region, which is why the border radius tracks the window rounding rather than the mockup's 28px.
    /// </summary>
    private void ApplyAcrylicBackdrop()
    {
        var src = (HwndSource?)PresentationSource.FromVisual(this);
        if (src?.CompositionTarget is not null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
        var hwnd = new WindowInteropHelper(this).Handle;
        int backdrop = DwmsbtTransientWindow;
        DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref backdrop, sizeof(int));
        int round = DwmwcpRound;
        DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref round, sizeof(int));
    }

    /// <summary>True while the quick fade-out runs: the panel counts as closed.</summary>
    public bool Hiding => _hiding;

    private int _generation; // a re-open during the fade-out cancels its hide

    public void ShowAndFocus()
    {
        _hiding = false;
        _generation++;
        var now = DateTime.Now;
        PanelClock.Text = now.ToString("HH:mm");
        PanelDate.Text = now.ToString("ddd, d MMM").ToUpperInvariant();
        Panel.Opacity = 0; // fade the Panel content, not the (non-layered, backdrop-bearing) Window
        PanelShift.Y = 8;
        Show();
        PlaceBottomCentre();
        ForegroundNative.Activate(new WindowInteropHelper(this).Handle);
        Activate();
        var ease = new KeySpline(0.2, 0.8, 0.2, 1);
        var dur = KeyTime.FromTimeSpan(NotWin.Theme.Motion.In);
        Panel.BeginAnimation(OpacityProperty, new DoubleAnimationUsingKeyFrames { KeyFrames = { new SplineDoubleKeyFrame(1, dur, ease) } });
        PanelShift.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimationUsingKeyFrames { KeyFrames = { new SplineDoubleKeyFrame(0, dur, ease) } });
    }

    /// <summary>Closes with a quick fade and drop (110 ms; at once when Windows' animations are off).</summary>
    public void HideNow()
    {
        _hiding = true;
        var generation = ++_generation;
        if (!IsVisible || NotWin.Theme.Motion.Enabled == false || (NotWin.Theme.Motion.Enabled is null && !SystemParameters.ClientAreaAnimation))
        {
            FinishHide();
            return;
        }
        var ease = new KeySpline(0.4, 0, 1, 1);
        var dur = KeyTime.FromTimeSpan(NotWin.Theme.Motion.Out);
        var fade = new DoubleAnimationUsingKeyFrames { KeyFrames = { new SplineDoubleKeyFrame(0, dur, ease) } };
        fade.Completed += (_, _) => { if (generation == _generation && _hiding) FinishHide(); };
        Panel.BeginAnimation(OpacityProperty, fade);
        PanelShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimationUsingKeyFrames { KeyFrames = { new SplineDoubleKeyFrame(6, dur, ease) } });
    }

    private void FinishHide()
    {
        Panel.BeginAnimation(OpacityProperty, null);
        PanelShift.BeginAnimation(TranslateTransform.YProperty, null);
        Hide();
    }

    public void CloseForGood()
    {
        _allowClose = true;
        Close();
    }

    private void PlaceBottomCentre()
    {
        Left = Math.Round((SystemParameters.PrimaryScreenWidth - Width) / 2);
        Top = SystemParameters.PrimaryScreenHeight - BottomGap - ActualHeight;
    }
}
