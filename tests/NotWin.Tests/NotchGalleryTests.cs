using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NotWin.Clips;
using NotWin.Core;
using NotWin.Core.Forecast;
using NotWin.Core.Notch;
using NotWin.Core.Shelving;
using NotWin.Forecast;
using NotWin.Media;
using NotWin.Notch;
using NotWin.Notch.Dashboard;
using NotWin.Notch.Dashboard.Tiles;
using NotWin.Power;
using NotWin.Theme;
using NotWin.Timing;
using static NotWin.Tests.WidgetGalleryTests;
using static NotWin.Tests.WidgetSurfaceTests;

namespace NotWin.Tests;

/// <summary>
/// Every notch tile at every size, and every closed state, with sample data (redesign, user 2026-12-23): no text is cut,
/// leaves its tile or runs into other text. With NOTWIN_GALLERY set to a folder each is saved there as a PNG, as in
/// <see cref="WidgetGalleryTests"/>.
/// </summary>
[Collection("WidgetTheme")]
public sealed class NotchGalleryTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "notwin-notch-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Theory]
    [InlineData(false, 1.0)]
    [InlineData(true, 1.0)]
    [InlineData(false, 1.25)]
    [InlineData(true, 1.25)]
    [InlineData(false, 1.5)]
    [InlineData(false, 1.75)]
    [InlineData(false, 2.0)]
    public void EveryTileAndState_TextStaysInsideAndApart(bool light, double scale) => OnSta(() =>
    {
        var output = Environment.GetEnvironmentVariable("NOTWIN_GALLERY");
        if (output is not null) LoadFonts();
        var before = ShellTheme.Light;
        ShellTheme.Apply(new ResourceDictionary(), light);
        var problems = new List<string>();
        void Check(string name, FrameworkElement card, double w, double h)
        {
            var root = new Border { Width = w, Height = h, Child = card, UseLayoutRounding = true }; // the notch window rounds its layout
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Display);
            VisualTreeHelper.SetRootDpi(root, new DpiScale(scale, scale));
            root.Measure(new Size(w, h));
            root.Arrange(new Rect(0, 0, w, h));
            Pump(wait: name.StartsWith("Shelf", StringComparison.Ordinal)); // file sizes are read on another thread
            root.UpdateLayout();
            ReadAloudTests.Check(root, "notch " + name);
            problems.AddRange(Problems(card, w, h, slack: 0.75, one: !name.StartsWith("o", StringComparison.Ordinal)).Select(p => $"{name} at {scale:P0}: {p}"));
            if (output is not null) Save(card, w, h, light, Path.Combine(output, $"{(light ? "light" : "dark")}-{scale * 100:0}-{name}.png"));
        }
        try
        {
            foreach (var (name, tile) in Tiles())
            {
                foreach (var size in TileRules.Sizes(tile.Kind))
                {
                    var (w, h) = TileRules.Cells(size);
                    var card = tile.Build(size);
                    tile.Opened();
                    Check($"{name}-{w}x{h}", card, w * 94 - 10, h * 94 - 10);
                    tile.Closed();
                }
                tile.Dispose();
            }
            foreach (var (name, layer, w, h) in Pills())
            {
                layer.Opacity = 1;
                Check("pill-" + name, new Border
                {
                    Child = layer, CornerRadius = new CornerRadius(h > 40 ? 30 : 17), BorderThickness = new Thickness(1), BorderBrush = DashChrome.Edge,
                    Background = light ? Brushes.White : Brushes.Black,
                }, w, h);
            }
            Overlays(Check);
            Open(Check);
        }
        finally { ShellTheme.Apply(new ResourceDictionary(), before); }
        if (output is not null) File.WriteAllLines(Path.Combine(output, $"problems-{(light ? "light" : "dark")}-{scale * 100:0}.txt"), problems);
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    });

    [Fact]
    public void PlugIn_FillsToTheLevel_AndMusicProgressMovesInPlace() => OnSta(() =>
    {
        var faces = new PillFaces();
        faces.SetPower(true, 50);
        var level = ClockWidgetsTests.Tree(Laid(faces.Power)).OfType<DotCells>().Single();
        Assert.Equal(30, level.Lit);
        faces.EmptyPower();
        var steps = 1;
        while (faces.StepPower()) steps++;
        Assert.Equal((30, 10), (level.Lit, steps)); // a column of three at a time

        var m = Song(true) with { Position = TimeSpan.Zero };
        faces.SetMusic(m);
        var layer = Laid(faces.Music);
        var ring = ClockWidgetsTests.Tree(layer).OfType<DotRingView>().Single();
        var early = ring.Lit;
        faces.SetMusic(m with { Position = TimeSpan.FromSeconds(200) });
        Assert.Same(ring, ClockWidgetsTests.Tree(layer).OfType<DotRingView>().Single()); // a scrolling title is not restarted
        Assert.True(ring.Lit > early);
    });

    // The real window, off screen, through every state. It needs the app's resources, so like the pictures it only runs
    // with NOTWIN_GALLERY set.
    [Fact]
    public void Window_GoesThroughEveryState() => OnSta(() =>
    {
        if (Environment.GetEnvironmentVariable("NOTWIN_GALLERY") is not { } output) return;
        LoadFonts();
        var w = new NotchWindow { Left = -5000, Top = -5000, Width = 800, Height = 360 };
        w.SetClock("20:38");
        w.SetBattery(true, 78, false);
        w.SetMusic(Song(true));
        w.SetTimer(0.5, "12:30", false);
        w.SetOpening("Spotify");
        w.SetPower(true, 64);
        w.SetNotification(new NotchNotification("", "Timer", "Time is up"), null, "timer");
        w.SetOpenContent(new Grid(), 232);
        foreach (var state in new[] { NotchState.Hidden, NotchState.Resting, NotchState.Music, NotchState.Timer, NotchState.Opening, NotchState.Power, NotchState.Notification, NotchState.Open, NotchState.Resting })
        {
            w.ShowState(state);
            if (state == NotchState.Power) w.SetPower(true, 64);
            var until = DateTime.Now.AddMilliseconds(1300); // the power dots take a second
            while (DateTime.Now < until) { Pump(wait: false); Thread.Sleep(15); }
            if (state == NotchState.Hidden) continue;
            var pill = (System.Windows.Controls.Border)w.FindName("Pill");
            Assert.Equal(state is NotchState.Resting or NotchState.Music or NotchState.Timer or NotchState.Opening or NotchState.Power or NotchState.Notification ? 1 : 0,
                pill.Child is Grid g ? g.Children.OfType<System.Windows.Controls.Border>().Count(b => b.Opacity > 0.99) : -1);
            Save(pill, pill.ActualWidth, pill.ActualHeight, false, Path.Combine(output, $"window-{state}.png"));
        }
        w.Close();
    });

    private static FrameworkElement Laid(FrameworkElement e)
    {
        e.Measure(new Size(500, 100));
        e.Arrange(new Rect(0, 0, 500, 100));
        return e;
    }

    // The clipboard list and the notes editor, as the open notch shows them.
    private void Overlays(Action<string, FrameworkElement, double, double> check)
    {
        var tiles = Tiles().Where(t => t.Item1 is "Clipboard" or "Notes").Select(t => t.Item2).ToList();
        foreach (var (tile, open) in new[] { (tiles[0], "Expand"), (tiles[1], "OpenEditor") })
        {
            tile.Build(TileSize.Big);
            tile.GetType().GetMethod(open, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(tile, []);
            check("overlay-" + tile.Kind, _overlay!, 742, 178);
            tile.Dispose();
        }
    }

    // The whole open notch.
    private void Open(Action<string, FrameworkElement, double, double> check)
    {
        for (var page = 0; page < DashboardLayout.Default.Pages.Count; page++)
        {
            var tiles = Tiles().Where(t => t.Item1 is not ("NotesFew" or "TimerLong")).GroupBy(t => t.Item2.Kind).ToDictionary(g => g.Key, g => g.First().Item2);
            var view = new DashboardView(k => tiles.TryGetValue(k, out var t) ? t : new PlaceholderTile(k));
            view.Show(DashboardLayout.Default, page, editing: false);
            view.SetOpen(true);
            check("open-" + page, new Border { Child = view.Root, Background = ShellTheme.Light ? Brushes.White : Brushes.Black }, 770, view.Height);
            view.Dispose();
        }
    }

    private FrameworkElement? _overlay;

    private sealed class Host(NotchGalleryTests test) : IDashboardHost
    {
        public void ShowOverlay(FrameworkElement content, int rows = 2) => test._overlay = content;
        public void CloseOverlay() { }
        public void BeginTyping() { }
        public void EndTyping() { }
        public void Close() { }
        public void ShowPageOf(TileKind kind) { }
    }

    // ---- sample data

    private static MediaSnapshot Song(bool playing) =>
        new(playing, "Copper Sun and the long way home tonight", "Nadi Vale", "x", Picture(400, 400, true))
            { Position = TimeSpan.FromSeconds(102), Duration = TimeSpan.FromSeconds(231), PositionAt = DateTimeOffset.Now };

    private static MediaSessionService Media(MediaSnapshot? now)
    {
        var media = new MediaSessionService(() => Task.FromResult<ISessionManager?>(null));
        if (now is not null) SetPrivate(media, "Current", now);
        return media;
    }

    private WeatherService Weather(string? city, int temp, DateTimeOffset at)
    {
        var weather = new WeatherService(Path.Combine(_dir, "w"));
        if (city is null) return weather;
        SetPrivate(weather, "Place", new WeatherPlace(city, "IN", 28.6, 77.4));
        var kinds = new[] { WeatherKind.PartlyCloudy, WeatherKind.Clear, WeatherKind.Rain, WeatherKind.Storm, WeatherKind.Cloudy };
        SetPrivate(weather, "Current", new WeatherReport(temp, temp + 5, temp - 9, kinds[0], true,
            [.. Enumerable.Range(0, 5).Select(i => new WeatherDay(DateOnly.FromDateTime(DateTime.Today).AddDays(i), temp + 5 - i, temp - 9 + i, kinds[i]))], at));
        return weather;
    }

    private SharedNotes Notes(params string[] items)
    {
        var notes = new SharedNotes(new NotesStore(Path.Combine(_dir, "n" + items.Length)));
        foreach (var n in items) notes.Add(n, null);
        return notes;
    }

    private ShelfTile Shelf(params string[] names)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_dir, "s" + names.Length)).FullName;
        var paths = names.Select(n => Path.Combine(dir, n)).ToArray();
        foreach (var p in paths) File.WriteAllBytes(p, new byte[245_760]);
        var store = new ShelfStore(dir);
        store.Save(paths);
        return new ShelfTile(store);
    }

    private ClipboardTile Clips(string name, Action<Core.Clips.ClipboardHistory> fill)
    {
        var clips = new ClipboardService(Directory.CreateDirectory(Path.Combine(_dir, name)).FullName, watch: false);
        fill(clips.History);
        return new ClipboardTile(clips, () => new Host(this));
    }

    private IEnumerable<(string, ITileView)> Tiles()
    {
        var now = DateTimeOffset.Now;
        yield return ("Timer", new TimerTile(new TimerService(25)));
        yield return ("TimerLong", new TimerTile(new TimerService(120)));
        yield return ("Media", new MediaTile(Media(Song(true))));
        yield return ("MediaPaused", new MediaTile(Media(Song(false))));
        yield return ("MediaNone", new MediaTile(Media(null)));
        yield return ("Clipboard", Clips("c1", h =>
        {
            for (var i = 0; i < 9; i++) h.Add("older " + i);
            h.AddImage("abc", 1920, 1080);
            h.Add("#D71921");
            h.Add("Meet at the north gate at half past six, and bring the hardware samples");
        }));
        yield return ("ClipboardImage", Clips("c2", h => h.AddImage("abc", 3840, 2160)));
        yield return ("ClipboardColor", Clips("c3", h => { h.Add("a"); h.Add("#1B1B1B"); }));
        yield return ("ClipboardEmpty", Clips("c4", _ => { }));
        var notes = Notes("Send the invoice to Studio North", "Book the train for Friday", "Renew the domain", "Water the plants", "Call Dad", "Reply about the lease", "Pick up prints");
        notes.Toggle(notes.Items[6].Id, null);
        yield return ("Notes", new NotesTile(notes, () => new Host(this)));
        var few = Notes("Renew the domain", "Pick up the prints", "Call Dad");
        few.Toggle(few.Items[1].Id, null);
        yield return ("NotesFew", new NotesTile(few, () => new Host(this)));
        yield return ("NotesEmpty", new NotesTile(Notes(), () => new Host(this)));
        yield return ("Weather", new WeatherTile(Weather("London", 18, now), () => { }));
        yield return ("WeatherCold", new WeatherTile(Weather("Ghaziabad Extended Name", -12, now), () => { }));
        yield return ("WeatherStale", new WeatherTile(Weather("Ghaziabad", 31, now.AddHours(-5)), () => { }));
        yield return ("WeatherNone", new WeatherTile(Weather(null, 0, now), () => { }));
        yield return ("Shelf", Shelf("Invoice-December.pdf", "Mockup-final-really-final-version-3.png", "Fonts.zip", "Readme"));
        yield return ("ShelfOne", Shelf("Budget 2027.xlsx"));
        yield return ("ShelfEmpty", Shelf());
        yield return ("AwakeOff", new KeepAwakeTile(new KeepAwakeService()));
        foreach (var k in new[] { TileKind.GrabText, TileKind.Phone, TileKind.Color, TileKind.Snip, TileKind.Draw, TileKind.Settings })
            yield return (k.ToString(), new ToolTile(k, _ => { }));
        var awake = new KeepAwakeService();
        SetPrivate(awake, "On", true);
        yield return ("AwakeOn", new KeepAwakeTile(awake)); // last: disposing the tile leaves the service alone
    }

    private static IEnumerable<(string, Border, double, double)> Pills()
    {
        PillFaces With(Action<PillFaces> set)
        {
            var f = new PillFaces();
            f.SetClock("20:38");
            set(f);
            return f;
        }
        (string, Border, double, double) Rest(string name, int percent, bool charging) =>
            (name, With(f => f.SetBattery(true, percent, charging)).Rest, PillFaces.RestWide, PillFaces.Tall);
        yield return Rest("rest", 78, false);
        yield return Rest("rest-low", 12, false);
        yield return Rest("rest-charging", 100, true);
        yield return ("rest-desktop", With(_ => { }).Rest, PillFaces.RestWide, PillFaces.Tall);
        yield return ("timer", With(f => f.SetTimer(0.67, "24:36", false)).Timer, PillFaces.TimerWide, PillFaces.Tall);
        yield return ("timer-long", With(f => f.SetTimer(0.9, "118:40", false)).Timer, PillFaces.TimerWide, PillFaces.Tall);
        yield return ("opening", With(f => f.SetOpening("Visual Studio Installer Preview")).Opening, PillFaces.OpeningWide, PillFaces.Tall);
        yield return ("power-in", With(f => f.SetPower(true, 78)).Power, PillFaces.PowerWide, PillFaces.Tall);
        yield return ("power-full", With(f => f.SetPower(true, 100)).Power, PillFaces.PowerWide, PillFaces.Tall);
        yield return ("power-out", With(f => f.SetPower(false, 100)).Power, PillFaces.PowerWide, PillFaces.Tall);
        yield return ("music", With(f =>
        {
            f.SetMusic(Song(true) with { Title = "Copper Sun" });
            var sound = new EqualizerModel();
            foreach (var p in new[] { 0.9f, 0.1f, 0.5f, 0.05f, 0.7f, 0.9f, 0.2f, 0.6f }) sound.Step(p);
            f.ShowSound(sound);
        }).Music, PillFaces.MusicWide, PillFaces.Tall);
        yield return ("note", With(f => f.SetNote(new NotchNotification("x", "WhatsApp", "Mira: the hardware samples just landed, can you come and look at them?"), null)).Note, PillFaces.NoteWide, PillFaces.NoteTall);
        yield return ("note-icon", With(f => f.SetNote(new NotchNotification("x", "A very long application name that keeps going on and on", "Time is up"), Picture(40, 40, true), null)).Note, PillFaces.NoteWide, PillFaces.NoteTall);
    }
}
