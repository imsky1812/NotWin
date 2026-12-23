using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NotWin.Notch;
using NotWin.Theme;

namespace NotWin.Panel;

/// <summary>What is in the quick settings (redrawn 2026-12-23): the time in dots, two radios, round switches, one card of sliders, the notifications.</summary>
internal sealed class QuickPanelView : StackPanel
{
    private readonly DotMatrix _clock = new() { Dot = 3.4, Gap = 1.2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _day = PanelParts.Words("", 13, strong: true), _battery = PanelParts.Mono("", 11);

    public StackPanel TilesHost { get; } = new();
    public StackPanel TogglesHost { get; } = new() { Margin = new(0, 0, 0, 8) };
    public StackPanel SlidersHost { get; } = new();
    public StackPanel NotificationsHost { get; } = new() { Margin = new(0, 18, 0, 0) };
    public event Action? SettingsWanted, ChooseWanted;

    public QuickPanelView()
    {
        _clock.SetResourceReference(DotMatrix.FillProperty, "Shell.Text");
        _clock.SetResourceReference(DotMatrix.ColonFillProperty, "Shell.Accent");
        _day.TextAlignment = _battery.TextAlignment = TextAlignment.Right;
        var gear = PanelParts.Disc(PanelParts.Icon("gear", 17), 38).Press("NotWin settings", () => SettingsWanted?.Invoke());
        var choose = PanelParts.Disc(PanelParts.Icon("pen", 16), 38).Press("Choose the switches", () => ChooseWanted?.Invoke());
        var head = Look.Columns("* Auto 12 Auto 6 Auto", _clock, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _day, _battery.Gap(top: 2) } }, new Border(), choose, new Border(), gear);
        head.Margin = new(6, 2, 0, 16);
        Children.Add(head);
        Children.Add(TilesHost);
        Children.Add(TogglesHost);
        Children.Add(SlidersHost);
        Children.Add(NotificationsHost);
    }

    public void ShowTime(DateTime now)
    {
        _clock.Text = now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        _day.Text = now.ToString("ddd, d MMM");
    }

    public void ShowBattery(bool has, int percent, bool charging)
    {
        _battery.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        _battery.Text = $"{percent}%{(charging ? " charging" : " battery")}";
    }
}
