using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Shapes;
using NotWin.Apps;
using NotWin.Apps.Calc;
using NotWin.Apps.Notes;
using NotWin.Apps.Tasks;
using NotWin.Theme;

namespace NotWin.Tests;

/// <summary>A window's close button is a red dot; its cross comes with the pointer (user 2026-12-24).</summary>
[Collection("WidgetTheme")]
public sealed class CloseDotTests
{
    private static Path Cross(Chip b) => ((Grid)b.Content).Children.OfType<Path>().Single();
    private static void Mouse(UIElement e, RoutedEvent what) => e.RaiseEvent(new MouseEventArgs(InputManager.Current.PrimaryMouseDevice, 0) { RoutedEvent = what });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheCrossComesWhenThePointerIsOverAnyOfTheButtons(bool light) => Stand.Run(() =>
    {
        var closed = 0;
        var close = Look.CloseDot(() => closed++);
        var row = Look.Row(Look.Round("min", "Minimise", () => { }), Look.Round("max", "Maximise", () => { }), close);
        using var s = new Stand(new Grid { Background = Look.Window, Children = { row } }, 160, 60);
        Assert.Equal("Close", AutomationProperties.GetName(close));
        Assert.Equal(0, Cross(close).Opacity);
        s.Save("close-rest" + (light ? "-light" : ""));

        Mouse(row, UIElement.MouseEnterEvent);
        Stand.Wait(() => Cross(close).Opacity == 1);
        s.Save("close-over" + (light ? "-light" : ""));

        Mouse(row, UIElement.MouseLeaveEvent);
        Stand.Wait(() => Cross(close).Opacity == 0);

        close.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(1, closed);
    }, light);

    [Fact]
    public void AloneItOnlyMindsItself() => Stand.Run(() =>
    {
        var close = Look.CloseDot(() => { }, 30);
        var head = new DockPanel { Children = { close, new TextBlock { Text = "SETTINGS" } } };
        using var s = new Stand(head, 300, 40);
        Mouse(head, UIElement.MouseEnterEvent);
        Stand.Settle();
        Assert.Equal(0, Cross(close).Opacity);
        Mouse(close, UIElement.MouseEnterEvent);
        Stand.Wait(() => Cross(close).Opacity == 1);
    });

    [Theory] // one window for each test's thread
    [InlineData("Calculator")]
    [InlineData("Notepad")]
    [InlineData("Tasks")]
    public void ThePrograms(string which) => Stand.Run(() =>
    {
        AppView v = which switch { "Calculator" => new CalculatorView(), "Notepad" => new NotepadView(), _ => new TasksView() };
        using var s = new Stand(v, v.Start.Width, v.Start.Height);
        var close = Stand.All<Chip>(v).Single(c => AutomationProperties.GetName(c) == "Close");
        Assert.Equal(Look.Red.ToString(), ((Grid)close.Content).Children.OfType<Ellipse>().Single().Fill.ToString());
    });
}
