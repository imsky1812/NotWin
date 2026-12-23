using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using NotWin.Panel;

namespace NotWin.Tests;

/// <summary>What a screen reader finds: everything that can be pressed is a button with a name.</summary>
[Collection("WidgetTheme")] // the theme is app-wide
public sealed class ReadAloudTests
{
    [Fact]
    public void APressablePart_IsAButton() => Stand.Run(() =>
    {
        WidgetGalleryTests.LoadFonts();
        var peer = UIElementAutomationPeer.CreatePeerForElement(PanelParts.Pill("Sort", () => { }));
        Assert.NotNull(peer);
        Assert.Equal(("Sort", AutomationControlType.Button), (peer.GetName(), peer.GetAutomationControlType()));
    });

    private static AutomationPeer? PeerOf(UIElement e) => UIElementAutomationPeer.CreatePeerForElement(e);

    [Fact]
    public void ANameComesFromTheTooltipOrTheWords() => Stand.Run(() =>
    {
        Border Hand(UIElement? child, string? tip) => new() { Cursor = System.Windows.Input.Cursors.Hand, Child = child, ToolTip = tip };
        Assert.Equal("Next", PeerOf(Hand(null, "Next"))!.GetName());
        var row = Hand(new StackPanel { Children = { new TextBlock { Text = "Up next" }, new Notch.DotMatrix { Text = "12" }, new TextBlock { Text = "unseen", Visibility = Visibility.Collapsed } } }, null);
        row.Measure(new Size(200, 200));
        Assert.Equal("Up next 12", PeerOf(row)!.GetName());
    });

    [Fact]
    public void APlainShape_IsNotReadOut() => Stand.Run(() => Assert.Null(PeerOf(new Border())));

    [Fact]
    public void Dots_AreReadAsText() => Stand.Run(() =>
    {
        var peer = PeerOf(new Notch.DotMatrix { Text = "21:07" })!;
        Assert.Equal(("21:07", AutomationControlType.Text), (peer.GetName(), peer.GetAutomationControlType()));
    });

    [Fact]
    public void AReaderCanPressIt_Once() => Stand.Run(() =>
    {
        var pressed = 0;
        var b = new Border { Cursor = System.Windows.Input.Cursors.Hand };
        b.MouseLeftButtonUp += (_, _) => pressed++;
        ((System.Windows.Automation.Provider.IInvokeProvider)PeerOf(b)!.GetPattern(PatternInterface.Invoke)!).Invoke();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        Assert.Equal(1, pressed);
    });

    /// <summary>What can be pressed in it but would only be read out as "button".</summary>
    internal static IEnumerable<string> Nameless(DependencyObject root)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is UIElement { Visibility: not Visibility.Visible }) continue;
            if (child is FrameworkElement { IsHitTestVisible: true } e and not System.Windows.Controls.Primitives.RepeatButton and not System.Windows.Controls.Primitives.Thumb
                && (Theme.Reading.IsButton(e) || e is Button or Slider or TextBox) && PeerOf(e) is var peer && string.IsNullOrWhiteSpace(peer?.GetName()))
                yield return $"{e.GetType().Name} {e.ActualWidth:0}x{e.ActualHeight:0} {(peer is null ? "(unseen) " : "")}in {string.Join(" < ", Up(e).Take(5))}";
            foreach (var deeper in Nameless(child)) yield return deeper;
        }
    }

    private static IEnumerable<string> Up(DependencyObject e)
    {
        while ((e = System.Windows.Media.VisualTreeHelper.GetParent(e)) is not null) yield return e.GetType().Name + (e is FrameworkElement { Name.Length: > 0 } f ? "#" + f.Name : "");
    }

    internal static void Check(DependencyObject root, string what)
    {
        var found = Nameless(root).ToList();
        if (found.Count == 0) return;
        if (Environment.GetEnvironmentVariable("NOTWIN_NAMELESS") is { Length: > 0 } file) lock (typeof(ReadAloudTests)) System.IO.File.AppendAllLines(file, found.Select(f => what + ": " + f));
        else Assert.Fail(what + " has buttons without a name:\n" + string.Join("\n", found.Distinct()));
    }

    [Fact]
    public void EditBar_OffersUndoOnlyWhenThereIsSomethingToUndo() => Stand.Run(() =>
    {
        WidgetGalleryTests.LoadFonts();
        foreach (var undo in new Action?[] { null, () => { } })
        {
            var bar = Widgets.EditBackdrop.Overlay(1000, 200, () => { }, _ => { }, () => { }, undo);
            bar.Measure(new Size(1000, 200)); // a Stand would end this thread's dispatcher
            bar.Arrange(new Rect(0, 0, 1000, 200));
            bar.UpdateLayout();
            Check(bar, "edit bar");
            var names = Stand.All<Border>(bar).Where(Theme.Reading.IsButton).Select(Theme.Reading.NameOf).ToList();
            Assert.Equal(undo is not null, names.Contains("Undo"));
            Assert.Contains("Tidy up", names);
            if (Environment.GetEnvironmentVariable("NOTWIN_GALLERY") is { Length: > 0 } dir) WidgetGalleryTests.Save(bar, 1000, 200, false, System.IO.Path.Combine(dir, "editbar.png"));
        }
    });

    [Fact]
    public void Settings_EveryButtonHasAName_AndCanBeReachedWithTab() => Stand.Run(() =>
    {
        WidgetGalleryTests.LoadFonts();
        var make = typeof(Settings.SettingsWindow).GetConstructors(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Single();
        var on = false;
        var widgets = new Settings.SettingsWindow.WidgetOptions(_ => { }, () => { }, () => true, _ => Task.CompletedTask) { Accent = () => null, SetAccent = _ => { } };
        var given = make.GetParameters().Select(p => p.Name switch
        {
            "settings" => () => new Core.ShellSettings(),
            "setStart" => (Action<bool>)(v => on = v),
            "setKeep" => (Action<bool>)(_ => { }),
            "saveWeather" => (Action<Core.Forecast.WeatherPlace>)(_ => { }),
            "quit" => (Action)(() => { }),
            "widgets" => widgets,
            "effects" => new Settings.SettingsWindow.DockEffects(_ => { }, _ => { }, new([new("Clipboard history", () => true, _ => { })], null)),
            _ => (object?)null,
        }).ToArray();
        var window = (Window)make.Invoke(given); // never shown
        var root = (FrameworkElement)window.Content;
        window.Content = null;
        Theme.Plate.SetKeys(root, Theme.Plate.GetKeys(window));
        using var s = new Stand(root, 860, 900); // checks the names
        var pressable = Stand.All<Border>(root).Where(Theme.Reading.IsButton).ToList();
        s.Save("settings");
        Assert.True(pressable.Count > 6);
        Assert.All(pressable, b => Assert.True(b.Focusable, Theme.Reading.NameOf(b)));
        Assert.Contains(pressable, b => Theme.Reading.NameOf(b).EndsWith(" off", StringComparison.Ordinal));
        window.Close();
    });

    /// <summary>How far apart two colours are, 1 to 21 (WCAG); small text needs 4.5.</summary>
    private static double Contrast(System.Windows.Media.Brush a, System.Windows.Media.Brush b)
    {
        static double Light(System.Windows.Media.Brush x)
        {
            var c = ((System.Windows.Media.SolidColorBrush)x).Color;
            static double L(byte v) => v / 255.0 is var s && s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
        }
        var (x, y) = (Light(a), Light(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SmallGreyWords_CanBeRead(bool light) => Stand.Run(() =>
    {
        var before = Widgets.WidgetTheme.Light;
        Widgets.WidgetTheme.Apply(light);
        try
        {
            var pairs = new (string, System.Windows.Media.Brush, System.Windows.Media.Brush)[]
            {
                ("widget", Widgets.WidgetTheme.Dim, Widgets.WidgetTheme.Card), ("widget accent", Widgets.WidgetTheme.AccentText, Widgets.WidgetTheme.Card),
                ("notch", Notch.Dashboard.DashChrome.Dim, light ? System.Windows.Media.Brushes.White : System.Windows.Media.Brushes.Black),
                ("notch accent", Notch.Dashboard.DashChrome.AccentText, light ? System.Windows.Media.Brushes.White : System.Windows.Media.Brushes.Black),
                ("app", Theme.Look.Dim, Theme.Look.Card),
            };
            var poor = pairs.Select(p => (p.Item1, Contrast(p.Item2, p.Item3))).Where(p => p.Item2 < 4.5).ToList();
            Assert.True(poor.Count == 0, string.Join("; ", poor.Select(p => $"{p.Item1} {p.Item2:0.00}")));
        }
        finally { Widgets.WidgetTheme.Apply(before); }
    }, light);
}
