using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using NotWin.Native;
using NotWin.Theme;

namespace NotWin.Startup;

/// <summary>
/// What setup shows (user 2026-12-27). Setup itself is small and has no WPF; it unpacks this program first, and the two
/// talk in lines: the card says "ready", then "install" or "cancel"; setup says "step 0.4 Signing", "done" or
/// "failed why" (src/NotWin.Setup/Card.cs).
/// </summary>
internal sealed class SetupView : FilmCard
{
    private readonly Action<string> _answer;
    private readonly Action _close;
    private readonly bool _again;
    private TextBlock _state = Look.Mono("");
    private bool _asked, _over;

    /// <param name="again">NotWin is on this PC already.</param>
    public SetupView(string version, bool again, Action<string> answer, Action close) : base(close)
    {
        (_again, _answer, _close) = (again, answer, close);
        using var dark = Look.Dark();
        Put(again ? "Update NotWin" : "Install NotWin", Look.Mono(version), Lines(again
                ? "Your widgets, notes and settings are kept. NotWin closes for a moment and comes back by itself."
                : "A dock, notch, launcher and widgets in place of the Windows taskbar. It starts with Windows, and you can uninstall it any time in Settings > Apps.").Gap(left: 10, top: 10, right: 10), 50,
            [Tile("x", "Not now", close), Tile("dl", again ? "Update" : "Install", Install, meant: true)]);
    }

    /// <summary>Whether the window may close: not while files are being replaced.</summary>
    public bool MayClose => !_asked || _over;

    private void Install()
    {
        if (_asked) return;
        _asked = true;
        CanClose = false;
        using var dark = Look.Dark();
        PutProgress(_again ? "Updating NotWin" : "Installing NotWin", _state = Look.Mono("Starting"), "This takes about half a minute.");
        _answer("install");
    }

    /// <summary>A line from setup; null: setup is gone.</summary>
    public void Heard(string? line)
    {
        if (_over) return;
        using var dark = Look.Dark();
        var parts = (line ?? "failed Setup stopped before it was done.").Split(' ', 2);
        var rest = parts.Length > 1 ? parts[1] : "";
        switch (parts[0])
        {
            case "step" when rest.Split(' ', 2) is [var share, var says] && double.TryParse(share, NumberStyles.Float, CultureInfo.InvariantCulture, out var to):
                _state.Text = says;
                Reach(to);
                break;
            case "done":
                Over(_again ? "NotWin is up to date" : "NotWin is installed", "It is running now. Rest the mouse on the notch for the dashboard; Settings is the gear in its corner. If you quit NotWin, search for NotWin in Start to open it again.", "check", "Done");
                break;
            case "failed":
                Over("Setup did not finish", rest, "x", "Close");
                break;
        }
    }

    private void Over(string title, string says, string icon, string button)
    {
        _over = true;
        CanClose = true;
        Put(title, null, Look.Scroller(Lines(says)).Gap(left: 10, top: 10, right: 10), 50, [Tile(icon, button, _close, meant: true)]);
    }
}

internal static class SetupCard
{
    public static int Run(IReadOnlyList<string> args)
    {
        using var from = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        using var to = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/NotWin;component/Theme/Tokens.xaml") });
        ShellTheme.Apply(app.Resources, false);
        void Say(string line) { try { to.WriteLine(line); } catch (IOException) { } } // setup is gone: Heard(null) says so

        var w = new Window
        {
            Title = "NotWin Setup", SizeToContent = SizeToContent.WidthAndHeight, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ResizeMode = ResizeMode.CanMinimize, WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        var view = new SetupView(args.FirstOrDefault(a => !a.StartsWith('-')) ?? "", args.Contains("--again"), Say, w.Close);
        w.Content = view;
        Plate.SetKeys(w, true);
        w.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) w.DragMove(); };
        w.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; w.Close(); } };
        w.Closing += (_, e) => e.Cancel = !view.MayClose;
        Motion.Smooth(w);
        w.Loaded += (_, _) =>
        {
            ForegroundNative.Activate(new WindowInteropHelper(w).Handle);
            Say("ready");
            _ = Task.Run(() =>
            {
                try
                {
                    while (true)
                    {
                        var line = from.ReadLine();
                        app.Dispatcher.BeginInvoke(() => view.Heard(line));
                        if (line is null) return;
                    }
                }
                catch (IOException) { app.Dispatcher.BeginInvoke(() => view.Heard(null)); }
            });
        };
        app.Run(w);
        Say("closed");
        return 0;
    }
}
