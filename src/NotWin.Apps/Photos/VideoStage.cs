using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NotWin.Core.Viewer;
using NotWin.Files.Shell;

namespace NotWin.Apps.Photos;

/// <summary>Plays a video with the parts Windows has for it.</summary>
internal sealed partial class VideoStage : Stage
{
    private readonly Grid _row;
    private const double Pitch = 7.2;
    private readonly MediaElement _media;
    private readonly DispatcherTimer _tick;
    private readonly Notch.DotMatrix _now = Look.Dots("0:00", 6, 1.9, Look.White);
    private readonly TextBlock _total = Look.Mono("0:00", 13, Look.White), _speed = Look.Mono("1.0x", 11, Look.SoftWhite), _words;
    private readonly Border _seek = new() { Background = Look.Clear, Height = 26, Cursor = Cursors.Hand }, _volume = new() { Background = Look.Clear, Height = 26, Cursor = Cursors.Hand };
    private readonly DotField _loud = new(14, 1, 6, 3.4) { Head = null, On = Look.White, Off = Look.Of(0x47FFFFFF) };
    private readonly ContentControl _play = new() { Focusable = false }, _sound = new() { Focusable = false }, _next = new() { Focusable = false, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 36, 145) }, _top = new() { Focusable = false };
    private readonly Grid _big = new(), _smallBar = new() { VerticalAlignment = VerticalAlignment.Bottom, Margin = new(12) };
    private readonly Border _wrong;
    private DotField _bar = new(170, 2, Pitch, 4, true);
    private IReadOnlyList<Subtitle> _lines = [];
    private string? _linesFrom;
    private bool _playing, _opened, _pulling, _was;
    private double _pace = 1;

    public bool Playing => _playing;
    public bool Opened => _opened;
    public TimeSpan Position => _media.Position;
    public TimeSpan Length => _media.NaturalDuration.HasTimeSpan ? _media.NaturalDuration.TimeSpan : TimeSpan.Zero;
    public string Words => _words.Text;

    public VideoStage(PhotosView view) : base(view)
    {
        Background = Look.Of(0xFF000000);
        _media = new() { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, ScrubbingEnabled = true, Stretch = Stretch.Uniform };
        _words = Look.Words("", view.Kept.CaptionSize, Look.White, true);
        (_words.TextAlignment, _words.TextWrapping, _words.HorizontalAlignment, _words.VerticalAlignment, _words.IsHitTestVisible) = (TextAlignment.Center, TextWrapping.Wrap, HorizontalAlignment.Center, VerticalAlignment.Bottom, false);
        _words.Effect = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 0, Opacity = 1, Color = Colors.Black };
        _wrong = new() { Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Children.Add(_media);
        Children.Add(_wrong);
        Children.Add(Chrome);
        Children.Add(_words);
        Chrome.Children.Add(new Border { Background = Bottom, IsHitTestVisible = false });
        Chrome.Children.Add(new Border { Background = Top, IsHitTestVisible = false });

        (_now.HorizontalAlignment, _now.VerticalAlignment, _now.Margin) = (HorizontalAlignment.Left, VerticalAlignment.Bottom, new(47, 0, 0, 145));
        (_seek.VerticalAlignment, _seek.Margin, _seek.Child) = (VerticalAlignment.Bottom, new(36, 0, 32, 98), _bar);
        AutomationProperties.SetName(_seek, "Position");
        AutomationProperties.SetName(_volume, "Volume");
        _loud.VerticalAlignment = VerticalAlignment.Center;
        _volume.Child = _loud;
        Chip speed = new() { Height = 34, Radius = new(17), Padding = new(10, 0, 10, 0), Focusable = false, Content = _speed, ToolTip = "Speed" };
        AutomationProperties.SetName(speed, "Speed");
        speed.Click += (_, _) => Above(speed, [.. new[] { 0.25, 0.5, 0.75, 1, 1.25, 1.5, 1.75, 2 }.Select(x => new MenuRow("timer", $"{x:0.0#}x", () => Pace(x), "", _pace == x))]);
        Chip words = null!;
        words = Glass("cc", "Captions", () => Above(words, CaptionRows()));
        var row = _row = Look.Columns("Auto Auto Auto 34 Auto 14 Auto * Auto Auto 14 Auto", Glass("prev", "Previous", () => View.Go(-1)), _play.Gap(8, 0, 8, 0), Glass("next", "Next", () => View.Go(1)), new Border(), _sound, new Border(), _volume, new Border(), speed, words, new Border(), _total);
        (row.Height, row.VerticalAlignment, row.Margin) = (60, VerticalAlignment.Bottom, new(33, 0, 36, 26));
        _big.Children.Add(_now);
        _big.Children.Add(_seek);
        _big.Children.Add(row);
        _big.Children.Add(_next);
        _big.Children.Add(_top);
        Chrome.Children.Add(_big);
        Chrome.Children.Add(_smallBar);

        Drag(_seek, share => Jump(TimeSpan.FromSeconds(Length.TotalSeconds * share)), () => _bar.ActualWidth, on => { _pulling = on; if (on) { _was = _playing; if (_playing) _media.Pause(); } else if (_was) _media.Play(); });
        Drag(_volume, Loud, () => _loud.ActualWidth, _ => { });
        _seek.MouseMove += (_, e) => _seek.ToolTip = ViewerFiles.Clock(TimeSpan.FromSeconds(Length.TotalSeconds * Math.Clamp(e.GetPosition(_bar).X / Math.Max(1, _bar.ActualWidth), 0, 1)));
        _seek.SizeChanged += (_, _) => _seek.Child = _bar = new(Math.Max(20, (int)(_seek.ActualWidth / Pitch)), 2, Pitch, 4, true) { On = Look.White, Off = Look.Of(0x47FFFFFF), Share = Share, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };

        _media.MediaOpened += (_, _) =>
        {
            _opened = true;
            _total.Text = ViewerFiles.Clock(Length);
            _media.SpeedRatio = _pace;
            if (View.Kept.Left.TryGetValue(View.Now.Path, out var at) && at < Length.TotalSeconds - 5) _media.Position = TimeSpan.FromSeconds(at);
            Tick();
        };
        _media.MediaFailed += (_, e) =>
        {
            Log.Info($"photos: a video did not open: {e.ErrorException?.GetType().Name}");
            Playing_(false);
            var other = Look.Pill("open", "Open with another program", View.OpenWith, true, 40);
            _wrong.Child = new StackPanel { Children = { Look.Words("Windows can't play this one", 21, Look.White, true), Look.Mono("Its kind needs a codec that is not on this PC", 11.5, Look.SoftWhite).Gap(top: 8, bottom: 18), other } };
            other.HorizontalAlignment = HorizontalAlignment.Left;
            _wrong.Visibility = Visibility.Visible;
        };
        _media.MediaEnded += (_, _) => Ended();
        _tick = new(TimeSpan.FromMilliseconds(100), DispatcherPriority.Render, (_, _) => Tick(), Dispatcher);
        _tick.Stop();
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.Handled) return;
            Keyboard.Focus(View);
            if (e.ClickCount == 2) { if (View.Host is { Small: true } h) h.Small = false; else View.Whole(); Toggle(); return; } // the first click of the two had paused it
            if (View.Host is { Small: true } s) { s.DragMove(); return; }
            Toggle();
        };
        MouseWheel += (_, e) => Loud(View.Kept.Volume + Math.Sign(e.Delta) * 0.05);
        MouseRightButtonUp += (_, e) => { e.Handled = true; View.Menu(Rows(), e.GetPosition(View)); };
        SizeChanged += (_, _) => Caption();
        Sound();
    }

    private double Share => Length.TotalSeconds > 0 ? _media.Position.TotalSeconds / Length.TotalSeconds : 0;
    protected override bool Hides => _playing && !Trimming;

    private static void Drag(Border on, Action<double> to, Func<double> width, Action<bool> held)
    {
        void At(MouseEventArgs e) => to(Math.Clamp(e.GetPosition(on).X / Math.Max(1, width()), 0, 1));
        on.MouseLeftButtonDown += (_, e) => { e.Handled = true; on.CaptureMouse(); held(true); At(e); };
        on.MouseMove += (_, e) => { if (on.IsMouseCaptured) At(e); };
        on.MouseLeftButtonUp += (_, e) => { e.Handled = true; on.ReleaseMouseCapture(); };
        on.LostMouseCapture += (_, _) => held(false);
    }

    private void Above(FrameworkElement e, IReadOnlyList<MenuRow> rows) => View.Menu(rows, e.TranslatePoint(new(0, -6), View));

    public void Show()
    {
        Remember();
        TrimEnd();
        var e = View.Now;
        (_opened, _wrong.Visibility, _pace, _speed.Text, _words.Text) = (false, Visibility.Collapsed, 1, "1.0x", "");
        (_now.Text, _total.Text, _bar.Share) = ("0:00", "0:00", 0);
        _playingPath = e.Path;
        _media.Source = new Uri(e.Path);
        Find();
        Bar();
        Next();
        Play(true);
    }

    private string? _playingPath;

    private void Remember()
    {
        if (_playingPath is not { } p || !_opened) return;
        View.Kept.Left.Remove(p);
        if (Length.TotalSeconds > 60 && _media.Position.TotalSeconds is > 10 and var s && s < Length.TotalSeconds - 10)
        {
            View.Kept.Left[p] = s;
            while (View.Kept.Left.Count > 60) View.Kept.Left.Remove(View.Kept.Left.Keys.First());
        }
        View.Keep();
    }

    public void Release() { TrimEnd(); Remember(); _playingPath = null; Playing_(false); _media.Close(); _media.Source = null; }
    public override void Stop() { base.Stop(); Release(); _tick.Stop(); }

    private void Bar()
    {
        _top.Content = TopBar(View.Now.Title, Glass("cut", "Trim", Trim), Glass("pip", "Small window on top", () => { if (View.Host is { } h) h.Small = true; }), Glass("full", "Full screen", View.Whole), More());
        var small = View.Host?.Small == true;
        (_big.Visibility, _smallBar.Visibility) = (small ? Visibility.Collapsed : Visibility.Visible, small ? Visibility.Visible : Visibility.Collapsed);
        _smallBar.Children.Clear();
        var shut = Look.CloseDot(() => View.Host!.Close(), 38);
        shut.Focusable = false; // the keys belong to the video
        if (small) _smallBar.Children.Add(Look.Columns("Auto * Auto Auto", Glass(_playing ? "pause" : "play", _playing ? "Pause" : "Play", Toggle), new Border(), Glass("full", "Back to the window", () => View.Host!.Small = false), shut));
        Caption();
    }

    private Chip More()
    {
        Chip c = null!;
        c = Glass("more", "Menu", () => View.MenuUnder(c, Rows()));
        return c;
    }

    public override void WindowChanged() => Bar();

    private void Caption()
    {
        var small = View.Host?.Small == true;
        _words.FontSize = small ? 14 : View.Kept.CaptionSize;
        _words.Margin = new(small ? 12 : 90, 0, small ? 12 : 90, small ? 14 : Trimming ? 200 : Chrome.IsHitTestVisible ? 164 : 60);
    }

    private void Next()
    {
        _next.Content = null;
        if (View.Files.Count < 2) return;
        var next = View.Files[(View.At + 1) % View.Files.Count];
        var p = new Picture(14) { Width = 104, Height = 64 };
        if (Thumbs.Get(next, 256, i => Dispatcher.BeginInvoke(() => p.Show(i)), () => true) is { } have) p.Show(have);
        var (over, name) = (Look.Mono("Next in " + Path.GetFileName(Path.GetDirectoryName(next.Path)), 11, Look.SoftWhite), Look.Words(next.Title, 15, Look.White, true));
        over.HorizontalAlignment = name.HorizontalAlignment = HorizontalAlignment.Right;
        name.MaxWidth = 340;
        var c = new Chip { Radius = new(16), Padding = new(12, 0, 0, 0), Focusable = false, Over = Look.Clear, Content = Look.Row(new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children = { over, name.Gap(top: 6) } }.Gap(right: 16), p) };
        AutomationProperties.SetName(c, "Play next");
        c.Click += (_, _) => View.Go(1);
        _next.Content = c;
    }

    // ---- playing

    private void Playing_(bool on)
    {
        _playing = on;
        var c = new Chip { Width = 60, Height = 60, Radius = new(30), Rest = Look.White, Over = Look.Of(0xFFE4E4E4), HorizontalContentAlignment = HorizontalAlignment.Center, Focusable = false, Content = Look.Icon(on ? "pause" : "play", 22, Look.Black, on ? null : Look.Black, on ? 2.4 : 1.55) };
        AutomationProperties.SetName(c, on ? "Pause" : "Play");
        c.Click += (_, _) => Toggle();
        _play.Content = c;
        TrimPlay();
        if (on) _tick.Start(); else _tick.Stop();
        _ = SetThreadExecutionState(on ? 0x80000003 : 0x80000000); // the screen stays on while it plays
        if (View.Host?.Small == true) Bar();
        Seen(true);
    }

    public void Play(bool on)
    {
        if (on) _media.Play(); else _media.Pause();
        Playing_(on);
    }

    public void Toggle()
    {
        if (!_playing && _opened && Length > TimeSpan.Zero && _media.Position >= Length) _media.Position = TimeSpan.Zero;
        if (!_playing && _part is { } p && !p.Has(_media.Position.TotalSeconds)) _media.Position = TimeSpan.FromSeconds(p.Start);
        Play(!_playing);
    }

    public void Jump(TimeSpan to)
    {
        if (!_opened) return;
        _media.Position = to < TimeSpan.Zero ? TimeSpan.Zero : to > Length ? Length : to;
        Tick();
    }

    public void Pace(double x)
    {
        _pace = Math.Clamp(x, 0.25, 2);
        _media.SpeedRatio = _pace;
        _speed.Text = _pace.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture) + "x";
    }

    public void Loud(double x)
    {
        (View.Kept.Volume, View.Kept.Muted) = (Math.Clamp(x, 0, 1), false);
        Sound();
    }

    private void Mute() { View.Kept.Muted = !View.Kept.Muted; Sound(); }

    private void Sound()
    {
        var off = View.Kept.Muted || View.Kept.Volume == 0;
        (_media.Volume, _media.IsMuted) = (View.Kept.Volume * View.Kept.Volume, View.Kept.Muted); // by ear, half way is half as loud
        _loud.Share = off ? 0 : View.Kept.Volume;
        _sound.Content = Glass(off ? "mute" : "vol", off ? "Sound on" : "Mute", Mute);
    }

    private void Ended()
    {
        if (Trimming) { Play(false); TrimTick(); return; }
        if (_playingPath is { } p) View.Kept.Left.Remove(p);
        if (View.Kept.Repeat) { _media.Position = TimeSpan.Zero; _media.Play(); return; }
        if (View.Kept.PlayNext && View.At < View.Files.Count - 1) { _opened = false; View.Go(1); return; }
        Play(false);
        Tick();
    }

    private void Tick()
    {
        if (!_opened) return;
        _now.Text = ViewerFiles.Clock(_media.Position);
        _bar.Share = Share;
        TrimTick();
        _words.Text = View.Kept.Captions ? Subtitles.At(_lines, _media.Position) : "";
        Caption();
    }

    // ---- captions

    private static readonly string[] CaptionKinds = [".srt", ".vtt"];

    private List<string> CaptionFiles()
    {
        try
        {
            var name = Path.GetFileNameWithoutExtension(View.Now.Path);
            return [.. Directory.EnumerateFiles(Path.GetDirectoryName(View.Now.Path)!).Where(f => CaptionKinds.Contains(Path.GetExtension(f).ToLowerInvariant()) && Path.GetFileName(f).StartsWith(name, StringComparison.OrdinalIgnoreCase)).Order()];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    private void Find() { _lines = []; _linesFrom = null; if (CaptionFiles().FirstOrDefault() is { } f) Read(f); }

    private void Read(string file)
    {
        try
        {
            if (new FileInfo(file).Length > 8 << 20) return;
            _lines = Subtitles.Read(Core.Texts.TextFile.Read(File.ReadAllBytes(file)).Text);
            _linesFrom = file;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DecoderFallbackException) { View.Say("Windows can't read that file"); }
    }

    private List<MenuRow> CaptionRows()
    {
        void On(bool on) { View.Kept.Captions = on; View.Keep(); Tick(); }
        var rows = new List<MenuRow> { new("cc", "Off", () => On(false), "C", !View.Kept.Captions || _linesFrom is null) };
        rows.AddRange(CaptionFiles().Select(f => new MenuRow("cc", Path.GetFileName(f), () => { Read(f); On(true); }, "", View.Kept.Captions && f == _linesFrom)));
        rows.AddRange([new("folder", "Choose a file", () =>
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Captions|*.srt;*.vtt", InitialDirectory = Path.GetDirectoryName(View.Now.Path) };
            if (d.ShowDialog(View.Host) == true) { Read(d.FileName); On(true); }
        }), MenuRow.Line]);
        foreach (var (says, size) in new[] { ("Small", 19.0), ("Normal", 26.0), ("Large", 38.0) }) rows.Add(new("text", says, () => { View.Kept.CaptionSize = size; View.Keep(); Caption(); }, "", View.Kept.CaptionSize == size));
        return rows;
    }

    // ---- the menu and the keys

    private List<MenuRow> Rows() =>
    [
        new(_playing ? "pause" : "play", _playing ? "Pause" : "Play", Toggle, "Space"), new("rot", "Repeat", () => { View.Kept.Repeat = !View.Kept.Repeat; View.Keep(); }, "Ctrl T", View.Kept.Repeat), new("next", "Go on to the next", () => { View.Kept.PlayNext = !View.Kept.PlayNext; View.Keep(); }, "", View.Kept.PlayNext),
        new("cut", "Trim", Trimming ? null : Trim, "Ctrl E"), new("pic", "Save this picture", Still), MenuRow.Line,
        new("star", View.Starred ? "Not a favourite any more" : "Favourite", View.Star), new("share", "Share", View.Share), new("shelf", "Send to notch Shelf", View.ToShelf), new("open", "Open with", View.OpenWith), new("folder", "Show in its folder", View.Reveal), new("copy", "Copy as path", View.CopyPath, "Ctrl Shift C"),
        new("text", "Rename", View.Rename, "F2"), new("info", "Properties", View.Properties, "Alt Enter"), MenuRow.Line, new("bin", "Delete", () => _ = View.Delete(), "Del", Danger: true),
    ];

    internal void Still()
    {
        if (!_opened || _media.NaturalVideoWidth == 0) return;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) dc.DrawRectangle(new VisualBrush(_media) { Stretch = Stretch.Fill }, null, new(0, 0, _media.NaturalVideoWidth, _media.NaturalVideoHeight));
        var b = new RenderTargetBitmap(_media.NaturalVideoWidth, _media.NaturalVideoHeight, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        var whole = PictureFile.Whole(b);
        if (View.WhereTo(PhotosView.CopyName(Path.ChangeExtension(View.Now.Path, ".png"), " " + ViewerFiles.Clock(_media.Position).Replace(':', '.'))) is { } to) View.Say(PictureFile.Save(whole, to, null) ? "Saved" : "Windows couldn't save it");
    }

    public override bool Hot(Key key, ModifierKeys with)
    {
        void By(double s) => Jump(_media.Position + TimeSpan.FromSeconds(s));
        void Step(double s) { if (_playing) Play(false); By(s); }
        if (Trimming)
            switch (with, key)
            {
                case (ModifierKeys.None, Key.I): TrimHere(true); return true;
                case (ModifierKeys.None, Key.O): TrimHere(false); return true;
                case (ModifierKeys.Control, Key.S): _ = TrimSave(); return true;
                case (ModifierKeys.None, Key.Escape): TrimEnd(); return true;
            }
        switch (with, key)
        {
            case (ModifierKeys.Control, Key.E): Trim(); return true;
            case (ModifierKeys.None, Key.Space or Key.K or Key.MediaPlayPause) or (ModifierKeys.Control, Key.P): Toggle(); return true;
            case (ModifierKeys.None, Key.Left): By(-10); return true;
            case (ModifierKeys.None, Key.Right): By(10); return true;
            case (ModifierKeys.Control, Key.Left): By(-30); return true;
            case (ModifierKeys.Control, Key.Right): By(30); return true;
            case (ModifierKeys.None, Key.OemComma): Step(-1 / 30.0); return true;
            case (ModifierKeys.None, Key.OemPeriod): Step(1 / 30.0); return true;
            case (ModifierKeys.None, Key.Up): Loud(View.Kept.Volume + 0.05); return true;
            case (ModifierKeys.None, Key.Down): Loud(View.Kept.Volume - 0.05); return true;
            case (ModifierKeys.None, Key.M): Mute(); return true;
            case (ModifierKeys.None, Key.C): View.Kept.Captions = !View.Kept.Captions; View.Keep(); Tick(); return true;
            case (ModifierKeys.None, Key.F) or (ModifierKeys.Alt, Key.Enter) when key == Key.F: View.Whole(); return true;
            case (ModifierKeys.None, Key.Home): Jump(TimeSpan.Zero); return true;
            case (ModifierKeys.None, Key.End): Jump(Length); return true;
            case (ModifierKeys.None, Key.PageDown or Key.MediaNextTrack) or (ModifierKeys.Control, Key.F): View.Go(1); return true;
            case (ModifierKeys.None, Key.PageUp or Key.MediaPreviousTrack) or (ModifierKeys.Control, Key.B): View.Go(-1); return true;
            case (ModifierKeys.Control, Key.T): View.Kept.Repeat = !View.Kept.Repeat; View.Keep(); View.Say(View.Kept.Repeat ? "Repeats" : "Plays once"); return true;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.OemPeriod): Pace(_pace + 0.25); return true;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.OemComma): Pace(_pace - 0.25); return true;
        }
        return false;
    }

    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);
}
