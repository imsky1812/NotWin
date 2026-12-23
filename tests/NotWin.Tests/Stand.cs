using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NotWin.Tests;

/// <summary>Holds a view in a window that is never shown, so it is laid out and its buttons can be pressed.</summary>
internal sealed class Stand : IDisposable
{
    private readonly HwndSource _source;
    public FrameworkElement View { get; }

    public Stand(FrameworkElement view, double w, double h)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        View = view;
        (view.Width, view.Height) = (w, h);
        double scale;
        using (var g = System.Drawing.Graphics.FromHwnd(0)) scale = g.DpiX / 96;
        _source = new HwndSource(new HwndSourceParameters("notwin-test") { WindowStyle = unchecked((int)0x80000000), Width = (int)(w * scale), Height = (int)(h * scale) }) { RootVisual = view };
        Wait(() => view.IsLoaded);
        view.UpdateLayout();
        ReadAloudTests.Check(view, view.GetType().Name); // everywhere a view is tested
    }

    /// <summary>Runs a view test on a thread of its own, with NotWin's fonts, in the dark theme unless told otherwise.</summary>
    public static void Run(Action test, bool light = false) => WidgetSurfaceTests.OnSta(() =>
    {
        if (Environment.GetEnvironmentVariable("NOTWIN_GALLERY") is { Length: > 0 }) WidgetGalleryTests.LoadFonts();
        var before = Theme.ShellTheme.Light;
        Theme.Look.Light = light;
        Theme.Accent.Use(Environment.GetEnvironmentVariable("NOTWIN_ACCENT")); // to look at the pictures in another colour
        Theme.ShellTheme.Apply(new ResourceDictionary(), light);
        try { test(); }
        finally { Theme.Look.Light = false; Theme.ShellTheme.Apply(new ResourceDictionary(), before); }
    });

    public static void Wait(Func<bool> done, int ms = 15000)
    {
        var end = Environment.TickCount64 + ms;
        while (!done())
        {
            Assert.True(Environment.TickCount64 < end, "waited too long");
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            Thread.Sleep(5);
        }
    }

    public static void Settle(int ms = 200)
    {
        var end = Environment.TickCount64 + ms;
        Wait(() => Environment.TickCount64 > end);
    }

    public static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T t) yield return t;
            foreach (var x in All<T>(c)) yield return x;
        }
    }

    public ButtonBase Button(string name)
    {
        View.UpdateLayout();
        return All<ButtonBase>(View).FirstOrDefault(b => AutomationProperties.GetName(b) == name) ?? throw new Xunit.Sdk.XunitException($"no button \"{name}\"; there are: {string.Join(", ", All<ButtonBase>(View).Select(AutomationProperties.GetName))}");
    }

    public void Press(string name)
    {
        var b = Button(name);
        Assert.True(b.IsEnabled, name + " is off");
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        View.UpdateLayout();
    }

    public string Shown() { View.UpdateLayout(); return string.Join("|", All<System.Windows.Controls.TextBlock>(View).Where(t => t.IsVisible).Select(t => t.Text)); }
    public string[] Numbers() { View.UpdateLayout(); return [.. All<Notch.DotMatrix>(View).Where(t => t.IsVisible).Select(t => t.Text)]; }

    /// <summary>Saves what is drawn, when a gallery folder is given.</summary>
    public void Save(string name, Brush? behind = null)
    {
        if (Environment.GetEnvironmentVariable("NOTWIN_GALLERY") is not { Length: > 0 } dir) return;
        View.UpdateLayout();
        var (w, h) = ((int)View.ActualWidth, (int)View.ActualHeight);
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(behind ?? Brushes.Black, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(View) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h) }, null, new Rect(0, 0, w, h));
        }
        var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        Directory.CreateDirectory(dir);
        using var f = File.Create(Path.Combine(dir, name + ".png"));
        new PngBitmapEncoder { Frames = { BitmapFrame.Create(b) } }.Save(f);
    }

    public void Dispose() { _source.Dispose(); Dispatcher.CurrentDispatcher.InvokeShutdown(); }
}
