using System.IO;
using System.IO.Pipes;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using NotWin.Core.Files;
using NotWin.Files.Ui;
using NotWin.Native;

namespace NotWin.Files;

/// <summary>
/// One process holds every window. Started again (Win+E, a folder link in NotWin), it hands the folder over to the running
/// one and leaves. <c>NotWin.Files.exe [folder]</c>, or <c>--select file</c>.
/// </summary>
internal static class Program
{
    private static readonly string Id = $"NotWin.Files.{Environment.UserName}.{System.Diagnostics.Process.GetCurrentProcess().SessionId}";

    [STAThread]
    public static int Main(string[] args)
    {
        using var only = new Mutex(true, Id, out var first);
        if (!first && HandOver(args)) return 0;
        try
        {
            FilesEnv.Warm();
            var app = new Application { ShutdownMode = ShutdownMode.OnLastWindowClose };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/NotWin;component/Theme/Tokens.xaml") });
            var crashes = 0;
            app.DispatcherUnhandledException += (_, e) =>
            {
                Log.Error("files: unhandled", e.Exception);
                e.Handled = ++crashes < 20; // a click that failed must not take the window; endless failures should
            };
            Theme.WheelGlide.Install(Core.Glide.WpfPace);
            Look.Light = LightTheme();
            var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NotWin");
            void Recolour()
            {
                Theme.ShellTheme.Apply(app.Resources, Look.Light);
                foreach (var w in app.Windows.OfType<FilesWindow>()) w.Redraw();
            }
            using var accent = Theme.Accent.Follow(data, app.Dispatcher, Recolour);
            Theme.ShellTheme.Apply(app.Resources, Look.Light);
            var env = new FilesEnv(data) { OpenOwn = path => new Core.SettingsStore(data).Load().OwnPrograms && Launcher.PartLink.OpenFile(path) };
            // Only once the message loop runs: before that, what is awaited while a folder loads would come back on
            // another thread and end the program.
            app.Startup += (_, _) =>
            {
                Open(env, args);
                _ = Listen(env, app.Dispatcher);
                _ = Task.Run(Shell.Phones.ClearCopies);
            };
            SystemEvents.UserPreferenceChanged += (_, _) => app.Dispatcher.BeginInvoke(() =>
            {
                if (LightTheme() == Look.Light) return;
                Look.Light = !Look.Light;
                Recolour();
            });
            return app.Run();
        }
        catch (Exception e) { Log.Error("files: could not start", e); return 1; }
    }

    private static bool LightTheme()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return k?.GetValue("AppsUseLightTheme") is int v && v != 0;
    }

    private static void Open(FilesEnv env, IReadOnlyList<string> args)
    {
        if (args is [FilesArgs.Device, var id]) { OpenDevice(env, id); return; }
        var select = args is [FilesArgs.Select, var file] ? file : null;
        var location = select is not null ? Path.GetDirectoryName(select) : args.Count > 0 ? args[0] : null;
        if (location is null || !Places.IsPlace(location) && !Directory.Exists(location)) location = Places.Home;
        var here = Application.Current.Windows.OfType<FilesWindow>().ToList();
        // A folder opens as a tab of the window used last; nothing named (Win+E) is a new window.
        var w = args.Count > 0 ? here.FirstOrDefault(x => x.IsActive) ?? here.LastOrDefault() : null;
        if (w is null) { w = new FilesWindow(env, location); w.Show(); }
        else w.View.NewTab(location);
        if (select is not null) w.View.Reveal(select);
        w.Front();
    }

    /// <summary>A phone or drive that was just connected. Windows knows it a moment before its files can be read.</summary>
    private static async void OpenDevice(FilesEnv env, string id)
    {
        env.DevicesChanged();
        string? at = null;
        for (var i = 0; i < 20 && at is null; i++)
        {
            if (i > 0) await Task.Delay(400);
            try { at = await Shell.Com.Sta(() => Path.IsPathRooted(id) && id.Length <= 3 ? Directory.Exists(id) ? id : null : Shell.Phones.Find(id)); }
            catch (Exception e) when (Shell.Phones.Gone(e)) { } // not ready yet
        }
        var here = Application.Current.Windows.OfType<FilesWindow>().ToList();
        if (at is null)
        {
            Log.Info("files: a device was announced but can't be read");
            if (here.Count == 0) new FilesWindow(env, Places.Home).Show(); // started for this alone
            return;
        }
        Log.Info($"files: showing a {(Places.IsPhone(at) ? "phone" : "drive")} that was connected");
        var w = here.FirstOrDefault(x => x.View.Tabs.Any(t => Places.Same(t.History.Current, at))) ?? here.FirstOrDefault(x => x.IsActive) ?? here.LastOrDefault();
        if (w is null) { w = new FilesWindow(env, at); w.Show(); }
        else w.View.ShowDevice(at);
        w.Front();
    }

    private static bool HandOver(string[] args)
    {
        try
        {
            ForegroundNative.AllowAnyForeground();
            using var pipe = new NamedPipeClientStream(".", Id, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(2000);
            using var w = new StreamWriter(pipe);
            foreach (var a in args.Take(2)) w.WriteLine(a);
            return true;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { return false; } // it is closing: start anew
    }

    private static async Task Listen(FilesEnv env, Dispatcher ui)
    {
        while (true)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(Id, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync().ConfigureAwait(false);
                using var r = new StreamReader(pipe);
                var args = new List<string>();
                while (args.Count < 2 && await r.ReadLineAsync().ConfigureAwait(false) is { } line) args.Add(line);
                await ui.InvokeAsync(() => Open(env, args));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(500).ConfigureAwait(false); }
            catch (TaskCanceledException) { return; } // closing
            catch (Exception e) { Log.Error("files: a second start failed", e); } // keep listening
        }
    }
}
