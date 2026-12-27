using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shell;

namespace NotWin.Apps;

/// <summary>The content of a program's window. Menus and questions go over it.</summary>
internal abstract class AppView : Grid
{
    private readonly Grid _over = new();

    /// <summary>Null in tests: nothing here may need a window.</summary>
    public AppWindow? Host { get; set; }

    public abstract string Title { get; }
    public abstract Size Start { get; }
    public virtual Size Least => new(360, 320);
    public virtual bool Resizes => true;
    public virtual double Caption => 54;

    /// <summary>Opens what the program was started with; also from a second start.</summary>
    public virtual void Open(IReadOnlyList<string> args) { }

    /// <summary>The same view in the other theme.</summary>
    public virtual AppView Again() => this;

    /// <summary>False: a question is open, and the view closes the window itself when it is answered.</summary>
    public virtual bool MayClose() => true;
    public virtual void Closed() { }
    public virtual void WindowStateChanged() { }

    protected AppView()
    {
        Focusable = true;
        FocusVisualStyle = null;
        SetZIndex(_over, 100);
        Children.Add(_over);
        Loaded += (_, _) => { if (!IsKeyboardFocusWithin) Keyboard.Focus(this); };
    }

    /// <summary>A menu or a question is open: the view's own keys rest.</summary>
    public bool Busy => _over.Children.Count > 0;

    public void Over(UIElement? e)
    {
        _over.Children.Clear();
        if (e is not null) _over.Children.Add(e);
        else Keyboard.Focus(Back ?? this);
    }

    /// <summary>What gets the keys back after a menu.</summary>
    protected virtual IInputElement? Back => null;

    public void Menu(IReadOnlyList<MenuRow> rows, Point at) => Over(new FilesMenu(rows, at, new(ActualWidth, ActualHeight), () => Over(null)));
    public void MenuUnder(FrameworkElement e, IReadOnlyList<MenuRow> rows) => Menu(rows, e.TranslatePoint(new(0, e.ActualHeight + 6), this));

    public Task<int> AskAsync(string title, string body, IReadOnlyList<string> choices, bool danger = false)
    {
        var done = new TaskCompletionSource<int>();
        Over(new Ask(title, body, choices, null, (i, _) => { Over(null); done.TrySetResult(i); }, danger));
        return done.Task;
    }

    /// <summary>Minimise, maximise and close, as every window has.</summary>
    protected StackPanel WindowButtons(double size = 34, bool grow = true)
    {
        var row = Look.Row(Look.Round("min", "Minimise", () => Host?.Shrink(), size, 15));
        if (grow) row.Children.Add(Look.Round(Host?.WindowState == WindowState.Maximized ? "restore" : "max", "Maximise", () => Host?.Grow(), size, 14));
        row.Children.Add(Look.CloseDot(() => Host?.Close(), size));
        return row;
    }
}

/// <summary>A normal window (snapping, shadow and all) with nothing of Windows' own drawn in it.</summary>
internal sealed class AppWindow : Window
{
    private readonly Border _frame = new();
    private bool _mayClose;

    private sealed record Place(double Width, double Height);

    public AppView View { get; private set; }
    public nint Handle { get; private set; }

    public AppWindow(AppView view)
    {
        View = view;
        view.Host = this;
        Title = view.Title;
        var work = SystemParameters.WorkArea;
        var last = view.Resizes ? Remembered.Load<Dictionary<string, Place>>("windows").GetValueOrDefault(view.Title) : null;
        if (last is { Width: 410 }) last = null; // the Calculator's own first size until 1.5.15, kept without anyone choosing it
        (MinWidth, MinHeight) = (view.Least.Width, view.Least.Height);
        var at = NotWin.Core.WindowOpening.At((work.Width, work.Height), (MinWidth, MinHeight), (view.Start.Width, view.Start.Height), last is { } l ? (l.Width, l.Height) : null);
        (Left, Top, Width, Height) = (work.Left + at.Left, work.Top + at.Top, at.Width, at.Height);
        ResizeMode = view.Resizes ? ResizeMode.CanResize : ResizeMode.CanMinimize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = Look.Window;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = view.Caption, ResizeBorderThickness = new(view.Resizes ? 6 : 0), GlassFrameThickness = new(0, 0, 0, 1), CornerRadius = new(0), UseAeroCaptionButtons = false });
        System.Windows.Media.TextOptions.SetTextFormattingMode(this, System.Windows.Media.TextFormattingMode.Display);
        _frame.Child = view;
        Content = _frame;
        StateChanged += (_, _) =>
        {
            _frame.Margin = new(WindowState == WindowState.Maximized && !_whole ? 7 : 0); // it hangs over the screen's edges by its resize border
            View.WindowStateChanged();
        };
        SizeChanged += (_, _) => { if (WindowState == WindowState.Normal && !_whole && !_small) _size = new(ActualWidth, ActualHeight); };
        Closing += (_, e) => { if (!_mayClose && !View.MayClose()) e.Cancel = true; };
        Closed += (_, _) =>
        {
            View.Closed();
            if (!View.Resizes || _size.Width <= 0) return;
            var all = Remembered.Load<Dictionary<string, Place>>("windows");
            all[View.Title] = new(_size.Width, _size.Height);
            Remembered.Save("windows", all);
        };
    }

    private Size _size;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Handle = new WindowInteropHelper(this).Handle;
        Dress();
    }

    private void Dress()
    {
        var dark = Look.Light ? 0 : 1;
        _ = DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        var round = 2;
        _ = DwmSetWindowAttribute(Handle, 33, ref round, 4);
    }

    /// <summary>The user answered the view's question.</summary>
    public void CloseNow() { _mayClose = true; Close(); }

    public void Shrink() => WindowState = WindowState.Minimized;
    public void Grow() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private bool _whole;
    private WindowState _before;

    /// <summary>The whole screen, over the taskbar.</summary>
    public bool Whole
    {
        get => _whole;
        set
        {
            if (_whole == value) return;
            _whole = value;
            if (value)
            {
                _before = WindowState;
                WindowState = WindowState.Normal; // a maximised window does not cover the taskbar when only its style changes
                (WindowStyle, ResizeMode) = (WindowStyle.None, ResizeMode.NoResize);
                WindowState = WindowState.Maximized;
                _frame.Margin = new(0);
            }
            else
            {
                WindowState = WindowState.Normal;
                (WindowStyle, ResizeMode) = (WindowStyle.SingleBorderWindow, ResizeMode.CanResize);
                WindowState = _before;
            }
            View.WindowStateChanged();
        }
    }

    private bool _small;
    private Rect _was;

    /// <summary>A small window that stays over the others, in the corner of the screen.</summary>
    public bool Small
    {
        get => _small;
        set
        {
            if (_small == value) return;
            Whole = false;
            WindowState = WindowState.Normal;
            if (value)
            {
                (_was, _small) = (new(Left, Top, ActualWidth, ActualHeight), true);
                (MinWidth, MinHeight) = (240, 135);
                var work = SystemParameters.WorkArea;
                (Width, Height) = (440, 250);
                (Left, Top) = (work.Right - 440 - 18, work.Bottom - 250 - 18);
            }
            else
            {
                (MinWidth, MinHeight) = (View.Least.Width, View.Least.Height);
                (Left, Top, Width, Height) = (_was.X, _was.Y, _was.Width, _was.Height);
                _small = false;
            }
            Topmost = value;
            View.WindowStateChanged();
        }
    }

    public void Redraw()
    {
        Background = Look.Window;
        var again = View.Again();
        if (again != View)
        {
            View = again;
            again.Host = this;
            _frame.Child = again;
            again.WindowStateChanged();
        }
        Dress();
    }

    public void Front()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
