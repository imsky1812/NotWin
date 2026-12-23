using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using NotWin.Dock;
using NotWin.Native;
using NotWin.Theme;

namespace NotWin.Panel;

/// <summary>What the list of programs with sound reads and changes; tests put their own in.</summary>
internal class SoundHands
{
    public virtual List<AppSound> Read() => AppSoundNative.Read();
    public virtual void Volume(IReadOnlyCollection<uint> pids, int percent) => AppSoundNative.SetVolume(pids, percent);
    public virtual void Mute(IReadOnlyCollection<uint> pids, bool muted) => AppSoundNative.SetMuted(pids, muted);

    /// <summary>The program's file and the name it gives itself.</summary>
    public virtual (string File, string Name) About(uint pid)
    {
        if (pid == 0) return ("", "Windows' sounds");
        var file = WindowListNative.GetProcessPath(pid) ?? "";
        if (file.Length == 0) return ("", "Another program");
        string? name = null;
        try { name = FileVersionInfo.GetVersionInfo(file).FileDescription?.Trim(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return (file, name is { Length: > 0 } ? name : Path.GetFileNameWithoutExtension(file));
    }
}

/// <summary>"Apps" below the volume: opened, a slider for every program that has sound. Reads only while it is open. Names are never logged.</summary>
internal sealed class AppVolumes : StackPanel
{
    private sealed record Line(string Key, FrameworkElement Row, PanelSlider Slider, Notch.DotMatrix Digits, Border Disc, List<uint> Pids)
    {
        public bool Muted;
        public long Touched; // when the user moved it: a reading from before must not pull it back
    }

    private static readonly AppIconCache Icons = new();
    private readonly SoundHands _hands;
    private readonly StackPanel _list = new() { Visibility = Visibility.Collapsed };
    private readonly System.Windows.Media.RotateTransform _turn = new();
    private readonly Dictionary<string, Line> _lines = [];
    private readonly DispatcherTimer _tick;
    private readonly TextBlock _none = PanelParts.Words("Nothing is playing sound", 12, "Shell.Dim");
    private bool _reading;

    public AppVolumes(SoundHands hands)
    {
        _hands = hands;
        var chevron = PanelParts.Icon("down2", 13, "Shell.Dim");
        (chevron.RenderTransform, chevron.RenderTransformOrigin) = (_turn, new(0.5, 0.5));
        var open = new Border { CornerRadius = new(17), Height = 34, Padding = new(12, 0, 12, 0), Margin = new(0, 6, 0, 0), Child = Look.Columns("Auto 10 * Auto", PanelParts.Icon("app", 15, "Shell.Dim"), new Border(), PanelParts.Words("Volume of each app", 12.5), chevron) }
            .Themed(Border.BackgroundProperty, "Shell.Disc").Press("Volume of each app", () => Open(!IsOpen));
        Children.Add(open);
        _none.Margin = new(12, 12, 0, 4);
        Children.Add(_list);
        _tick = new(TimeSpan.FromSeconds(1.5), DispatcherPriority.Background, (_, _) => _ = ReadAsync(), Dispatcher);
        _tick.Stop();
    }

    public bool IsOpen => _list.Visibility == Visibility.Visible;

    public void Open(bool on)
    {
        _list.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        _turn.Angle = on ? 180 : 0;
        if (on) { _tick.Start(); _ = ReadAsync(); } else _tick.Stop();
    }

    internal async Task ReadAsync()
    {
        if (_reading) return;
        _reading = true;
        try
        {
            var asked = Environment.TickCount64;
            var read = await Task.Run(() => _hands.Read().Select(s => (Sound: s, About: _hands.About(s.Pid))).ToList());
            if (IsOpen) Show(read, asked);
        }
        catch (Exception e) { Log.Error("reading the apps' volumes failed", e); }
        finally { _reading = false; }
    }

    private void Show(List<(AppSound Sound, (string File, string Name) About)> read, long asked)
    {
        // A browser has a session for every tab: one slider for the whole program, as in Windows.
        var apps = read.GroupBy(r => r.About.File.Length > 0 ? r.About.File.ToLowerInvariant() : r.About.Name)
            .OrderBy(g => g.Key == "Windows' sounds").ThenBy(g => g.First().About.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        foreach (var gone in _lines.Keys.Where(k => apps.All(a => a.Key != k)).ToList()) _lines.Remove(gone);
        foreach (var a in apps)
        {
            if (!_lines.TryGetValue(a.Key, out var line)) _lines[a.Key] = line = Make(a.Key, a.First().About);
            line.Pids.Clear();
            line.Pids.AddRange(a.Select(x => x.Sound.Pid).Distinct());
            if (line.Touched >= asked - 400) continue;
            line.Muted = a.All(x => x.Sound.Muted);
            line.Slider.SetValueSilently(a.Max(x => x.Sound.Percent));
            Paint(line);
        }
        var rows = apps.Select(a => _lines[a.Key].Row).ToList();
        if (rows.Count == 0) rows.Add(_none);
        if (rows.SequenceEqual(_list.Children.Cast<FrameworkElement>())) return;
        _list.Children.Clear();
        foreach (var r in rows) _list.Children.Add(r);
    }

    private Line Make(string key, (string File, string Name) about)
    {
        var picture = about.File.Length > 0 ? Icons.TryGet(about.File, 32) : null;
        FrameworkElement face = picture is null ? PanelParts.Icon("vol", 16) : new Image { Source = picture, Width = 20, Height = 20 };
        var disc = PanelParts.Disc(face, 34);
        var digits = new Notch.DotMatrix { Dot = 1.7, Gap = 0.7, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        digits.SetResourceReference(Notch.DotMatrix.FillProperty, "Shell.Text");
        var slider = new PanelSlider();
        AutomationProperties.SetName(slider, about.Name);
        var grid = Look.Columns("34 12 * 12 38", disc, new Border(), new StackPanel { Children = { PanelParts.Mono(about.Name, 10.5), slider } }, new Border(), digits);
        grid.Margin = new(0, 10, 0, 0);
        var line = new Line(key, grid, slider, digits, disc, []);
        disc.Press("Mute " + about.Name, () =>
        {
            (line.Muted, line.Touched) = (!line.Muted, Environment.TickCount64);
            Paint(line);
            var (pids, muted) = (line.Pids.ToArray(), line.Muted);
            _ = Task.Run(() => _hands.Mute(pids, muted));
        });
        slider.ValueChanged += v =>
        {
            line.Touched = Environment.TickCount64;
            Paint(line);
            var pids = line.Pids.ToArray();
            _ = Task.Run(() => _hands.Volume(pids, v));
        };
        return line;
    }

    private static void Paint(Line l)
    {
        l.Digits.Text = Look.Count(l.Slider.Value);
        l.Slider.Opacity = l.Digits.Opacity = l.Disc.Opacity = l.Muted ? 0.35 : 1;
        var name = AutomationProperties.GetName(l.Slider);
        l.Disc.ToolTip = (l.Muted ? "Unmute " : "Mute ") + name;
    }
}
