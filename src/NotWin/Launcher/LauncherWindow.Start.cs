using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core.Launcher;
using NotWin.Notch;
using NotWin.Panel;
using NotWin.Theme;

namespace NotWin.Launcher;

/// <summary>The weather in Start's corner: its picture and degrees in dots, and a word.</summary>
public sealed record StartWeather(string Glyph, string Temp, string Says);

/// <summary>Start (approved 2026-12-23, "Panel"): the time in dots, the field, the pins, the files opened last, and the power keys.</summary>
public partial class LauncherWindow
{
    private readonly DotMatrix _clock = new() { Dot = 5.4, Gap = 1.7, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly DotMatrix _sky = new() { Dot = 2.4, Gap = 0.9, VerticalAlignment = VerticalAlignment.Center };
    private readonly DotMatrix _temp = new() { Dot = 3, Gap = 1, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _date = PanelParts.Mono("", 12);
    private readonly TextBlock _note = PanelParts.Mono("", 12, "Shell.Text");
    private readonly DayDots _day = new();
    private readonly TextBlock _says = PanelParts.Mono("", 12);
    private readonly StackPanel _weather = new() { VerticalAlignment = VerticalAlignment.Bottom };
    private readonly DispatcherTimer _headTick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _armed = new() { Interval = TimeSpan.FromSeconds(4) };
    private Action? _disarm;

    /// <summary>The weather now; null: no city, or nothing recent.</summary>
    public Func<StartWeather?>? Weather { get; init; }

    /// <summary>A short line beside the date; null: nothing to say.</summary>
    public Func<string?>? Note { get; init; }

    private void BuildStart()
    {
        _clock.Themed(DotMatrix.ColonFillProperty, "Shell.Accent");
        foreach (var d in new[] { _clock, _sky, _temp }) d.Themed(DotMatrix.FillProperty, "Shell.Text");
        _weather.Children.Add(Look.Row(_sky, _temp.Gap(left: 12)));
        _says.HorizontalAlignment = HorizontalAlignment.Right;
        _weather.Children.Add(_says.Gap(top: 8));
        DockPanel.SetDock(_weather, System.Windows.Controls.Dock.Right);
        DockPanel.SetDock(_day, System.Windows.Controls.Dock.Bottom);
        Head.Children.Add(_day.Gap(top: 16));
        Head.Children.Add(_weather);
        Head.Children.Add(new StackPanel { Children = { _clock, Look.Row(_date, _note.Gap(left: 18)).Gap(top: 12) } });
        UserLabel.Text = Environment.UserName;
        PowerKeys.Children.Add(PowerKey("moon", "Sleep", "sleep", ask: false));
        PowerKeys.Children.Add(PowerKey("rot", "Restart", "restart", ask: true));
        PowerKeys.Children.Add(PowerKey("power", "Shut down", "shutdown", ask: true));
        _headTick.Tick += (_, _) => TickHead();
        _armed.Tick += (_, _) => Disarm();
        IsVisibleChanged += (_, _) => { if (IsVisible) _headTick.Start(); else _headTick.Stop(); };
    }

    private void TickHead()
    {
        var now = DateTime.Now;
        _clock.Text = now.ToString("HH:mm", CultureInfo.InvariantCulture);
        _clock.Margin = new(_clock.Text[0] == '1' ? -7 : 0, 0, 0, 0); // a 1 starts one dot into its cell
        _date.Text = now.ToString("dddd d MMMM", CultureInfo.CurrentCulture);
        _note.Text = Note?.Invoke() ?? "";
        _day.Part = now.TimeOfDay / TimeSpan.FromDays(1);
        var w = Weather?.Invoke();
        _weather.Visibility = w is null ? Visibility.Collapsed : Visibility.Visible;
        if (w is not null) (_sky.Text, _temp.Text, _says.Text) = (w.Glyph, w.Temp, w.Says);
    }

    private void RenderStart()
    {
        NoPins.Visibility = _vm.Pinned.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PinGrid.Children.Clear();
        foreach (var pin in _vm.Pinned) PinGrid.Children.Add(PinnedTile(pin));
        RecentView.Visibility = _vm.Recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        RecentGrid.Children.Clear();
        foreach (var file in _vm.Recent) RecentGrid.Children.Add(RecentRow(file));
    }

    // A dot under an app that is open, as in the dock.
    private FrameworkElement RunMark(LaunchItem app) => new System.Windows.Shapes.Ellipse
    {
        Width = 5, Height = 5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, -2),
        IsHitTestVisible = false, Visibility = _vm.Windows(app) > 0 ? Visibility.Visible : Visibility.Collapsed,
    }.Themed(System.Windows.Shapes.Shape.FillProperty, "Shell.Accent");

    private Border RecentRow(LaunchItem item)
    {
        var picture = new Image { Width = 22, Height = 22, Margin = new(0, 0, 12, 0) };
        // A file's own icon can take a moment: Start is on screen first.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { if (picture.IsVisible) picture.Source = LauncherIcons.For(item, 32); });
        var row = new Border
        {
            CornerRadius = new(14), Padding = new(10, 9, 10, 9), Margin = new(2), ToolTip = Subtitle(item),
            Child = Look.Columns("Auto *", picture, PanelParts.Words(item.Name, 13.5)),
        };
        return Interactive(row, item);
    }

    // Sleep acts at once. Restart and shut down first say what they are about to do; a second press does it.
    private Border PowerKey(string icon, string says, string what, bool ask)
    {
        var word = PanelParts.Words(says + "?", 13, "Shell.Danger", strong: true).Gap(left: 9);
        word.Visibility = Visibility.Collapsed;
        var key = new Border { Height = 36, MinWidth = 36, CornerRadius = new(18), Padding = new(9, 0, 9, 0), Margin = new(6, 0, 0, 0), Child = Look.Row(PanelParts.Icon(icon, 17, what == "shutdown" ? "Shell.Danger" : "Shell.Text"), word) };
        key.Themed(Border.BackgroundProperty, "Shell.Disc").Press(says, () =>
        {
            if (!ask || word.IsVisible) { Disarm(); PowerRequested?.Invoke(what); return; }
            Disarm();
            word.Visibility = Visibility.Visible;
            key.Padding = new(13, 0, 15, 0);
            _disarm = () => { word.Visibility = Visibility.Collapsed; key.Padding = new(9, 0, 9, 0); };
            _armed.Start();
        });
        key.Focusable = false; // the keyboard stays in the field
        return key;
    }

    /// <summary>A power key that was asking goes back to its icon. False: none was.</summary>
    private bool Disarm()
    {
        _armed.Stop();
        if (_disarm is not { } back) return false;
        _disarm = null;
        back();
        return true;
    }
}
