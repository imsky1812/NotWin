using System.IO;
using System.IO.Pipes;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using NotWin.Native;

namespace NotWin.Apps;

/// <summary>
/// Starts one of the programs. One process of each holds all its windows: started again, it hands what it should open to
/// the running one. File names and paths are never logged.
/// </summary>
internal static class AppStart
{
    private const int MostArgs = 200;

    /// <summary>The first view of a program, and what a second start does with its arguments.</summary>
    private static AppView Make(string name, IReadOnlyList<string> args) => name switch
    {
        "Calculator" => new Calc.CalculatorView(),
        "Notepad" => new Notes.NotepadView(),
        "Tasks" => new Tasks.TasksView(),
        "Photos" => new Photos.PhotosView(),
        _ => throw new ArgumentException(name),
    };

    public static int Run(string name, string[] args)
    {
        if (name == "SetupCard") return NotWin.Startup.SetupCard.Run(args); // one for each setup, and nothing of the user's
        var id = $"NotWin.{name}.{Environment.UserName}.{System.Diagnostics.Process.GetCurrentProcess().SessionId}";
        using var only = new Mutex(true, id, out var first);
        if (!first && HandOver(id, args)) return 0;
        try
        {
            if (name == "Tasks") _ = Tasks.TasksView.Warm();
            var app = new Application { ShutdownMode = ShutdownMode.OnLastWindowClose };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/NotWin;component/Theme/Tokens.xaml") });
            var crashes = 0;
            app.DispatcherUnhandledException += (_, e) =>
            {
                Log.Error(name + ": unhandled", e.Exception);
                e.Handled = ++crashes < 20; // a click that failed must not take the window; endless failures should
            };
            WheelGlide.Install(Core.Glide.WpfPace);
            Look.Light = LightTheme();
            void Recolour()
            {
                ShellTheme.Apply(app.Resources, Look.Light);
                foreach (var w in app.Windows.OfType<AppWindow>()) w.Redraw();
            }
            using var accent = Accent.Follow(Remembered.Folder, app.Dispatcher, Recolour);
            ShellTheme.Apply(app.Resources, Look.Light);
            app.Startup += (_, _) =>
            {
                Open(name, args);
                _ = Listen(name, id, app.Dispatcher);
            };
            SystemEvents.UserPreferenceChanged += (_, _) => app.Dispatcher.BeginInvoke(() =>
            {
                if (LightTheme() == Look.Light) return;
                Look.Light = !Look.Light;
                Recolour();
            });
            return app.Run();
        }
        catch (Exception e) { Log.Error(name + ": could not start", e); return 1; }
    }

    private static bool LightTheme()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return k?.GetValue("AppsUseLightTheme") is int v && v != 0;
    }

    private static void Open(string name, IReadOnlyList<string> args)
    {
        var here = Application.Current.Windows.OfType<AppWindow>().ToList();
        var w = here.FirstOrDefault(x => x.IsActive) ?? here.LastOrDefault();
        if (w is null) { w = new AppWindow(Make(name, args)); w.Show(); }
        w.View.Open(args);
        w.Front();
    }

    private static bool HandOver(string id, string[] args)
    {
        try
        {
            ForegroundNative.AllowAnyForeground();
            using var pipe = new NamedPipeClientStream(".", id, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(2000);
            using var w = new StreamWriter(pipe);
            // A relative path means something only here.
            foreach (var a in args.Take(MostArgs)) w.WriteLine(File.Exists(a) ? Path.GetFullPath(a) : a);
            return true;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { return false; } // it is closing: start anew
    }

    private static async Task Listen(string name, string id, Dispatcher ui)
    {
        while (true)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(id, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync().ConfigureAwait(false);
                using var r = new StreamReader(pipe);
                var args = new List<string>();
                while (args.Count < MostArgs && await r.ReadLineAsync().ConfigureAwait(false) is { } line) args.Add(line);
                await ui.InvokeAsync(() => Open(name, args));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(500).ConfigureAwait(false); }
            catch (TaskCanceledException) { return; } // closing
            catch (Exception e) { Log.Error(name + ": a second start failed", e); }
        }
    }
}

/// <summary>What a program remembers, in %AppData%\NotWin.</summary>
internal static class Remembered
{
    public static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NotWin");

    public static T Load<T>(string name) where T : new()
    {
        try { return System.Text.Json.JsonSerializer.Deserialize<T>(File.ReadAllBytes(Path.Combine(Folder, name + ".json"))) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return new(); }
    }

    public static void Save<T>(string name, T state)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var (path, temp) = (Path.Combine(Folder, name + ".json"), Path.Combine(Folder, name + ".json.tmp"));
            File.WriteAllBytes(temp, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(state));
            File.Move(temp, path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Info($"{name}: could not remember ({e.GetType().Name})"); }
    }
}
