using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core;
using NotWin.Native;
using NotWin.Theme;

namespace NotWin.Clips;

/// <summary>Win+V: the panel over the window that is in front; what is picked is pasted there. UI thread.</summary>
internal sealed class ClipboardPanel(ClipboardService clips)
{
    private Window? _window;
    private nint _target;

    public void Toggle()
    {
        if (_window is not null) { Close(); return; }
        _target = ForegroundNative.Current();
        Look.Light = Widgets.WidgetTheme.Light;
        var view = new ClipboardView(clips)
        {
            OpenLink = url => ShellLinkNative.Open(url), ShowFile = path => ShellLinkNative.Reveal(path),
        };
        var (screen, dpi) = DockWindowNative.GetPrimaryMonitor();
        var k = dpi / 96.0;
        double w = Math.Min(ClipboardView.W, (screen.Right - screen.Left) / k - 40), h = Math.Min(ClipboardView.H, (screen.Bottom - screen.Top) / k - 120);
        var win = _window = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, Topmost = true,
            Width = w, Height = h, Left = -32000, Top = -32000, Title = "Clipboard", Content = view,
        };
        view.Close += Close;
        view.Paste += (item, plain) => _ = Paste(item, plain);
        win.SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(win).Handle;
            DockWindowNative.AddExStyle(hwnd, 0x80);
            int pw = (int)(w * k), ph = (int)(h * k), x = (screen.Left + screen.Right - pw) / 2, y = (screen.Top + screen.Bottom - ph) / 2;
            DockWindowNative.PlaceTopmost(hwnd, new RectI(x, y, x + pw, y + ph));
        };
        win.Closed += (_, _) => { if (_window == win) _window = null; };
        win.Show();
        ForegroundNative.Activate(new WindowInteropHelper(win).Handle);
        win.Activate();
        win.Deactivated += (_, _) => Close(); // a click elsewhere
    }

    public void Close()
    {
        var w = _window;
        _window = null;
        try { w?.Close(); } catch (InvalidOperationException) { }
    }

    private async Task Paste(Core.Clips.ClipItem item, bool plain)
    {
        var to = _target;
        if (!clips.Copy(item, plain)) return;
        Close();
        if (!ForegroundNative.Exists(to)) return;
        ForegroundNative.Activate(to);
        // The keys that chose it (Shift+Enter, a held Win) must be up, or the window would see another shortcut.
        for (var i = 0; i < 50 && (ForegroundNative.Current() != to || new uint[] { 0x10, 0x11, 0x12, 0x5B, 0x5C, 0x0D }.Any(KeyboardHookNative.IsPhysicallyDown)); i++) await Task.Delay(20);
        await Task.Delay(30);
        if (ForegroundNative.Current() == to) KeyboardHookNative.SendPaste();
    }
}
