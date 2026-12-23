using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NotWin.Core.Notch;
using NotWin.Media;
using NotWin.Notch.Dashboard;
using NotWin.Widgets;

namespace NotWin.Notch;

/// <summary>
/// What the closed notch shows in each state (redesign 2026-12-23), drawn on <see cref="Face"/>s like the tiles and the
/// desktop widgets: dot-matrix numbers, dot tracks and mono labels, red only for "now". One layer per state; the
/// window fades between them. Everything shown is kept, so a change of theme redraws it. Nothing moves by itself: the
/// window calls the steps while a state is visible.
/// </summary>
internal sealed class PillFaces
{
    public const double Tall = 34, NoteTall = 64;
    public const double RestWide = 196, MusicWide = 340, TimerWide = 270, OpeningWide = 300, PowerWide = 300, NoteWide = 420, LevelWide = 252, LevelTall = Tall;
    private const double TrackWide = 210;

    private string _clock = "";
    private (bool Has, int Percent, bool Charging) _battery;
    private (double Fraction, string Text, bool Flash) _timer = (0, "", false);
    private string _opening = "";
    private (bool Charging, int Percent) _power;
    private MediaSnapshot _music = MediaSnapshot.None;
    private (NotchNotification? Note, ImageSource? Icon, string? IconName) _note;

    private LevelCard _card = new(LevelKind.Volume, 0);

    private DotTrackView? _track;
    private DotMatrix? _digits;
    private DotChase? _chase;
    private DotCells? _level;
    private FrameworkElement? _powerIcon;
    private DotRingView? _progress;
    private DotWave? _wave;
    private TextBlock? _titles;
    private readonly TranslateTransform _shift = new();
    private bool _scrolling;

    public PillFaces() => Redraw();

    public Border Rest { get; } = new();
    public Border Timer { get; } = new() { Opacity = 0 };
    public Border Opening { get; } = new() { Opacity = 0 };
    public Border Power { get; } = new() { Opacity = 0 };
    public Border Music { get; } = new() { Opacity = 0 };
    public Border Note { get; } = new() { Opacity = 0 };

    public Border Level { get; } = new() { Opacity = 0 };

    public IReadOnlyList<Border> Layers => [Rest, Timer, Opening, Power, Music, Note, Level];

    /// <summary>Draws everything again (start, light / dark).</summary>
    public void Redraw()
    {
        DrawRest();
        DrawTimer();
        DrawOpening();
        DrawPower();
        DrawMusic();
        DrawNote();
        DrawLevel();
    }

    // Dots are whole device pixels, so their height differs a little per display scale: centred, not placed by their top.
    private static T Middle<T>(Face f, T e, double x, At at = At.Start) where T : FrameworkElement
    {
        e.VerticalAlignment = VerticalAlignment.Center;
        f.Put(new Grid { Height = f.Height, Children = { e } }, x, 0, at);
        return e;
    }

    private static DotMatrix Digits(string text, double dot, double gap, Brush? fill = null) =>
        new() { Text = text, Dot = dot, Gap = gap, Fill = fill ?? DashChrome.Text, ColonFill = DashChrome.Accent };

    // ---- resting: the time in dots, the battery

    public void SetClock(string hhmm)
    {
        if (_clock == hhmm) return;
        _clock = hhmm;
        DrawRest();
    }

    public void SetBattery(bool has, int percent, bool charging)
    {
        var next = (has, Math.Clamp(percent, 0, 100), charging);
        if (_battery == next) return;
        _battery = next;
        DrawRest();
    }

    private void DrawRest()
    {
        var f = Face.Pill(RestWide, Tall);
        Middle(f, Digits(_clock, 1.8, 0.65), 16);
        if (_battery.Has)
        {
            var (_, percent, charging) = _battery;
            var low = percent < 20 && !charging;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            if (charging)
            {
                var bolt = TileChrome.Icon("bolt", 13, DashChrome.Green, DashChrome.Green);
                bolt.Margin = new Thickness(0, 0, 5, 0);
                bolt.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(bolt);
            }
            row.Children.Add(new DotCells
            {
                Columns = 5, Rows = 2, Lit = (int)Math.Ceiling(percent / 10.0), On = charging ? DashChrome.Green : low ? DashChrome.RedText : DashChrome.Text,
                Off = DashChrome.Unlit, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
            });
            row.Children.Add(new TextBlock
            {
                Text = percent.ToString(CultureInfo.InvariantCulture), FontFamily = DashChrome.Mono, FontSize = 12,
                Foreground = low ? DashChrome.RedText : DashChrome.Text, VerticalAlignment = VerticalAlignment.Center,
            });
            Middle(f, row, 182, At.End);
        }
        Rest.Child = f;
    }

    // ---- timer: a track around the whole pill empties

    public void SetTimer(double fraction, string text, bool flash)
    {
        var redraw = text.Length != _timer.Text.Length;
        _timer = (fraction, text, flash);
        if (redraw) DrawTimer();
        else ShowTimer();
    }

    private void DrawTimer()
    {
        var f = Face.Pill(TimerWide, Tall);
        _track = f.Track(3.5, 3.5, 263, 27, 13.5, 96, 1.8);
        f.Label("Timer", 22, 20.6, size: 10);
        _digits = Middle(f, Digits(_timer.Text, 1.6, 0.45), 248, At.End);
        ShowTimer();
        Timer.Child = f;
    }

    private void ShowTimer()
    {
        var all = _timer.Flash ? DashChrome.Accent : null;
        _track!.Show((int)Math.Ceiling(_timer.Fraction * _track.Count - 1e-6), all);
        _digits!.Text = _timer.Text;
        _digits.Fill = all ?? DashChrome.Text;
    }

    // ---- opening an app

    public void SetOpening(string name)
    {
        _opening = name;
        DrawOpening();
    }

    private void DrawOpening()
    {
        var f = Face.Pill(OpeningWide, Tall);
        f.Label("Opening", 18, 20.6, size: 10);
        f.Text(_opening, 72, 21.3, 12.5, FontWeights.Medium, max: 152);
        _chase = f.Put(new DotChase { On = DashChrome.Text, Off = DashChrome.Unlit, Head = DashChrome.Accent, Height = Tall }, 233, 0);
        Opening.Child = f;
    }

    /// <summary>Moves the opening dots on by one.</summary>
    public void StepOpening() => _chase?.Step();

    // ---- plugged in / unplugged

    public void SetPower(bool charging, int percent)
    {
        _power = (charging, Math.Clamp(percent, 0, 100));
        DrawPower();
    }

    private int PowerDots => (int)Math.Ceiling(_power.Percent * DotCells.Power / 100.0);

    private void DrawPower()
    {
        var (charging, percent) = _power;
        var f = Face.Pill(PowerWide, Tall);
        var ink = charging ? DashChrome.Green : DashChrome.Text;
        _powerIcon = charging ? f.Icon("bolt", 14, 9.5, 15, ink, ink) : f.Icon("laptop", 14, 9.5, 15);
        f.Text(!charging ? "On battery" : percent >= 100 ? "Charged" : "Charging", 36, 21.3, 12.5, FontWeights.Medium, max: 72);
        _level = Middle(f, new DotCells { Columns = 20, Rows = 3, Gap = 2.3, Lit = PowerDots, On = ink, Off = DashChrome.Unlit }, 112);
        Middle(f, Digits($"{percent}%", 1.6, 0.45), 284, At.End);
        Power.Child = f;
    }

    /// <summary>Plugging in fills the dots from empty, a column at a time: start here, then <see cref="StepPower"/>.</summary>
    public void EmptyPower() => _level!.Lit = 0;

    /// <summary>Lights the next column; false when the level is reached.</summary>
    public bool StepPower()
    {
        _level!.Lit = Math.Min(PowerDots, _level.Lit + _level.Rows);
        return _level.Lit < PowerDots;
    }

    /// <summary>The bolt pulses while the charging card shows.</summary>
    public void Pulse(bool on)
    {
        if (!on) _level!.Lit = PowerDots;
        _powerIcon!.BeginAnimation(UIElement.OpacityProperty, !on ? null : new DoubleAnimation(1, 0.35, new Duration(TimeSpan.FromMilliseconds(600)))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
        });
    }

    // ---- music: the cover inside a progress ring, title and artist, the live sound

    public void SetMusic(MediaSnapshot m)
    {
        var same = m.Title == _music.Title && m.Artist == _music.Artist && ReferenceEquals(m.Art, _music.Art);
        _music = m;
        if (same) StepMusic(); // only the time moved: a long title keeps scrolling
        else DrawMusic();
    }

    private int MusicDots => MediaProgress.Dots(
        MediaProgress.Position(_music.Position, _music.Duration, _music.PositionAt, _music.Playing, DateTimeOffset.Now), _music.Duration, 24);

    private void DrawMusic()
    {
        var f = Face.Pill(MusicWide, Tall);
        f.Circle(17, 17, 9.5, _music.Art is null ? DashChrome.Disc : new ImageBrush(_music.Art) { Stretch = Stretch.UniformToFill });
        _progress = f.Ring(17, 17, 12.8, 24, 1.6, MusicDots);
        var clip = f.Put(new Canvas { Width = TrackWide, Height = 20, ClipToBounds = true }, 38, 7);
        var (title, artist) = (_music.Title ?? "", _music.Artist ?? "");
        _titles = new TextBlock { FontFamily = DashChrome.Font, FontSize = 12.5, Foreground = DashChrome.Text, RenderTransform = _shift };
        _titles.Inlines.Add(new Run(title) { FontWeight = FontWeights.Medium });
        if (artist.Length > 0) _titles.Inlines.Add(new Run((title.Length > 0 ? "   " : "") + artist) { Foreground = DashChrome.Dim });
        Canvas.SetTop(_titles, 21.3 - 7 - DashChrome.Font.Baseline * 12.5);
        clip.Children.Add(_titles);
        _wave = Middle(f, new DotWave { On = DashChrome.Text }, 324, At.End);
        Music.Child = f;
        Scroll(_scrolling);
    }

    /// <summary>Brings the progress ring up to now (once a second while it shows).</summary>
    public void StepMusic()
    {
        var lit = MusicDots;
        if (_progress!.Lit != lit) _progress.Lit = lit;
    }

    public void ShowSound(EqualizerModel model) => _wave!.Show(model);

    /// <summary>A title too long for its place drifts left and back with pauses while the music state shows (30 fps cap).</summary>
    public void Scroll(bool on)
    {
        _scrolling = on;
        _shift.BeginAnimation(TranslateTransform.XProperty, null);
        _shift.X = 0;
        if (!on) return;
        _titles!.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var overflow = _titles.DesiredSize.Width - TrackWide;
        if (overflow <= 2) return;
        var travel = TimeSpan.FromSeconds(overflow / 25); // 25 DIP/s
        var hold = TimeSpan.FromSeconds(2);
        var anim = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(hold)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(hold + travel)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(-overflow, KeyTime.FromTimeSpan(hold + travel + hold)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(hold + travel + hold + travel)));
        Timeline.SetDesiredFrameRate(anim, 30);
        _shift.BeginAnimation(TranslateTransform.XProperty, anim);
    }

    // ---- volume, brightness, the sound going to another device

    public void SetLevel(LevelCard card)
    {
        _card = card;
        DrawLevel();
    }

    private void DrawLevel()
    {
        var f = Face.Pill(LevelWide, LevelTall);
        var (kind, percent, muted, name, battery) = _card;
        percent = Math.Clamp(percent, 0, 100);
        if (kind == LevelKind.Device)
        {
            var on = NotWin.Core.Notch.LevelCard.IsWorn(name) ? "head" : "vol";
            Middle(f, Theme.Look.Icon(on, 17, DashChrome.Text), 14);
            f.Text(name ?? "", 42, 15.5, 12.5, FontWeights.Medium, max: battery is null ? 194 : 140);
            f.Label("now playing here", 42, 27, size: 8.5);
            if (battery is { } b)
            {
                Middle(f, Digits(b.ToString(CultureInfo.InvariantCulture), 1.6, 0.6, b < 20 ? DashChrome.RedText : null), 224, At.End);
                f.Text("%", 238, 21.5, 11, FontWeights.Normal, at: At.End);
            }
        }
        else
        {
            muted &= kind == LevelKind.Volume;
            var quiet = Theme.Look.Of(0xFFFF5A60);
            Middle(f, Theme.Look.Icon(kind == LevelKind.Brightness ? "sun" : muted ? "mute" : "vol", 17, muted ? quiet : DashChrome.Text), 14);
            if (kind == LevelKind.Volume && name is not null) // one app's own volume
            {
                f.Text(name, 42, 21.5, 12.5, FontWeights.Medium, max: 150);
            }
            else Middle(f, new Theme.DotField(28, 3, 5, 3, true)
            {
                Share = muted ? 0 : percent / 100.0, On = DashChrome.Text, Off = DashChrome.Unlit, Head = kind == LevelKind.Volume ? DashChrome.Accent : null,
            }, 42);
            if (muted) f.Text("Muted", 236, 21.5, 12.5, FontWeights.Medium, at: At.End);
            else Middle(f, Digits(percent.ToString(CultureInfo.InvariantCulture), 1.6, 0.6), 236, At.End);
        }
        Level.Child = f;
    }

    // ---- notification

    /// <param name="icon">The app's own icon; without one <paramref name="iconName"/> is drawn, or a speech bubble.</param>
    public void SetNote(NotchNotification n, ImageSource? icon, string? iconName = null)
    {
        _note = (n, icon, iconName);
        DrawNote();
    }

    private void DrawNote()
    {
        var f = Face.Pill(NoteWide, NoteTall);
        f.Box(12, 12, 40, 40, 12, DashChrome.Disc);
        if (_note.Icon is { } own) f.Put(new Image { Source = own, Width = 22, Height = 22 }, 21, 21);
        else f.Icon(_note.IconName ?? "chat", 21, 21, 22);
        f.Circle(50, 14, 4, DashChrome.Accent);
        f.Label(_note.Note?.AppName ?? "", 66, 27, size: 10, max: 296);
        f.Label("Now", 402, 27, at: At.End, size: 10);
        f.Text((_note.Note?.Text ?? "").ReplaceLineEndings(" "), 66, 46, 14, FontWeights.Medium, max: 336);
        Note.Child = f;
    }
}

/// <summary>A row of dots a red one runs along, while an app opens.</summary>
internal sealed class DotChase : FrameworkElement
{
    private const int Count = 8;
    private const double Pitch = 6.4;
    private int _head = Count / 2;

    public Brush On { get; init; } = Brushes.White;
    public Brush Off { get; init; } = Brushes.DimGray;
    public Brush Head { get; init; } = Brushes.Red;

    public DotChase() => Width = (Count - 1) * Pitch + 6;

    public void Step()
    {
        _head = (_head + 1) % Count;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        for (var i = 0; i < Count; i++)
        {
            var r = i == _head ? 2.6 : 1.5;
            dc.DrawEllipse(i == _head ? Head : i < _head ? On : Off, null, new Point(3 + i * Pitch, ActualHeight / 2), r, r);
        }
    }
}
