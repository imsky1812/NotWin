using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using NotWin.Core.Panel;
using NotWin.Dock;
using NotWin.Notch;
using NotWin.Theme;

namespace NotWin.Panel;

/// <summary>
/// The panel's card of sliders: volume (its icon mutes) with the output device, and brightness when the display supports it.
/// Rows are built once; values refresh each time the panel opens and follow external changes while it is open.
/// </summary>
public sealed class SlidersSection
{
    private readonly TrayStatusService _tray;
    private readonly AudioOutputService _outputs;
    private readonly TileList _choices = new() { Margin = new(0, 6, 0, 0) };
    private readonly Border _sun;
    private int _bright; // what the sun goes back to
    private const int Dimmed = 10;
    private readonly PanelSlider _volume = new();
    private readonly Border _speaker, _output;
    private readonly DotMatrix _volumeDigits = Digits(), _brightnessDigits = Digits();
    private readonly FrameworkElement _brightnessRow;
    private readonly PanelSlider _brightness = new();
    private readonly BrightnessService _brightnessService;

    public SlidersSection(StackPanel host, TrayStatusService tray, BrightnessService brightness) : this(host, tray, brightness, new()) { }

    internal SlidersSection(StackPanel host, TrayStatusService tray, BrightnessService brightness, SoundHands sounds, AudioOutputService? outputs = null)
    {
        _outputs = outputs ?? new();
        Apps = new(sounds);
        _tray = tray;
        _brightnessService = brightness;
        _speaker = PanelParts.Disc(PanelParts.Icon("vol", 18), 34).Press("Mute", () => _tray.OnVolumeKey(Core.Launcher.VolumeKey.Mute));
        _output = new Border { CornerRadius = new(17), Height = 34, Padding = new(12, 0, 12, 0), Margin = new(0, 6, 0, 0) }.Themed(Border.BackgroundProperty, "Shell.Disc").Press("Switch output device", () => _ = SwitchOutput());
        _sun = PanelParts.Disc(PanelParts.Icon("sun", 18), 34).Press("Dim the screen", FlipDim);
        _brightnessRow = Row(_sun, _brightness, _brightnessDigits);
        host.Children.Add(PanelParts.Card(new StackPanel { Margin = new(12, 8, 12, 12), Children = { Row(_speaker, _volume, _volumeDigits), _brightnessRow, _output, _choices, Apps } }));

        _volume.ValueChanged += v => { _volumeDigits.Text = Look.Count(v); _tray.SetVolume(v); };
        _brightness.ValueChanged += v => { ShowSun(); _brightnessService.Set(v); };
        System.Windows.Automation.AutomationProperties.SetName(_volume, "Volume");
        System.Windows.Automation.AutomationProperties.SetName(_brightness, "Brightness");
        ShowVolume();
        ShowSun();
        _tray.PropertyChanged += OnTrayChanged;
        // Headphones plugged in/out while the panel is open: re-read the devices so the chip never shows a stale one.
        _tray.DefaultDeviceChanged += () => _ = RefreshOutputs();
    }

    /// <summary>The volume of each program.</summary>
    internal AppVolumes Apps { get; }

    /// <summary>The panel closed: nothing is read any more.</summary>
    public void Rest() { Apps.Open(false); _choices.Visibility = Visibility.Collapsed; }

    private static DotMatrix Digits()
    {
        var d = new DotMatrix { Dot = 1.7, Gap = 0.7, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        d.SetResourceReference(DotMatrix.FillProperty, "Shell.Text");
        return d;
    }

    /// <summary>Called when the panel opens: re-read devices, volume and brightness.</summary>
    public void Refresh()
    {
        ShowVolume();
        _ = RefreshOutputs();
        _ = RefreshBrightnessAsync();
    }

    private async Task RefreshBrightnessAsync()
    {
        var level = await _brightnessService.GetAsync();
        _brightnessRow.Visibility = level is null ? Visibility.Collapsed : Visibility.Visible;
        if (level is { } l) ShowBrightness(l);
    }

    /// <summary>A key or Windows changed it.</summary>
    public void ShowBrightness(int percent)
    {
        _brightness.SetValueSilently(percent);
        ShowSun();
    }

    private void ShowSun()
    {
        _brightnessDigits.Text = Look.Count(_brightness.Value);
        if (_brightness.Value > Dimmed) _bright = _brightness.Value;
        var says = _brightness.Value > Dimmed ? "Dim the screen" : "Brighten the screen";
        _sun.ToolTip = says;
        System.Windows.Automation.AutomationProperties.SetName(_sun, says);
    }

    // Down to a dim screen, and back to what it was.
    private void FlipDim()
    {
        var to = _brightness.Value > Dimmed ? Dimmed : _bright > Dimmed ? _bright : 70;
        ShowBrightness(to);
        _brightnessService.Set(to);
    }

    private void ShowVolume()
    {
        _volume.SetValueSilently(_tray.VolumePercent);
        _volumeDigits.Text = Look.Count(_volume.Value);
        _volume.Opacity = _volumeDigits.Opacity = _tray.Muted ? 0.35 : 1;
        _speaker.Child = PanelParts.Icon(_tray.Muted ? "mute" : "vol", 18, _tray.Muted ? "Shell.Danger" : "Shell.Text");
        _speaker.ToolTip = _tray.Muted ? "Unmute" : "Mute";
    }

    private void OnTrayChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TrayStatusService.VolumePercent) or nameof(TrayStatusService.Muted)) ShowVolume();
    }

    // Windows takes a moment to list the devices: the panel opens with the last known one meanwhile.
    internal async Task RefreshOutputs()
    {
        await Task.Run(_outputs.Refresh);
        UpdateChip();
    }

    // Between two it goes to the other one; from more the user chooses.
    internal async Task SwitchOutput()
    {
        if (_choices.Visibility == Visibility.Visible) { _choices.Visibility = Visibility.Collapsed; return; }
        if (_outputs.Outputs.Count > 2) { Choices(); _choices.Visibility = Visibility.Visible; return; }
        await Task.Run(_outputs.SwitchToNext);
        UpdateChip();
    }

    private void Choices()
    {
        _choices.Clear();
        foreach (var o in _outputs.Outputs)
        {
            var on = string.Equals(o.Id, _outputs.CurrentId, StringComparison.OrdinalIgnoreCase);
            _choices.AddRow(o.Name, on ? "Playing" : "Use", on ? null : () => _ = Use(o.Id));
        }
    }

    private async Task Use(string id)
    {
        _choices.Visibility = Visibility.Collapsed;
        await Task.Run(() => _outputs.SwitchTo(id));
        UpdateChip();
    }

    private void UpdateChip()
    {
        ShowOutput(_outputs.Current?.Name ?? "Output", _outputs.Outputs.Count > 1);
        if (_choices.Visibility == Visibility.Visible) Choices();
    }

    internal void ShowOutput(string full, bool canSwitch)
    {
        var name = AudioOutputs.ShortName(full);
        _output.Focusable = canSwitch;
        var action = PanelParts.Words(!canSwitch ? "" : _outputs.Outputs.Count > 2 ? "Choose" : "Switch", 12, "Shell.Dim");
        _output.Child = Look.Columns("Auto 10 * Auto", PanelParts.Icon(Core.Notch.LevelCard.IsWorn(name) ? "head" : "vol", 15, "Shell.Dim"), new Border(), PanelParts.Words(name, 12.5), action);
        _output.IsHitTestVisible = canSwitch;
    }

    private static Grid Row(FrameworkElement icon, PanelSlider slider, FrameworkElement digits)
    {
        var g = Look.Columns("34 12 * 12 38", icon, new Border(), slider, new Border(), digits);
        g.Margin = new(0, 5, 0, 5);
        return g;
    }
}
