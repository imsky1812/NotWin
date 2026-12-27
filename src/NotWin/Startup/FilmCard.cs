using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NotWin.Theme;

namespace NotWin.Startup;

/// <summary>
/// The card of NotWin's own window, its updates and its setup: the five intro films as a slideshow, and over their foot a
/// bar that says what is going on, with buttons (user 2026-12-27). Always dark: it stands on a film.
/// </summary>
internal class FilmCard : Border
{
    public const double Wide = 600, Tall = 468;
    protected const double Low = 112;
    private readonly Border _foot, _corner;
    private readonly OpenFilms _films;
    private Border? _bar;

    protected FilmCard(Action close)
    {
        (Width, Height) = (Wide, Tall);
        CornerRadius = new(28);
        using var dark = Look.Dark();
        _films = new OpenFilms();
        _foot = new Border
        {
            Background = Look.Of(0xE6101010), BorderBrush = Look.Edge, BorderThickness = new(1), CornerRadius = new(20), Margin = new(10), Padding = new(8, 10, 8, 8),
            Height = Low, VerticalAlignment = VerticalAlignment.Bottom,
        };
        _corner = new Border
        {
            Width = 30, Height = 30, CornerRadius = new(15), Background = Look.Of(0xB3101010), Margin = new(12), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Child = Look.CloseDot(close, 30),
        };
        Child = new Grid
        {
            Clip = Look.Freeze(new RectangleGeometry(new Rect(0, 0, Wide, Tall), 28, 28)),
            Children = { _films, _foot, _corner, new Border { CornerRadius = new(28), BorderBrush = Look.Of(0x24FFFFFF), BorderThickness = new(1), IsHitTestVisible = false } },
        };
    }

    /// <summary>Whether the red dot is there: not while something runs that must finish.</summary>
    protected bool CanClose { get => _corner.Visibility == Visibility.Visible; set => _corner.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }

    /// <summary>The bar: a title with a small word beside it and the films' steps, what there is to say, and the buttons.</summary>
    protected void Put(string title, TextBlock? state, FrameworkElement? middle, params Chip[] tiles) => Put(title, state, middle, 0, tiles);

    /// <param name="room">How high the middle is; 0: none, or as high as the buttons it stands in for.</param>
    protected void Put(string title, TextBlock? state, FrameworkElement? middle, double room, Chip[] tiles)
    {
        using var dark = Look.Dark();
        var head = Look.Columns("Auto Auto * Auto", Look.Mark(15).Gap(left: 8, right: 9), Look.Words(title, 14, strong: true).Gap(right: 9), state ?? Look.Mono(""), _films.Steps());
        DockPanel.SetDock(head, System.Windows.Controls.Dock.Top);
        var all = new DockPanel { Children = { head } };
        if (tiles.Length > 0)
        {
            var row = new UniformGrid { Rows = 1, Height = 64, Margin = new(0, 8, 0, 0) };
            foreach (var t in tiles) row.Children.Add(t);
            DockPanel.SetDock(row, System.Windows.Controls.Dock.Bottom);
            all.Children.Add(row);
        }
        if (middle is not null) all.Children.Add(middle);
        Fill(all, Low + room);
    }

    protected void Fill(FrameworkElement content, double height)
    {
        _bar = null;
        var from = _foot.Height;
        _foot.Child = content;
        _foot.Height = height;
        if (from != height && Motion.On && IsLoaded)
            _foot.BeginAnimation(HeightProperty, new DoubleAnimation(from, height, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase(), FillBehavior = FillBehavior.Stop });
    }

    /// <summary>Something runs: a bar in the buttons' place. <see cref="Reach"/> moves it.</summary>
    protected void PutProgress(string title, TextBlock state, string says)
    {
        using var dark = Look.Dark();
        var bar = new Border { Height = 6, CornerRadius = new(3), Background = Look.White, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        var track = new Grid { Height = 6, Children = { new Border { CornerRadius = new(3), Background = Look.Of(0x26FFFFFF) }, bar } };
        Put(title, state, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(10, 4, 10, 0), Children = { track, Look.Words(says, 12.5, Look.Dim).Gap(top: 12) } });
        _bar = bar;
    }

    internal const double Track = Wide - 20 - 16 - 2 - 20; // the foot's margins, padding and edges, and the bar's own margins

    protected void Reach(double share)
    {
        if (_bar is not { } bar) return;
        var (from, to) = (bar.ActualWidth, Track * Math.Clamp(share, 0, 1));
        bar.Width = to;
        if (Motion.On && bar.IsLoaded) bar.BeginAnimation(WidthProperty, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase(), FillBehavior = FillBehavior.Stop });
    }

    protected static TextBlock Lines(string text)
    {
        var t = Look.Words(text, 13, Look.Dim);
        t.TextWrapping = TextWrapping.Wrap;
        t.TextTrimming = TextTrimming.None;
        return t;
    }

    /// <param name="meant">The one most people want: filled.</param>
    protected static Chip Tile(string icon, string title, Action act, bool meant = false, Brush? ink = null)
    {
        using var dark = Look.Dark();
        if (meant) ink = Look.Ink;
        var label = Look.Words(title, 12.5, ink, true).Gap(top: 7);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var c = new Chip
        {
            Radius = new(14), Margin = new(2, 0, 2, 0), Rest = meant ? Look.Text : Look.Of(0x12FFFFFF), Over = meant ? Look.White : Look.Of(0x26FFFFFF),
            Content = new StackPanel { Children = { Look.Icon(icon, 18, ink), label } },
        };
        AutomationProperties.SetName(c, title);
        c.Click += (_, _) => act();
        return c;
    }
}

/// <summary>
/// The five intro films, one after another and round again, without sound. They are one file (build/make-films.ps1), so
/// they change softly and only one thing plays. A still stands in until it runs, where Windows has no player for it, and
/// where animations are off.
/// </summary>
internal sealed class OpenFilms : Grid
{
    /// <summary>Where each film begins, in seconds, and the end: as make-films.ps1 prints them.</summary>
    internal static readonly double[] Starts = [0, 13.1, 25.6, 39.1, 52.6, 66];
    private static readonly string[] Names = ["Widgets", "Notch", "Dock", "Search", "Theme"];

    internal static string File => System.IO.Path.Combine(AppContext.BaseDirectory, "Startup", "Films", "intro.mp4");

    private const double StepWide = 26;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private Border[] _fills = [];
    private readonly Image _still;
    internal MediaElement? Player { get; private set; }

    public OpenFilms()
    {
        IsHitTestVisible = false;
        Background = Look.Black;
        Children.Add(_still = new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/NotWin;component/Startup/Films/intro.jpg")), Stretch = Stretch.Fill });
        _tick.Tick += (_, _) => Fill();
        Loaded += (_, _) => Start();
        Unloaded += (_, _) => Stop();
        Dispatcher.ShutdownStarted += Ending; // then nothing is unloaded any more
    }

    private void Ending(object? sender, EventArgs e) => Stop();

    private void Start()
    {
        if (Player is not null || !Motion.On || !System.IO.File.Exists(File)) return;
        var p = Player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, IsMuted = true, Stretch = Stretch.Fill, ScrubbingEnabled = false, Source = new Uri(File) };
        p.MediaEnded += (_, _) => { p.Position = TimeSpan.Zero; p.Play(); };
        p.MediaFailed += (_, e) => { Log.Error("the intro films do not play", e.ErrorException); Stop(); };
        Children.Add(p);
        Draw(true);
        p.Play();
        _tick.Start();
    }

    private void Stop()
    {
        _tick.Stop();
        if (Player is not { } p) return;
        Player = null;
        p.Close();
        Children.Remove(p);
        _still.Visibility = Visibility.Visible;
        Draw(false);
        Fill();
    }

    // NotWin draws without the graphics card (App.OnStartup: less memory), but a film that way takes a whole processor
    // core. The card draws while films play, and only then. Counted: one card can open as another closes.
    private static readonly Lock Gate = new();
    private static int s_playing;
    private static RenderMode s_before;

    private static void Draw(bool playing)
    {
        lock (Gate)
        {
            if (playing && s_playing++ == 0)
            {
                s_before = RenderOptions.ProcessRenderMode;
                RenderOptions.ProcessRenderMode = RenderMode.Default;
            }
            else if (!playing && --s_playing == 0) RenderOptions.ProcessRenderMode = s_before;
        }
    }

    /// <summary>One bar for each film, filling while it plays; a click goes to that film.</summary>
    public FrameworkElement Steps()
    {
        _fills = [.. Names.Select(_ => new Border { Height = 3, CornerRadius = new(1.5), Background = Look.White, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 })];
        var row = Look.Row([.. Names.Select((n, i) =>
        {
            var bar = new Grid { Width = StepWide, Height = 3, Children = { new Border { CornerRadius = new(1.5), Background = Look.Of(0x40FFFFFF) }, _fills[i] } };
            var c = new Chip { Width = StepWide + 6, Height = 20, Radius = new(6), Over = Look.Clear, Content = bar, ToolTip = n };
            AutomationProperties.SetName(c, n + " film");
            c.Click += (_, _) => GoTo(i);
            return c;
        })]);
        Fill();
        return row.Gap(right: 4);
    }

    internal void GoTo(int film)
    {
        if (Player is not { } p) return;
        p.Position = TimeSpan.FromSeconds(Starts[film] + (film > 0 ? 0.5 : 0)); // past the change from the one before
        Fill();
    }

    private void Fill()
    {
        var at = Player?.Position.TotalSeconds ?? 0;
        if (at > 0.3) _still.Visibility = Visibility.Hidden; // the film is seen by now: do not draw both every time
        for (var i = 0; i < _fills.Length; i++) _fills[i].Width = StepWide * Share(i, at);
    }

    /// <summary>How much of a film has played at that second.</summary>
    internal static double Share(int film, double at) => Math.Clamp((at - Starts[film]) / (Starts[film + 1] - Starts[film]), 0, 1);
}
