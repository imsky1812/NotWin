using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using NotWin.Core.Notch;
using NotWin.Core.Shell;
using NotWin.Notch.Dashboard;
using NotWin.Setup;
using NotWin.Startup;
using NotWin.Theme;

namespace NotWin.Tests;

/// <summary>NotWin's own entry in Start: a greeting, or a window with choices when it runs already (user 2026-12-27).</summary>
[Collection("WidgetTheme")]
public sealed class OpenViewTests
{
    private readonly List<string> _did = [];
    private OpenChoices Choices(string? update = "You're on the latest version.", bool allowed = true, bool canUninstall = true) => new(
        () => { _did.Add("update"); return Task.FromResult(update); }, () => _did.Add("restart"), () => _did.Add("settings"),
        canUninstall ? () => { _did.Add("uninstall"); return Task.FromResult(allowed); } : null);

    private Stand Show(OpenChoices c) => new(new OpenView("1.5.16", c, () => _did.Add("close")), OpenView.Wide, OpenView.Tall);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryChoiceDoesItsOwnThing(bool light) => Stand.Run(() =>
    {
        using var s = Show(Choices());
        s.Save("open" + (light ? "-light" : ""), Look.Window);
        s.Press("Update");
        Assert.Contains("You're on the latest version.", s.Shown());
        s.Press("Restart NotWin");
        s.Press("Settings");
        Assert.Equal(["update", "close", "restart", "close", "settings"], _did);
    }, light);

    [Fact]
    public void AnUpdateOpensItsOwnWindow() => Stand.Run(() =>
    {
        using var s = Show(Choices(update: null));
        s.Press("Update");
        Assert.Equal(["update", "close"], _did);
    });

    [Fact]
    public void UninstallAsksFirst() => Stand.Run(() =>
    {
        using var s = Show(Choices());
        s.Press("Uninstall");
        Assert.Empty(_did);
        s.Save("open-uninstall", Look.Window);
        s.Press("Cancel");
        s.Button("Restart NotWin"); // back at the choices
        s.Press("Uninstall");
        s.Press("Uninstall");
        Assert.Equal(["uninstall", "close"], _did);
    });

    [Fact]
    public void UninstallNotAllowed_SaysSo() => Stand.Run(() =>
    {
        using var s = Show(Choices(allowed: false));
        s.Press("Uninstall");
        s.Press("Uninstall");
        Assert.Equal(["uninstall"], _did);
        Assert.Contains("Nothing was removed", s.Shown());
    });

    [Fact]
    public void NoUninstaller_NoSuchChoice() => Stand.Run(() =>
    {
        using var s = Show(Choices(canUninstall: false));
        Assert.DoesNotContain("Uninstall", s.Shown());
    });

    [Fact]
    public void TheFilmsPlayOneAfterAnother() => Stand.Run(() =>
    {
        Assert.Equal(1, OpenFilms.Share(0, 20));
        Assert.Equal(0.5, OpenFilms.Share(1, (13.1 + 25.6) / 2), 3);
        Assert.Equal(0, OpenFilms.Share(2, 20));
        Assert.True(File.Exists(OpenFilms.File), "the films are not beside the program");

        Motion.Enabled = true;
        var mode = System.Windows.Media.RenderOptions.ProcessRenderMode;
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly; // as in the shell
        try
        {
            using var s = Show(Choices());
            var films = Stand.All<OpenFilms>(s.View).Single();
            var player = films.Player!;
            Assert.True(player.IsMuted);
            Assert.Equal(System.Windows.Interop.RenderMode.Default, System.Windows.Media.RenderOptions.ProcessRenderMode);
            Stand.Wait(() => player.NaturalDuration.HasTimeSpan && player.Position.TotalSeconds > 0.3);
            Assert.Equal(OpenFilms.Starts[^1], player.NaturalDuration.TimeSpan.TotalSeconds, 0.2);
            for (var i = 0; i < 5; i++)
            {
                s.Press(new[] { "Widgets", "Notch", "Dock", "Search", "Theme" }[i] + " film");
                var from = player.Position.TotalSeconds;
                Assert.InRange(from, OpenFilms.Starts[i], OpenFilms.Starts[i + 1]);
                Stand.Settle(1800);
                Assert.True(player.Position.TotalSeconds > from, "it stands still");
                s.Save("open-film-" + (i + 1), Look.Window);
            }
            player.Position = TimeSpan.FromSeconds(OpenFilms.Starts[^1] - 0.4);
            Stand.Wait(() => player.Position.TotalSeconds is > 0.1 and < 10); // and round again
            ((System.Windows.Controls.Grid)films.Parent).Children.Remove(films); // as when the window closes
            Stand.Wait(() => films.Player is null);
            Assert.Equal(System.Windows.Interop.RenderMode.SoftwareOnly, System.Windows.Media.RenderOptions.ProcessRenderMode);
        }
        finally { Motion.Enabled = null; System.Windows.Media.RenderOptions.ProcessRenderMode = mode; }
    });

    [Fact] // Update opens its card while this one closes
    public void TwoCardsAtOnce_TheLastOneGivesTheDrawingBack() => Stand.Run(() =>
    {
        var before = System.Windows.Media.RenderOptions.ProcessRenderMode;
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        Motion.Enabled = true;
        try
        {
            var (a, b) = (new OpenFilms(), new OpenFilms());
            var both = new Grid { Children = { a } };
            using var s = new Stand(both, 200, 150);
            both.Children.Add(b);
            Stand.Wait(() => a.Player is not null && b.Player is not null);
            both.Children.Remove(a);
            Stand.Wait(() => a.Player is null);
            Assert.Equal(System.Windows.Interop.RenderMode.Default, System.Windows.Media.RenderOptions.ProcessRenderMode);
            both.Children.Remove(b);
            Stand.Wait(() => b.Player is null);
            Assert.Equal(System.Windows.Interop.RenderMode.SoftwareOnly, System.Windows.Media.RenderOptions.ProcessRenderMode);
        }
        finally { Motion.Enabled = null; System.Windows.Media.RenderOptions.ProcessRenderMode = before; }
    });

    [Fact]
    public void WithoutAnimations_AStill() => Stand.Run(() =>
    {
        Motion.Enabled = false;
        try
        {
            using var s = Show(Choices());
            Assert.Null(Stand.All<OpenFilms>(s.View).Single().Player);
        }
        finally { Motion.Enabled = null; }
    });

    [Fact]
    public void TheGreeting() => Stand.Run(() =>
    {
        using var s = new Stand(OpenWindow.Hello(), 270, 86);
        Assert.Contains("Welcome back", s.Shown());
        s.Save("welcome", Look.Window);
    });

    [Fact]
    public void TheNotchHasAGearForSettings() => Stand.Run(() =>
    {
        var opened = 0;
        var view = new DashboardView(k => new PlaceholderTile(k));
        view.SettingsClicked += () => opened++;
        view.Show(DashboardLayout.Default, 0, editing: false);
        using var s = new Stand(view.Root, DashboardView.Width, view.Height);
        var gear = Stand.All<PlateRow>(view.Root).Single(r => AutomationProperties.GetName(r) == "NotWin settings");
        gear.RaiseEvent(new MouseButtonEventArgs(InputManager.Current.PrimaryMouseDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        Assert.Equal(1, opened);
        var right = gear.TranslatePoint(new Point(gear.ActualWidth, 0), view.Root).X;
        Assert.InRange(right, view.Root.ActualWidth - 6, view.Root.ActualWidth + 1); // the corner
    });

    [Fact]
    public void OpenedIsKeptWhenNotWinStartsItselfAgain()
    {
        Assert.False(OpenArgs.Wanted([]));
        Assert.True(OpenArgs.Wanted(["--OPEN"]));
        Assert.True(OpenArgs.Wanted(UiAccessRetry.Next(12, 0, opened: true)));
        Assert.False(OpenArgs.Wanted(UiAccessRetry.Next(12, 0)));
        Assert.Equal(12, RestartArgs.WaitFor(UiAccessRetry.Next(12, 0, opened: true)));
        Assert.Equal(1, UiAccessRetry.Attempt(UiAccessRetry.Next(12, 0, opened: true)));
    }

    [Fact] // runs the real script, in a folder of its own
    public void SetupMakesTheStartEntries()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nw start's " + Guid.NewGuid().ToString("N"));
        try
        {
            var app = Path.Combine(dir, "app");
            Directory.CreateDirectory(app);
            foreach (var n in Programs.Names.Select(n => "NotWin." + n).Append("NotWin")) File.WriteAllBytes(Path.Combine(app, n + ".exe"), []);
            var start = Path.Combine(dir, "start");
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe") { ArgumentList = { "-NoProfile", "-NonInteractive", "-Command", Programs.StartEntries(start, app) }, UseShellExecute = false, CreateNoWindow = true })!;
            Assert.True(p.WaitForExit(60000));
            Assert.Equal(0, p.ExitCode);
            Assert.Equal(Programs.Names.Count + 1, Directory.GetFiles(start, "*.lnk").Length);
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            var link = shell.CreateShortcut(Path.Combine(start, "NotWin.lnk"));
            Assert.Equal("--open", (string)link.Arguments);
            Assert.Equal(Path.Combine(app, "NotWin.exe"), (string)link.TargetPath, ignoreCase: true);
        }
        finally { Directory.Delete(dir, true); }
    }
}
