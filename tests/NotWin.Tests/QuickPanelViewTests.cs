using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Core;
using NotWin.Core.Panel;
using NotWin.Core.Widgets;
using NotWin.Dock;
using NotWin.Native;
using NotWin.Notifications;
using NotWin.Panel;
using NotWin.Theme;
using NotWin.Widgets;
using ToggleState = NotWin.Core.Widgets.ToggleState;

namespace NotWin.Tests;

/// <summary>The quick settings: every control is there and does its work. Nothing real is switched.</summary>
[Collection("WidgetTheme")]
public sealed class QuickPanelViewTests
{
    private sealed class Fake(ToggleState state) : IToggleBackend
    {
        public ToggleState State = state;
        public int Flips;
        public bool Disposed;
        public Task<ToggleState> ReadAsync() => Task.FromResult(State);
        public Task FlipAsync() { Flips++; State = State == ToggleState.On ? ToggleState.Off : ToggleState.On; return Task.CompletedTask; }
        public string SettingsUri => "";
        public event Action? Changed;
        public void Tell() => Changed?.Invoke();
        public void Dispose() => Disposed = true;
    }

    private sealed class Sounds : SoundHands
    {
        public List<(uint[] Pids, int Percent)> Set = [];
        public override List<AppSound> Read() => [new(11, 80, false, true), new(12, 40, false, false), new(20, 55, true, false), new(0, 100, false, false)];
        public override (string File, string Name) About(uint pid) => pid switch { 11 or 12 => ("C:\\x\\browser.exe", "Browser"), 20 => ("C:\\x\\music.exe", "Music"), _ => ("", "Windows' sounds") };
        public override void Volume(IReadOnlyCollection<uint> pids, int percent) { lock (Set) Set.Add(([.. pids], percent)); }
        public override void Mute(IReadOnlyCollection<uint> pids, bool muted) { lock (Set) Set.Add(([.. pids], muted ? -1 : -2)); }
    }

    [Fact]
    public void OneSliderForEachProgramWithSound() => Stand.Run(() =>
    {
        var hands = new Sounds();
        var apps = new AppVolumes(hands);
        using var s = new Stand(new Border { Resources = Colours(), Child = apps }, 340, 300);
        Assert.False(apps.IsOpen);
        apps.Open(true);
        Stand.Settle(300);
        var sliders = Stand.All<PanelSlider>(s.View).ToList();
        Assert.Equal(["Browser", "Music", "Windows' sounds"], sliders.Select(AutomationProperties.GetName));
        Assert.Equal([80, 55, 100], sliders.Select(x => x.Value));
        Assert.True(sliders[1].Opacity < 1);
        Click(Part(s, "Mute Music"));
        Stand.Settle(100);
        Assert.Equal(1, sliders[1].Opacity);
        lock (hands.Set) Assert.Equal(-2, Assert.Single(hands.Set).Percent);
        apps.Open(false);
    });

    private static void Press(UIElement on, Key key) => on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, new System.Windows.Interop.HwndSource(0, 0, 0, 0, 0, "", 0), 0, key) { RoutedEvent = UIElement.KeyDownEvent });

    private sealed class Screen : IBrightnessBackend
    {
        public List<int> Set = [];
        public int? Read() => 70;
        public void Write(int percent) => Set.Add(percent);
    }

    [Fact]
    public void KeysAndButtons_ChangeTheScreenAndTheOutput() => Stand.Run(() =>
    {
        var host = new StackPanel();
        using var tray = new TrayStatusService();
        var screen = new Screen();
        var now = DateTimeOffset.Now;
        List<(string, string)> devices = [("a", "Speakers (Realtek)"), ("b", "Headphones"), ("c", "Television")];
        var playing = "a";
        var outputs = new AudioOutputService(() => devices, () => playing, id => { playing = id; return true; });
        var sliders = new SlidersSection(host, tray, new BrightnessService(screen, () => now = now.AddSeconds(1), runInline: true), new Sounds(), outputs);
        using var s = new Stand(new Border { Resources = Colours(), Child = host }, 360, 500);
        sliders.ShowBrightness(70);
        var slider = Stand.All<PanelSlider>(s.View).First(x => AutomationProperties.GetName(x) == "Brightness");
        Press(slider, Key.Right);
        Press(slider, Key.PageDown);
        Assert.Equal(62, slider.Value);
        Press(Part(s, "Dim the screen"), Key.Enter);
        Click(Part(s, "Brighten the screen"));
        Assert.Equal([72, 62, 10, 62], screen.Set);

        void Until(Func<bool> done) { for (var i = 0; i < 100 && !done(); i++) Stand.Settle(20); Assert.True(done()); }
        _ = sliders.RefreshOutputs();
        Until(() => s.Shown().Contains("Choose"));
        Click(Part(s, "Switch output device"));
        Click(Part(s, "Use: Television"));
        Until(() => s.Shown().Contains("Television"));
        Assert.Equal("c", playing);
        devices.RemoveAt(1);
        _ = sliders.RefreshOutputs();
        Until(() => s.Shown().Contains("Switch"));
        Click(Part(s, "Switch output device"));
        Until(() => s.Shown().Contains("Speakers"));
        Assert.Equal("a", playing);
    });

    private static ResourceDictionary Colours() { var c = new ResourceDictionary(); ShellTheme.Apply(c, false); return c; }

    private static Border Part(Stand s, string name)
    {
        s.View.UpdateLayout();
        return Stand.All<Border>(s.View).First(b => AutomationProperties.GetName(b) == name);
    }

    private static void Click(Border b) => b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });

    [Fact]
    public void EveryColourItUsesExists() => Stand.Run(() =>
    {
        var colours = new ResourceDictionary();
        ShellTheme.Apply(colours, false);
        var folder = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !System.IO.File.Exists(System.IO.Path.Combine(folder.FullName, "NotWin.sln"))) folder = folder.Parent;
        Assert.NotNull(folder);
        var used = System.IO.Directory.GetFiles(System.IO.Path.Combine(folder.FullName, "src", "NotWin", "Panel"), "*.cs")
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(System.IO.File.ReadAllText(f), "\"(Shell\\.\\w+)\"").Select(m => m.Groups[1].Value)).Distinct().ToList();
        Assert.Contains("Shell.Disc", used);
        Assert.All(used, k => Assert.True(colours.Contains(k), k));
    });

    private static Border Framed(QuickPanelView view, bool light)
    {
        var colours = new ResourceDictionary();
        ShellTheme.Apply(colours, light);
        var b = new Border { CornerRadius = new(32), Padding = new(16), BorderThickness = new(1), Resources = colours, Child = view }.Themed(Border.BackgroundProperty, "Shell.Glass");
        b.SetResourceReference(Border.BorderBrushProperty, "Shell.Line");
        return b;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryControlIsThere(bool light) => Stand.Run(() =>
    {
        var view = new QuickPanelView();
        var tiles = new TilesSection(view.TilesHost);
        var backends = new Dictionary<string, Fake>();
        IReadOnlyList<string>? chosen = null;
        var quick = new QuickToggles(view.TogglesHost, id => backends[id] = new Fake(id is "dark" or "awake" ? ToggleState.On : ToggleState.Off), () => chosen, x => chosen = x);
        using var tray = new TrayStatusService();
        var sliders = new SlidersSection(view.SlidersHost, tray, new BrightnessService(), new Sounds());
        var settings = new ShellSettings { BannerTipDismissed = true };
        var notes = new NotificationsSection(view.NotificationsHost, new NotificationService(), () => settings, f => settings = f(settings), () => { }, () => false);
        view.ShowTime(new DateTime(2026, 12, 23, 6, 47, 0));
        view.ShowBattery(true, 82, true);
        tiles.Tiles.Wifi.SetOn(true, "Home network 5G");
        tiles.Tiles.Bluetooth.SetOn(false, "Off");
        quick.Refresh();
        sliders.ShowBrightness(70);
        sliders.ShowOutput("Headphones (Bluetooth)", true);
        var now = DateTimeOffset.Now;
        notes.Render(NotificationGroups.Build([
            new(1, "notwin.test.messages", "Messages", "Are we still on for lunch?", now.AddMinutes(-4)), new(2, "notwin.test.messages", "Messages", "I can bring the plans", now.AddMinutes(-9)),
            new(3, "notwin.test.mail", "Mail", "Your parcel arrives tomorrow between 9 and 12", now.AddHours(-2))]), available: true);

        using var s = new Stand(Framed(view, light), 400, 900);
        sliders.Apps.Open(true);
        Stand.Settle(300);
        var shown = s.Shown();
        foreach (var word in new[] { "Wi-Fi", "Home network 5G", "Bluetooth", "Off", "Dark", "Night light", "Awake", "Mic", "Private", "Headphones", "Switch", "Notifications", "Clear all", "Messages", "1 more", "Mail", "82% charging" })
            Assert.Contains(word, shown);
        Assert.Contains("06:47", s.Numbers());
        Assert.Contains("70", s.Numbers());
        foreach (var name in new[] { "NotWin settings", "Wi-Fi", "Wi-Fi list", "Bluetooth", "Bluetooth list", "Mute", "Switch output device", "Dismiss Messages", "Dismiss Mail", "Dark: on", "Mic: off" }) Part(s, name);
        s.Save("quick-" + (light ? "light" : "dark"), light ? Brushes.LightSteelBlue : Brushes.DarkSlateGray);

        var asked = 0;
        view.SettingsWanted += () => asked++;
        Click(Part(s, "NotWin settings"));
        Assert.Equal(1, asked);
        Click(Part(s, "Mic: off"));
        Stand.Settle(50);
        Assert.Equal(1, backends["mic"].Flips);
        Part(s, "Mic: on");
        backends["dark"].State = ToggleState.Off;
        backends["dark"].Tell(); // Windows changed it
        Stand.Settle(50);
        Part(s, "Dark: off");
        // choosing what is shown
        Click(Part(s, "Mute Music"));
        quick.Choose(true);
        Part(s, "Dark: shown");
        Click(Part(s, "Camera: hidden"));
        Click(Part(s, "Mic: shown"));
        s.Save("quick-choose-" + (light ? "light" : "dark"), light ? Brushes.LightSteelBlue : Brushes.DarkSlateGray);
        Assert.Equal(["dark", "nightlight", "awake", "notifs", "camera"], chosen);
        Click(Part(s, "Done"));
        Stand.Settle(50);
        Part(s, "Camera: off");
        Assert.DoesNotContain(Stand.All<Border>(s.View), b => AutomationProperties.GetName(b).StartsWith("Mic", StringComparison.Ordinal));
        quick.Closed();
        Assert.All(backends.Values, b => Assert.True(b.Disposed));
    }, light);

    [Fact]
    public void SaysWhenThereIsNothing() => Stand.Run(() =>
    {
        var view = new QuickPanelView();
        var settings = new ShellSettings { BannerTipDismissed = true };
        var notes = new NotificationsSection(view.NotificationsHost, new NotificationService(), () => settings, f => settings = f(settings), () => { }, () => false);
        view.ShowBattery(false, 0, false);
        notes.Render([], available: true);
        using var s = new Stand(Framed(view, false), 400, 300);
        Assert.Contains("No notifications", s.Shown());
        Assert.DoesNotContain("Clear all", s.Shown());
        Assert.DoesNotContain("battery", s.Shown());
    });

    [Theory]
    [InlineData(211, 76, 120, WindowsBar.Unsettled)] // measured at 125 %
    [InlineData(266, 76, 120, WindowsBar.Brightness)]
    [InlineData(292, 77, 120, WindowsBar.Volume)]
    [InlineData(213, 61, 96, WindowsBar.Brightness)]
    [InlineData(426, 122, 192, WindowsBar.Brightness)]
    [InlineData(351, 92, 144, WindowsBar.Volume)]
    [InlineData(1920, 1080, 120, WindowsBar.None)]
    [InlineData(266, 200, 120, WindowsBar.None)]
    [InlineData(0, 0, 120, WindowsBar.None)]
    [InlineData(266, 76, 0, WindowsBar.None)]
    public void TellsWindowsBarsApart(int w, int h, int dpi, WindowsBar bar) => Assert.Equal(bar, BrightnessBarHook.Kind(w, h, dpi));
}
