using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotWin.Core;
using NotWin.Native;

namespace NotWin.Tools;

/// <summary>Freezes the screen the pointer is on and shows <see cref="ShotView"/> over it.</summary>
internal static class ShotWindow
{
    public static Task<(ShotAct Act, BitmapSource? Picture)> TakeAsync()
    {
        var (screen, dpi) = DockWindowNative.MonitorAt(DockWindowNative.GetCursorPos() ?? new(0, 0));
        var windows = WindowListNative.AppWindowFrames((uint)Environment.ProcessId).ConvertAll(w => new RectI(w.Left - screen.Left, w.Top - screen.Top, w.Right - screen.Left, w.Bottom - screen.Top));
        BitmapSource shot;
        var bmp = ScreenCaptureNative.Capture(screen);
        try { shot = Imaging.CreateBitmapSourceFromHBitmap(bmp, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); }
        finally { ScreenCaptureNative.Delete(bmp); }
        shot = new FormatConvertedBitmap(shot, PixelFormats.Bgr32, null, 0); // GDI leaves the alpha empty
        shot.Freeze();

        var done = new TaskCompletionSource<(ShotAct, BitmapSource?)>();
        var view = new ShotView(shot, dpi / 96.0, windows);
        var w = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, Background = Brushes.Black, Title = "NotWin screenshot",
            Left = -32000, Top = -32000, Width = 10, Height = 10, Content = view,
        };
        void End(ShotAct act)
        {
            if (done.Task.IsCompleted) return;
            BitmapSource? picture = null;
            try { if (act is not (ShotAct.Cancel or ShotAct.Later)) picture = view.Picture(); }
            catch (Exception e) { Log.Error("rendering the screenshot failed", e); }
            done.TrySetResult((act, picture));
            w.Close();
        }
        view.Done += End;
        w.SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(w).Handle;
            DockWindowNative.AddExStyle(h, 0x80);
            DockWindowNative.PlaceTopmost(h, screen);
        };
        w.Closed += (_, _) => done.TrySetResult((ShotAct.Cancel, null));
        w.Show();
        ForegroundNative.Activate(new WindowInteropHelper(w).Handle);
        w.Deactivated += (_, _) => End(ShotAct.Cancel);
        return done.Task;
    }
}
