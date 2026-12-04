using NotWin.Notifications;

namespace NotWin.Tests;

public sealed class UpdateNotificationTests
{
    [Fact]
    public async Task AddUpdate_lists_one_update_item_with_sentinel_appid()
    {
        using var s = new NotificationService();
        s.AddUpdate("NotWin v1.5.4 is available");
        s.AddUpdate("NotWin v1.5.5 is available"); // replaces, not stacks

        var all = await s.GetAllAsync();
        var updates = all.Where(i => i.AppId == NotificationService.UpdateAppId).ToList();
        Assert.Single(updates);
        Assert.Contains("1.5.5", updates[0].Text);
    }

    [Fact]
    public void RaiseUpdateClicked_fires_event()
    {
        using var s = new NotificationService();
        var fired = false;
        s.UpdateClicked += () => fired = true;
        s.RaiseUpdateClicked();
        Assert.True(fired);
    }
}
