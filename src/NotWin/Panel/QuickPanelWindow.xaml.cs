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
    private const double BottomGap = Dock.DockAppBar.ReservedDip; // DIPs: sits this far above the screen bottom, clearing the dock
    private bool _hiding;
    private bool _allowClose;

    /// <summary>Esc, focus lost, or Alt+F4: the panel should close.</summary>
    public event Action? Dismissed;

    private readonly QuickPanelView _view = new();
    public System.Windows.Controls.StackPanel TilesHost => _view.TilesHost;
    public System.Windows.Controls.StackPanel TogglesHost => _view.TogglesHost;
    public System.Windows.Controls.StackPanel SlidersHost => _view.SlidersHost;
    public System.Windows.Controls.StackPanel NotificationsHost => _view.NotificationsHost;
    public event Action? SettingsWanted, ChooseWanted;
    public void ShowBattery(bool has, int percent, bool charging) => _view.ShowBattery(has, percent, charging);

    public QuickPanelWindow()
    {
        InitializeComponent();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Dismissed?.Invoke(); } };
        Deactivated += (_, _) => { if (IsVisible && !_hiding) Dismissed?.Invoke(); };
        Closing += (_, e) => { if (_allowClose) return; e.Cancel = true; Dismissed?.Invoke(); }; // Alt+F4 = dismiss
        SizeChanged += (_, _) => PlaceBottomCentre();
        Scroll.Content = _view;
        Scroll.Focusable = false; // Tab goes to the first button
        _view.ChooseWanted += () => ChooseWanted?.Invoke();
        _view.SettingsWanted += () => SettingsWanted?.Invoke();
    }

    /// <summary>True while the quick fade-out runs: the panel counts as closed.</summary>
    public bool Hiding => _hiding;

    private int _generation; // a re-open during the fade-out cancels its hide

    public void ShowAndFocus()
    {
        _hiding = false;
        _generation++;
        _view.ShowTime(DateTime.Now);
        Scroll.MaxHeight = Math.Clamp(SystemParameters.PrimaryScreenHeight - BottomGap - 60, 300, 720);
        Panel.Opacity = 0; // fade the Panel content, not the Window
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
