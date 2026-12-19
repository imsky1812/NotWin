using NotWin.Core.Notch;

namespace NotWin.Core.Tests.Notch;

/// <summary>
/// The "notifs" toggle (user 2026-12-13): when on, the notch shows which app notified but hides the body.
/// <see cref="NotchNotification.Redacted"/> is the pure transform behind it.
/// </summary>
public sealed class NotificationPrivacyTests
{
    [Fact]
    public void Redacted_KeepsAppIdAndName_HidesBody()
    {
        var n = new NotchNotification("app.signal", "Signal", "Meet at 7");
        var r = n.Redacted();

        Assert.Equal("app.signal", r.AppId);   // the icon still resolves
        Assert.Equal("Signal", r.AppName);      // you still see which app
        Assert.NotEqual("Meet at 7", r.Text);   // the content is gone
        Assert.False(string.IsNullOrWhiteSpace(r.Text)); // a deliberate placeholder, not an empty line
    }
}
