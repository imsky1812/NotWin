using NotWin.Core.Widgets;
using NotWin.Widgets;

namespace NotWin.Tests;

/// <summary>
/// The notification-privacy toggle backend (user 2026-12-13): a NotWin setting, not a Windows one. It reads and writes
/// through the delegates it is given, is never Blocked / Unavailable, and raises <see cref="IToggleBackend.Changed"/> on a flip.
/// </summary>
public sealed class NotificationPrivacyToggleTests
{
    [Fact]
    public async Task Read_ReflectsTheSetting()
    {
        var on = false;
        var t = new NotificationPrivacyToggle(() => on, v => on = v);

        Assert.Equal(ToggleState.Off, await t.ReadAsync());
        on = true;
        Assert.Equal(ToggleState.On, await t.ReadAsync());
    }

    [Fact]
    public async Task Flip_TogglesTheSetting_AndNotifies()
    {
        var on = false;
        var t = new NotificationPrivacyToggle(() => on, v => on = v);
        var changed = 0;
        t.Changed += () => changed++;

        await t.FlipAsync();
        Assert.True(on);
        Assert.Equal(1, changed);

        await t.FlipAsync();
        Assert.False(on);
        Assert.Equal(2, changed);
    }
}
