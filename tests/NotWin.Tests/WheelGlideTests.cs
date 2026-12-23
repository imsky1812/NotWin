using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NotWin.Theme;

namespace NotWin.Tests;

[Collection("WidgetTheme")]
public sealed class WheelGlideTests
{
    private static void Wheel(UIElement e, int delta) =>
        e.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = UIElement.MouseWheelEvent });

    private static void Moves(ScrollViewer v, UIElement inside)
    {
        WheelGlide.Install();
        var before = Motion.Enabled;
        Motion.Enabled = true;
        try
        {
            var seen = new List<double> { 0 };
            void See(object? sender, EventArgs e) => seen.Add(v.VerticalOffset);
            System.Windows.Media.CompositionTarget.Rendering += See;
            Wheel(inside, -120);
            Assert.Equal(0, v.VerticalOffset); // no jump
            Stand.Wait(() => v.VerticalOffset > 0);
            var far = Glide(120.0);
            Stand.Wait(() => v.VerticalOffset >= far - 1);
            Stand.Settle();
            Assert.Equal(far, v.VerticalOffset, 1.0);
            System.Windows.Media.CompositionTarget.Rendering -= See;
            Assert.True(seen.Distinct().Count() > 5, "it jumped: " + string.Join(" ", seen.Distinct()));
            Wheel(inside, 1200); // far past the top
            Stand.Wait(() => v.VerticalOffset < 0.01);
        }
        finally { Motion.Enabled = before; }
        static double Glide(double delta) => -Core.Glide.Way((int)delta, SystemParameters.WheelScrollLines);
    }

    [Fact]
    public void Settings_Glides() => Stand.Run(() =>
    {
        var inside = new Border { Height = 2000, Background = System.Windows.Media.Brushes.Gray };
        var v = new ScrollViewer { Content = inside, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
        using var s = new Stand(v, 300, 200);
        Moves(v, inside);
    });

    [Fact]
    public void AllApps_AListByPixels_Glides() => Stand.Run(() =>
    {
        var list = new ListBox { ItemsSource = Enumerable.Range(0, 400).ToList() };
        VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
        VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        using var s = new Stand(list, 300, 200);
        var v = Stand.All<ScrollViewer>(list).First();
        Assert.True(v.CanContentScroll);
        Moves(v, Stand.All<ListBoxItem>(list).First());
    });
}
