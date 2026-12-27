using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Native;
using NotWin.Theme;

namespace NotWin.Startup;

/// <summary>What the choices do.</summary>
/// <param name="Update">Looks for an update; the words to show, or null when the update's own window opened.</param>
/// <param name="Uninstall">Starts the uninstaller; false: Windows' question was answered with No. Null: this copy has none.</param>
internal sealed record OpenChoices(Func<Task<string?>> Update, Action Restart, Action Settings, Func<Task<bool>>? Uninstall);

/// <summary>NotWin was opened from Start while it runs: update, restart, settings and uninstall (user 2026-12-27).</summary>
internal sealed class OpenView : FilmCard
{
    private readonly string _version;
    private readonly OpenChoices _do;
    private readonly Action _close;
    private bool _busy;

    public OpenView(string version, OpenChoices choices, Action close) : base(close)
    {
        (_version, _do, _close) = (version, choices, close);
        ShowChoices();
    }

    private void ShowChoices()
    {
        using var dark = Look.Dark();
        var state = Look.Mono(_version);
        var tiles = new List<Chip>
        {
            Tile("dl", "Update", async () =>
            {
                if (_busy) return;
                _busy = true;
                state.Text = "Looking for a newer version…";
                try
                {
                    if (await _do.Update() is { } says) state.Text = says;
                    else _close();
                }
                finally { _busy = false; }
            }),
            Tile("rot", "Restart NotWin", () => { _close(); _do.Restart(); }),
            Tile("gear", "Settings", () => { _close(); _do.Settings(); }),
        };
        if (_do.Uninstall is not null) tiles.Add(Tile("bin", "Uninstall", () => AskUninstall(), ink: Look.Danger));
        Put("NotWin", state, null, [.. tiles]);
    }

    private void AskUninstall(string? says = null)
    {
        using var dark = Look.Dark();
        var words = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Margin = new(12, 0, 20, 0),
            Children = { Look.Words("Uninstall NotWin?", 16, strong: true).Gap(bottom: 5), Lines(says ?? "Your Windows taskbar comes back. Your notes, widgets and settings are kept.") },
        };

        var yes = new Chip { Height = 38, Radius = new(19), Padding = new(18, 0, 18, 0), Rest = Look.Red, Over = Look.Of(0xFFE8323A), Content = Look.Words("Uninstall", 13.5, Look.White, true) };
        AutomationProperties.SetName(yes, "Uninstall");
        yes.Click += async (_, _) =>
        {
            yes.IsEnabled = false; // Windows asks for permission now
            if (await _do.Uninstall!()) _close();
            else AskUninstall("Nothing was removed. Windows needs your permission to uninstall NotWin.");
        };
        Fill(Look.Columns("* Auto", words, Look.Row(Look.Pill(null, "Cancel", ShowChoices, false).Gap(right: 8), yes).Gap(right: 8)), Low);
    }
}

/// <summary>The window around <see cref="OpenView"/>, and the short greeting when NotWin was started from Start.</summary>
internal static class OpenWindow
{
    private static Window? s_open, s_hello;

    public static void ShowOrActivate(string version, OpenChoices choices)
    {
        s_hello?.Close();
        if (s_open is null)
        {
            Look.Light = Widgets.WidgetTheme.Light;
            var w = s_open = Plain("NotWin");
            w.Content = new OpenView(version, choices, w.Close);
            Plate.SetKeys(w, true);
            w.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; w.Close(); } };
            w.Closed += (_, _) => { if (s_open == w) s_open = null; };
            w.Show();
        }
        ForegroundNative.Activate(new WindowInteropHelper(s_open).Handle);
        s_open.Activate();
    }

    /// <summary>"Welcome back" for a moment. A card of its own: the notch is hidden while a window fills the screen.</summary>
    public static void Welcome()
    {
        Look.Light = Widgets.WidgetTheme.Light;
        var w = s_hello = Plain("Welcome back");
        w.ShowActivated = false;
        w.IsHitTestVisible = false;
        w.Content = Hello();
        w.Closed += (_, _) => { if (s_hello == w) s_hello = null; };
        var gone = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        gone.Tick += (_, _) => { gone.Stop(); w.Close(); };
        w.Show();
        gone.Start();
    }

    internal static FrameworkElement Hello() => new Border
    {
        Background = Look.Sheet, BorderBrush = Look.Edge, BorderThickness = new(1), CornerRadius = new(30), Padding = new(24, 18, 30, 18),
        Child = Look.Row(Look.Mark(30).Gap(right: 18), new StackPanel { Children = { Look.Words("Welcome back", 20, strong: true), Look.Words("NotWin is running", 13, Look.Dim).Gap(top: 3) } }),
    };

    private static Window Plain(string title)
    {
        var w = new Window
        {
            Title = title, SizeToContent = SizeToContent.WidthAndHeight, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        Motion.Smooth(w);
        return w;
    }
}
