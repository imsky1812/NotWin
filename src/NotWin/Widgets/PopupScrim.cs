using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NotWin.Native;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// A full-screen dim behind a widget popup (user 2026-12-03: the background should recede when a widget opens a box,
/// like the Notes editor). A transparent topmost window over the monitor, shown just under the popup; it fades in and
/// closes with the popup. A click on it falls through to deactivating the popup, which dismisses both.
/// </summary>
internal sealed class PopupScrim : Window
{
    private PopupScrim()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Background = TileChrome.FrozenArgb(WidgetTheme.Light ? (byte)0x33 : (byte)0x66, 0, 0, 0);
        Opacity = 0;
    }

    /// <summary>Opens the dim over the primary monitor (where the desktop widgets are), below the popup that follows.</summary>
    public static PopupScrim Open()
    {
        var scrim = new PopupScrim();
        try
        {
            var (mon, _) = DockWindowNative.GetPrimaryMonitor();
            scrim.Show();
            DockWindowNative.PlaceTopmost(new WindowInteropHelper(scrim).Handle, mon);
            scrim.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)) { FillBehavior = FillBehavior.HoldEnd });
        }
        catch (Exception e) { Log.Error("popup scrim failed to open", e); }
        return scrim;
    }

    public void CloseNow()
    {
        try { Close(); }
        catch (InvalidOperationException) { }
    }
}
