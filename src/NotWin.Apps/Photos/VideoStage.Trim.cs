using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using NotWin.Core.Files;
using NotWin.Core.Viewer;

namespace NotWin.Apps.Photos;

// Keeping only a part of the video, saved as a new one.
internal sealed partial class VideoStage
{
    private readonly ContentControl _trimPlay = new() { Focusable = false };
    private Grid? _trim;
    private TrimRange? _part;
    private TrimBar? _trimBar;
    private TextBlock? _partSays;
    private CancellationTokenSource? _saving;
    private bool _withSound = true;

    public bool Trimming => _trim is not null;
    internal TrimRange? Part => _part;

    public void Trim()
    {
        if (_trim is not null || !_opened || View.Host?.Small == true) return;
        var part = new TrimRange(Length.TotalSeconds);
        if (!part.Possible) { View.Say("It is too short to cut"); return; }
        Play(false);
        (_part, _withSound, _trimBar, _partSays) = (part, true, new(part), Look.Words("", 15, Look.White, true));
        _trimBar.Wanted += s => { if (_playing) Play(false); Jump(TimeSpan.FromSeconds(s)); };
        _trimBar.Changed += TrimSays;
        var keys = Look.Mono("I starts here   O ends here", 11, Look.SoftWhite);
        keys.HorizontalAlignment = HorizontalAlignment.Right;
        _trim = new() { VerticalAlignment = VerticalAlignment.Bottom, Margin = new(36, 0, 36, 30), RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } } };
        _trim.Children.Add(Look.Columns("* Auto", _partSays, keys).Gap(bottom: 14));
        _trim.Children.Add(_trimBar.At(row: 1));
        TrimButtons();
        Chrome.Children.Add(_trim);
        foreach (var e in new UIElement[] { _now, _seek, _row, _next }) e.Visibility = Visibility.Collapsed;
        TrimSays();
        Caption();
        _ = TrimPictures(_playingPath!, _trimBar);
    }

    private async Task TrimPictures(string path, TrimBar bar)
    {
        var pictures = await Task.Run(() => VideoCut.Pictures(path, 14, 120)); // reading them would hold up the window
        if (_trimBar == bar) bar.Show(pictures);
    }

    private void TrimButtons()
    {
        if (_trim is null) return;
        while (_trim.Children.Count > 2) _trim.Children.RemoveAt(2);
        Chip sound = null!;
        sound = Glass(_withSound ? "vol" : "mute", _withSound ? "Save with sound" : "Save without sound", () => { _withSound = !_withSound; TrimButtons(); });
        _trimPlay.Content = null;
        if (_trimPlay.Parent is Grid had) had.Children.Remove(_trimPlay);
        TrimPlay();
        var row = Look.Columns("Auto Auto * Auto Auto", _trimPlay, sound.Gap(left: 8), new Border(), Look.Pill(null, "Cancel", TrimEnd, false, 42).Gap(right: 8), Look.Pill("save", "Save a copy", () => _ = TrimSave(), true, 42));
        _trim.Children.Add(row.At(row: 2).Gap(top: 16));
    }

    private void TrimPlay()
    {
        if (_trim is null) return;
        _trimPlay.Content = Glass(_playing ? "pause" : "play", _playing ? "Pause" : "Play the part", Toggle);
    }

    private void TrimSays()
    {
        if (_part is not { } p || _partSays is null) return;
        _partSays.Text = $"{TrimRange.Says(p.Start)}  to  {TrimRange.Says(p.End)},  {TrimRange.Says(p.Kept)} long";
    }

    // The part goes round once, then stops at its beginning.
    private void TrimTick()
    {
        if (_part is not { } p) return;
        var at = _media.Position.TotalSeconds;
        if (_playing && at >= p.End - 0.02) { Play(false); _media.Position = TimeSpan.FromSeconds(p.Start); at = p.Start; }
        _trimBar?.Show(at);
    }

    internal void TrimHere(bool start)
    {
        if (_part is not { } p || _saving is not null) return;
        if (start) p.From(_media.Position.TotalSeconds); else p.To(_media.Position.TotalSeconds);
        _trimBar!.InvalidateVisual();
        TrimSays();
    }

    public void TrimEnd()
    {
        _saving?.Cancel();
        if (_trim is null) return;
        Chrome.Children.Remove(_trim);
        (_trim, _part, _trimBar, _partSays) = (null, null, null, null);
        foreach (var e in new UIElement[] { _now, _seek, _row, _next }) e.Visibility = Visibility.Visible;
        Caption();
        Tick();
    }

    internal async Task TrimSave()
    {
        if (_part is not { } part || _saving is not null || _playingPath is not { } from) return;
        Play(false);
        if (View.WhereTo(PhotosView.FreeName(from, " cut", ".mp4")) is not { } to) return;
        if (Path.GetExtension(to).ToLowerInvariant() != ".mp4") to += ".mp4";
        if (Places.Same(to, from)) { View.Say("Choose another name: the original stays as it is"); return; }
        var stop = _saving = new();
        var (bar, says) = (new DotField(60, 1, 6, 3.6) { On = Look.White, Off = Look.Of(0x47FFFFFF), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center }, Look.Mono("Saving", 12, Look.White));
        while (_trim!.Children.Count > 2) _trim.Children.RemoveAt(2);
        _trim.Children.Add(Look.Columns("Auto 16 * Auto", says, new Border(), bar, Look.Pill(null, "Stop", stop.Cancel, false, 42)).At(row: 2).Gap(top: 16));
        _trimBar!.IsHitTestVisible = false;
        var (sound, token) = (_withSound, stop.Token);
        var done = await Task.Run(() => VideoCut.Save(from, part, sound, to, p => Dispatcher.BeginInvoke(() => bar.Share = p), token));
        var left = stop.IsCancellationRequested;
        _saving = null;
        stop.Dispose();
        if (done) { View.Say("Saved"); View.Added(to); TrimEnd(); return; }
        if (_part != part) return; // the user went on to something else
        _trimBar.IsHitTestVisible = true;
        TrimButtons();
        if (!left) View.Say("Windows couldn't save it");
    }
}
