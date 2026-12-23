using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NotWin.Alarms;
using NotWin.Core;
using NotWin.Core.Alarms;
using NotWin.Core.Forecast;
using NotWin.Core.GoogleCalendar;
using NotWin.Core.Launcher;
using NotWin.Core.Widgets;
using NotWin.Dock;
using NotWin.Forecast;
using NotWin.GoogleCalendar;
using NotWin.Media;
using NotWin.Notch;
using NotWin.Notch.Dashboard;
using NotWin.Timing;
using NotWin.Widgets;
using static NotWin.Tests.ClockWidgetsTests;
using static NotWin.Tests.WidgetSurfaceTests;

namespace NotWin.Tests;

/// <summary>
/// Every widget at every size with sample data (redesign, user 2026-12-22): no text runs out of its tile or into other
/// text. With NOTWIN_GALLERY set to a folder it also loads the shell's own fonts and saves each tile there as a PNG,
/// dark and light, to look at. Run it alone then: the fonts need the process's one Application.
/// </summary>
[Collection("WidgetTheme")]
public sealed class WidgetGalleryTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "notwin-gallery-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Theory]
    // Dots snap to whole pixels, so their width depends on the display's scale (GitHub's 100% found what 125% hid).
    [InlineData(false, 1.0)]
    [InlineData(true, 1.0)]
    [InlineData(false, 1.25)]
    [InlineData(true, 1.25)]
    [InlineData(false, 1.5)]
    [InlineData(false, 2.0)]
    public void EveryFace_TextStaysInsideAndApart(bool light, double scale) => OnSta(() =>
    {
        var output = Environment.GetEnvironmentVariable("NOTWIN_GALLERY");
        if (output is not null) LoadFonts();
        var before = WidgetTheme.Light;
        WidgetTheme.Apply(light);
        var problems = new List<string>();
        try
        {
            foreach (var (name, widget, config) in Widgets())
            {
                widget.Configure(config);
                foreach (var size in WidgetRules.Sizes(widget.Kind))
                {
                    var placement = new WidgetPlacement(widget.Kind, size, 0, 0, "", config);
                    var card = WidgetCard.Wrap(widget.Build(size), widget.Surface, WidgetRules.IsRound(placement), size, widget.Bare);
                    var root = WidgetRoots.Fill(null, card, size, 1); // exactly as on the desktop
                    VisualTreeHelper.SetRootDpi(root, new DpiScale(scale, scale));
                    root.Measure(new Size(root.Width, root.Height));
                    root.Arrange(new Rect(0, 0, root.Width, root.Height));
                    Pump();
                    root.UpdateLayout();
                    ReadAloudTests.Check(card, $"{name} {size.W}x{size.H}");
                    problems.AddRange(Problems(card, size.PxW, size.PxH).Select(p => $"{name} {size.W}x{size.H} at {scale:P0}: {p}"));
                    if (output is not null) Save(card, size.PxW, size.PxH, light, Path.Combine(output, $"{(light ? "light" : "dark")}-{name}-{size.W}x{size.H}.png"));
                }
                widget.Dispose();
            }
        }
        finally { WidgetTheme.Apply(before); }
        if (output is not null) File.WriteAllLines(Path.Combine(output, $"problems-{(light ? "light" : "dark")}.txt"), problems);
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    });

    private static readonly object OneApplication = new();

    /// <summary>The shell's own fonts, for pictures that look like the desktop.</summary>
    internal static void LoadFonts()
    {
        if (Environment.GetEnvironmentVariable("NOTWIN_ACCENT") is { Length: > 0 } accent) Theme.Accent.Use(accent); // to look at the pictures in another colour
        lock (OneApplication) // test classes run at the same time, and a process has only one
        if (Application.Current is null)
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }.Resources.MergedDictionaries.Add(
                new ResourceDictionary { Source = new Uri("pack://application:,,,/NotWin;component/Theme/Tokens.xaml") });
    }

    // Runs what the faces queued on the dispatcher (file details, icons).
    internal static void Pump(bool wait = true)
    {
        if (wait) Thread.Sleep(30);
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
    }

    internal static IEnumerable<string> Problems(FrameworkElement card, double w, double h, double slack = 0.1, bool one = true)
    {
        if (Math.Abs(card.ActualWidth - w) > slack || Math.Abs(card.ActualHeight - h) > slack)
            yield return $"the card is {card.ActualWidth:0.#}x{card.ActualHeight:0.#}, its tile {w}x{h}";
        // A face is drawn in tile pixels: it must lie exactly on its card.
        foreach (var face in Tree(card).OfType<Face>().Where(f => Up(f, card).OfType<Face>().Count() == 1 && one)) // not the rows on it
        {
            var at = face.TransformToAncestor(card).Transform(new Point(0, 0));
            if (Math.Abs(at.X) > slack || Math.Abs(at.Y) > slack) yield return $"the face is {at.X:0.#},{at.Y:0.#} off its card";
        }
        var inks = new List<(string Text, Rect Ink)>();
        foreach (var e in Tree(card).OfType<FrameworkElement>())
        {
            var (text, ink) = e switch
            {
                TextBlock { Text.Length: > 0 } t => (t.Text, Ink(t)),
                DotMatrix { Text.Length: > 0 } d => (d.Text, new Rect(0, 0, d.ActualWidth, d.ActualHeight)),
                _ => ("", Rect.Empty),
            };
            if (text.Length == 0) continue;
            if (Clipped(e, card)) yield return $"\"{text}\" is cut off";
            ink = e.TransformToAncestor(card).TransformBounds(ink);
            if (Up(e, card).OfType<ScrollViewer>().FirstOrDefault() is { } list
                && !list.TransformToAncestor(card).TransformBounds(new Rect(list.RenderSize)).IntersectsWith(ink)) continue; // scrolled out of view
            var edge = card is Border { Background: not null } ? 6 : 0; // the clock has no card and starts at its tile's edge
            if (ink.Left < edge || ink.Right > w - edge || ink.Top < 4 || ink.Bottom > h - 4) yield return $"\"{text}\" leaves the tile ({ink.Left:0},{ink.Top:0})-({ink.Right:0},{ink.Bottom:0})";
            foreach (var (other, at) in inks)
            {
                var both = Rect.Intersect(at, ink);
                if (!both.IsEmpty && both.Width > 1 && both.Height > 1.5) yield return $"\"{text}\" runs into \"{other}\"";
            }
            inks.Add((text, ink));
        }
    }

    // The element and its parents, up to the card.
    private static IEnumerable<DependencyObject> Up(DependencyObject e, DependencyObject card)
    {
        for (DependencyObject? d = e; d is not null && d != card; d = VisualTreeHelper.GetParent(d)) yield return d;
    }

    // From the top of the first line's capitals to the last baseline. WPF's BaselineOffset is the LAST line's.
    private static Rect Ink(TextBlock t)
    {
        var line = double.IsNaN(t.LineHeight) ? t.FontFamily.LineSpacing * t.FontSize : t.LineHeight;
        var lines = Math.Max(1, (int)Math.Round(t.ActualHeight / line));
        var top = t.BaselineOffset - (lines - 1) * line - t.FontSize * 0.68;
        return new Rect(0, top, t.ActualWidth, Math.Max(1, t.BaselineOffset - top));
    }

    // A parent too small for its content cuts it off without moving it.
    private static bool Clipped(FrameworkElement e, DependencyObject card)
    {
        for (DependencyObject? d = e; d is not null && d != card; d = VisualTreeHelper.GetParent(d))
            if (d is FrameworkElement f && System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(f) is { } clip
                && !new Rect(clip.Bounds.X - 2, clip.Bounds.Y - 2, clip.Bounds.Width + 4, clip.Bounds.Height + 4).Contains(new Rect(0, 0, f.ActualWidth, f.ActualHeight))) return true;
        return false;
    }

    internal static void Save(FrameworkElement card, double w, double h, bool light, string path)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(light ? Color.FromRgb(0xE3, 0xE3, 0xE6) : Color.FromRgb(0x10, 0x10, 0x10)), null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(card) { Stretch = Stretch.None }, null, new Rect(0, 0, w, h));
        }
        var bitmap = new RenderTargetBitmap((int)(w * 2), (int)(h * 2), 192, 192, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using var file = File.Create(path);
        png.Save(file);
    }

    // ---- sample data

    internal static void SetPrivate(object o, string property, object? value) =>
        o.GetType().GetProperty(property)!.GetSetMethod(true)!.Invoke(o, [value]);

    internal static BitmapSource Picture(int w, int h, bool warm)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(warm ? Brushes.IndianRed : Brushes.LightSlateGray, null, new Rect(0, 0, w, h));
            dc.DrawEllipse(warm ? Brushes.Goldenrod : Brushes.Gainsboro, null, new Point(w * 0.7, h * 0.32), w * 0.3, w * 0.3);
            dc.DrawRectangle(Brushes.DarkSlateGray, null, new Rect(0, h * 0.62, w, h * 0.38));
        }
        var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        b.Freeze();
        return b;
    }

    private IEnumerable<(string Name, IDesktopWidget Widget, WidgetConfig? Config)> Widgets()
    {
        DateTime Now() => new(2026, 12, 22, 10, 42, 27);
        var now = DateTimeOffset.Now;
        var place = new WeatherPlace("London", "GB", 51.5, -0.1);
        var weather = new WeatherService(_dir);
        SetPrivate(weather, "Place", place);
        var kinds = new[] { WeatherKind.PartlyCloudy, WeatherKind.Clear, WeatherKind.Rain, WeatherKind.Storm, WeatherKind.Cloudy };
        SetPrivate(weather, "Current", new WeatherReport(18, 23, 9, WeatherKind.PartlyCloudy, true,
            [.. new[] { (23, 9), (24, 11), (19, 12), (17, 8), (21, 7) }.Select((d, i) => new WeatherDay(DateOnly.FromDateTime(DateTime.Today).AddDays(i), d.Item1, d.Item2, kinds[i]))], now));
        var calendar = new GoogleCalendarService(_dir);
        SetPrivate(calendar, "Status", CalendarStatus.SignedIn);
        SetPrivate(calendar, "Events", new List<CalEvent>
        {
            new("Design review with the hardware team", now.AddMinutes(25), now.AddMinutes(85), false, "Meet", "https://www.google.com/calendar/event?eid=a"),
            new("Lunch with Mira", now.AddMinutes(130), now.AddMinutes(190), false, "Corner Cafe"),
            new("Call the bank", now.AddMinutes(170), now.AddMinutes(200), false),
            new("Train to York", now.AddDays(2), now.AddDays(2).AddHours(4), false, "Kings Cross"),
        });
        var zone = new WidgetConfig(Choice: "Tokyo Standard Time");

        yield return ("Clock", new ClockWidget(Now), null);
        yield return ("Timer", new TimerWidget(new TimerService(25)), null);
        yield return ("Calendar", new CalendarWidget(calendar), null);
        yield return ("CalendarSignedOut", new CalendarWidget(null, () => true), null);
        yield return ("Agenda", new AgendaWidget(calendar), null);
        yield return ("AgendaSignedOut", new AgendaWidget(null), null);
        yield return ("Weather", new WeatherWidget(weather), null);
        yield return ("Glance", new GlanceWidget(Now, weather, calendar), null);
        yield return ("Analog", new AnalogClockWidget(Now), new WidgetConfig(Choice: "light"));
        yield return ("AnalogDark", new AnalogClockWidget(Now), new WidgetConfig(Choice: "dark"));
        yield return ("World", new WorldClockWidget(() => new DateTime(2026, 12, 22, 5, 12, 0, DateTimeKind.Utc)), zone);
        yield return ("Stacked", new StackedClockWidget(Now), null);
        yield return ("Life", new LifeInDotsWidget(Now), null);
        yield return ("Sun", new SunCompassWidget(() => place, _ => { }, _ => { }, () => new DateTime(2026, 12, 22, 8, 0, 0, DateTimeKind.Utc)), null);
        yield return ("SunDown", new SunCompassWidget(() => place, _ => { }, _ => { }, () => new DateTime(2026, 12, 22, 20, 0, 0, DateTimeKind.Utc)), null);

        var clock = TimeSpan.Zero;
        var stopwatch = new StopwatchWidget(() => clock);
        stopwatch.Build(new WidgetSize(1, 1));
        stopwatch.Click();
        clock = TimeSpan.FromSeconds(83.4);
        yield return ("Stopwatch", stopwatch, null);
        var pausedClock = TimeSpan.Zero;
        var paused = new StopwatchWidget(() => pausedClock);
        paused.Build(new WidgetSize(1, 1));
        paused.Click();
        pausedClock = TimeSpan.FromSeconds(4);
        paused.Click();
        yield return ("StopwatchPaused", paused, null);

        var alarms = new AlarmService(new AlarmStore(_dir), () => DateTime.Now);
        var at = DateTime.Now.AddHours(9);
        alarms.Set([new Alarm("a", at.Hour, at.Minute, 0b0111110, true), new Alarm("b", 9, 30, 0, false)]);
        yield return ("Alarm", new AlarmWidget(alarms), null);

        var notes = new SharedNotes(new NotesStore(_dir));
        foreach (var n in new[] { "Send the invoice to Studio North", "Book the train for Friday", "Renew the domain", "Pick up the prints", "Water the plants", "Call Dad", "Reply to the landlord about the lease" }) notes.Add(n, null);
        notes.Toggle(notes.Items[3].Id, null);
        yield return ("Notes", new NotesWidget(notes), null);
        yield return ("NotesEmpty", new NotesWidget(new SharedNotes(new NotesStore(Path.Combine(_dir, "none")))), null);

        yield return ("Battery", new BatteryWidget(new Batteries(
            new("laptop", "This PC", "laptop", 78, false, true), new("h", "Ear (2)", "head", 64, false, false), new("m", "MX Master 3S", "mouse", 12, false, false)), minutesLeft: () => 250), null);
        yield return ("BatteryCharging", new BatteryWidget(new Batteries(new BatteryDevice("laptop", "This PC", "laptop", 100, true, true)), minutesLeft: () => null), null);
        yield return ("BatteryNoLevel", new BatteryWidget(new Batteries(new BatteryDevice("s", "Living room speaker", "speaker", null, false, false)), minutesLeft: () => null), null);

        yield return ("Meters", Meters(37, 47, 511), null);
        yield return ("MetersHot", Meters(100, 95, 88_000), null);

        var day = new DateTime(2026, 12, 22, 21, 0, 0);
        var minutes = new[] { 310, 420, 250, 340, 480, 200, 222 };
        ScreenTimeStore.Save(_dir, minutes.Select((m, i) => (day.AddDays(i - 6).ToString("yyyy-MM-dd"), m)).ToDictionary(p => p.Item1, p => p.m));
        yield return ("ScreenTime", new ScreenTimeWidget(new ScreenTimeTracker(_dir, () => day, () => TimeSpan.Zero)), null);

        yield return ("ToggleOn", new ToggleWidget(_ => new Toggle(ToggleState.On), _ => { }), new WidgetConfig(Choice: "wifi"));
        yield return ("ToggleOff", new ToggleWidget(_ => new Toggle(ToggleState.Off), _ => { }), new WidgetConfig(Choice: "bluetooth"));
        yield return ("ToggleBlocked", new ToggleWidget(_ => new Toggle(ToggleState.Blocked), _ => { }), new WidgetConfig(Choice: "camera"));

        var media = new MediaSessionService(() => Task.FromResult<ISessionManager?>(null));
        yield return ("MediaNone", new MediaWidget(media), null);
        var playing = new MediaSessionService(() => Task.FromResult<ISessionManager?>(null));
        SetPrivate(playing, "Current", new MediaSnapshot(true, "Copper Sun and the long way home tonight", "Nadi Vale", "x", Picture(400, 400, true))
            { Position = TimeSpan.FromSeconds(102), Duration = TimeSpan.FromSeconds(231), PositionAt = DateTimeOffset.Now });
        yield return ("Media", new MediaWidget(playing), null);

        var store = new PhotoStore(Path.Combine(_dir, "frames"));
        var names = new List<string>();
        Directory.CreateDirectory(Path.Combine(_dir, "frames", "f1"));
        for (var i = 0; i < 5; i++)
        {
            var name = $"{i:x8}.jpg";
            var path = Path.Combine(_dir, "frames", "f1", name);
            var jpg = new JpegBitmapEncoder { Frames = { BitmapFrame.Create(Picture(600, 600, false)) } };
            using (var f = File.Create(path)) jpg.Save(f);
            File.SetLastWriteTime(path, new DateTime(2026, 11, 14));
            names.Add(name);
        }
        yield return ("Photo", new PhotoFrameWidget("f1", null, store, _ => { }), new WidgetConfig("square", names));
        yield return ("PhotoCircle", new PhotoFrameWidget("f1", null, store, _ => { }), new WidgetConfig("circle", names));
        yield return ("PhotoEmpty", new PhotoFrameWidget("f2", null, store, _ => { }), new WidgetConfig("square"));

        var apps = Enumerable.Range(0, 8).Select(i => new LaunchItem($"app{i}", $"App {i}", LaunchKind.App, "x", [])).ToList();
        var icons = new AppIconCache((_, _) => Picture(48, 48, true), () => 0);
        var folder = new WidgetConfig(Apps: apps.Select(a => a.Id).ToList(), Title: "Work");
        yield return ("Folder", new FolderWidget("d", folder, () => apps, id => apps.Find(a => a.Id == id), icons, _ => { }), folder);
        foreach (var n in new[] { 1, 2, 3, 5 })
        {
            var few = new WidgetConfig(Apps: apps.Take(n).Select(a => a.Id).ToList(), Title: "Docs");
            yield return ($"Folder{n}", new FolderWidget("d", few, () => apps, id => apps.Find(a => a.Id == id), icons, _ => { }), few);
        }
        yield return ("FolderEmpty", new FolderWidget("d", null, () => apps, _ => null, icons, _ => { }), null);

        IReadOnlyList<string> links = [];
        foreach (var n in new[] { "News", "Wikipedia", "Maps", "Docs", "Radio", "Weather", "Mail" }) links = Bookmarks.Add(links, n, $"https://{n}.invalid");
        var favicons = new FaviconCache(_dir);
        var known = (Dictionary<string, ImageSource?>)typeof(FaviconCache).GetField("_mem", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(favicons)!;
        foreach (var b in Bookmarks.Parse(links)) known[Bookmarks.Host(b.Url)] = null; // nothing goes online
        yield return ("Bookmarks", new BookmarksWidget(null, favicons, _ => { }, _ => { }), new WidgetConfig(Links: links));

        var files = new List<string>();
        foreach (var n in new[] { "Invoice-December.pdf", "Mockup-final-really-final-version-3.png", "Budget 2027.xlsx", "Fonts.zip", "Readme" })
        {
            files.Add(Path.Combine(_dir, n));
            File.WriteAllText(files[^1], "");
        }
        yield return ("Files", new FilesWidget(null, icons, _ => { }, _ => { }, () => null, () => null), new WidgetConfig(Paths: files));

        var snake = new SnakeWidget(new SnakeKeyGate(), 31, _ => { });
        yield return ("Snake", snake, null);
        yield return ("SnakePlaying", PlayingSnake(), null);

        var ttt = new TicTacToeWidget(() => new GameScore(3, 2, 1), _ => { });
        Load(ttt, "X.O.X...O");
        yield return ("TicTacToe", ttt, null);
        var won = new TicTacToeWidget(() => new GameScore(14, 2, 10), _ => { });
        Load(won, "XOO.X.O.X");
        yield return ("TicTacToeWon", won, null);
    }

    private static void Load(TicTacToeWidget w, string cells) =>
        ((TicTacToe)typeof(TicTacToeWidget).GetField("_game", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(w)!).Load(cells);

    // A long snake mid-game, set straight into the game after each Build (a new size restarts it).
    private sealed class PlayingSnakeWidget : IDesktopWidget
    {
        private readonly SnakeWidget _w = new(new SnakeKeyGate(), 31, _ => { });
        public WidgetKind Kind => WidgetKind.Snake;
        public FrameworkElement Build(WidgetSize size)
        {
            var root = _w.Build(size);
            var game = typeof(SnakeWidget).GetField("_game", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_w)!;
            var body = (List<(int, int)>)game.GetType().GetField("_body", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(game)!;
            body.Clear();
            for (var y = 4; y <= 8; y++) body.Add((9, y));
            for (var x = 8; x >= 5; x--) body.Add((x, 8));
            for (var y = 7; y >= 5; y--) body.Add((5, y));
            for (var x = 4; x >= 2; x--) body.Add((x, 5));
            SetPrivate(game, "Food", (9, 1));
            SetPrivate(game, "Score", 14);
            SetPrivate(game, "State", SnakeState.Play);
            typeof(SnakeWidget).GetMethod("Draw", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_w, []);
            return root;
        }
        public void Dispose() => _w.Dispose();
    }

    private static PlayingSnakeWidget PlayingSnake() => new();

    private static SystemMetersWidget Meters(int cpu, int ram, long kb)
    {
        var history = new[] { 20, 30, 25, 48, 36, 60, 52, 40, 22, 35, 61, 88, 74, 50, 38, 27, 33, 46, 39, 24, 30, 36, 51, 42, 30, 28, 44, 37, 40, cpu };
        ulong idle = 0, busy = 0;
        var i = 0;
        var w = new SystemMetersWidget(() => new MeterSampler(() =>
        {
            var c = (ulong)history[Math.Min(i, history.Length - 1)];
            if (i > 0) (idle, busy) = (idle + (100 - c), busy + c);
            var r = new MeterReading((idle, idle, busy), ram, new Dictionary<string, (long, long)> { ["eth"] = (i * kb * 2048, i * kb * 50) }, TimeSpan.FromSeconds(i * 2));
            i++;
            return r;
        }));
        w.Build(new WidgetSize(2, 1));
        for (var k = 0; k < 32; k++) w.SampleNow();
        return w;
    }

    private sealed class Batteries(params BatteryDevice[] devices) : IBatterySource
    {
        public IReadOnlyList<BatteryDevice> Devices => devices;
        public event Action? Changed { add { } remove { } }
    }

    private sealed class Toggle(ToggleState state) : IToggleBackend
    {
        public event Action? Changed { add { } remove { } }
        public string SettingsUri => "ms-settings:fake";
        public Task<ToggleState> ReadAsync() => Task.FromResult(state);
        public Task FlipAsync() => Task.CompletedTask;
        public void Dispose() { }
    }
}
