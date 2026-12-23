using System.Windows;
using System.Windows.Controls;
using NotWin.Core.Snap;
using NotWin.Snap;

namespace NotWin.Tests;

[Collection("WidgetTheme")]
public class SnapViewTests
{
    [Theory, InlineData(false), InlineData(true)]
    public void ThePlaceUnderThePointerIsPicked(bool light) => Stand.Run(() =>
    {
        var view = new SnapView(SnapLayouts.For(1920, 1080)) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        using var s = new Stand(new Grid { Children = { view } }, 720, 140);
        s.View.UpdateLayout();
        Assert.Null(view.Picked);
        Assert.True(view.Point(new(30, 40)));
        Assert.Equal(new SnapZone(0, 0, 1, 1), view.Picked);
        Assert.True(view.Point(new(19 + 106 + 80, 40)));
        Assert.Equal(new SnapZone(.5, 0, .5, 1), view.Picked);
        Assert.False(view.Point(new(19 + 106 + 81, 41)));
        Assert.True(view.Point(new(19 + 3 * 106 + 80, 65)));
        Assert.Equal(new SnapZone(.5, .5, .5, .5), view.Picked);
        s.Save("snap" + (light ? "-light" : ""));
        Assert.True(view.Point(null));
        Assert.Null(view.Picked);
    }, light);
}
