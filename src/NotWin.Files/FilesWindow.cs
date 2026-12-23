using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;
using NotWin.Core.Files;
using NotWin.Files.Ui;

namespace NotWin.Files;

/// <summary>A normal window (so snapping, the shadow and drag and drop work) with nothing of Windows' own drawn in it.</summary>
internal sealed class FilesWindow : Window
{
    private readonly FilesEnv _env;
    private readonly System.Windows.Controls.Border _frame = new();
    private bool _mayClose;

    public nint Handle { get; private set; }
    public FilesView View { get; private set; }

    public FilesWindow(FilesEnv env, string location)
    {
        _env = env;
        Title = "Files";
        var work = SystemParameters.WorkArea;
        var fresh = new NotWin.Core.Files.FilesState();
        var at = NotWin.Core.WindowOpening.At((work.Width, work.Height), (860, 560), (fresh.Width, fresh.Height), (env.State.Width, env.State.Height));
        (Left, Top, Width, Height) = (work.Left + at.Left, work.Top + at.Top, at.Width, at.Height);
        (MinWidth, MinHeight) = (860, 560);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = Look.Window;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 54, ResizeBorderThickness = new(6), GlassFrameThickness = new(0, 0, 0, 1), CornerRadius = new(0), UseAeroCaptionButtons = false });
        System.Windows.Media.TextOptions.SetTextFormattingMode(this, System.Windows.Media.TextFormattingMode.Display);
        View = new FilesView(env, [new Tab(location)]) { Host = this };
        _frame.Child = View;
        Content = _frame;
        StateChanged += (_, _) => Framed();
        SizeChanged += (_, _) => { if (WindowState == WindowState.Normal) _size = new(ActualWidth, ActualHeight); };
        Closing += async (_, e) =>
        {
            if (_mayClose || _env.Jobs.Count == 0) return;
            e.Cancel = true;
            await Task.Yield();
            if (!await View.MayClose()) return;
            _mayClose = true;
            Close();
        };
        Closed += (_, _) => { if (_size.Width > 0) _env.Save(_env.State with { Width = _size.Width, Height = _size.Height }); };
    }

    private Size _size;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Handle = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(Handle)!.AddHook(Hook);
        Dress();
    }

    private void Dress()
    {
        var dark = Look.Light ? 0 : 1;
        _ = DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        var round = 2;
        _ = DwmSetWindowAttribute(Handle, 33, ref round, 4);
    }

    // A maximised window hangs over the screen's edges by its resize border.
    private void Framed()
    {
        _frame.Margin = new(WindowState == WindowState.Maximized ? 7 : 0);
        View.WindowStateChanged();
    }

    public void Shrink() => WindowState = WindowState.Minimized;
    public void Grow() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    public void Another(string location) => new FilesWindow(_env, location).Show();

    /// <summary>The theme changed: drawn again with the same tabs.</summary>
    public void Redraw()
    {
        Background = Look.Window;
        View = new FilesView(_env, View.Tabs, View.TabIndex_) { Host = this };
        _frame.Child = View;
        Dress();
    }

    public void Front()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private nint Hook(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x0219 && w is 0x8000 or 0x8004 or 7) Dispatcher.BeginInvoke(View.DrivesChanged); // a drive came or went
        return 0;
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
