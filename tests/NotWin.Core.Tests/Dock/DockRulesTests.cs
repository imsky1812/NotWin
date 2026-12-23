using NotWin.Core.Dock;
using NotWin.Core.Launcher;
using NotWin.Core.Panel;

namespace NotWin.Core.Tests.Dock;

public sealed class DockRulesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
    private static AppWindow W(int h, bool front = false, string app = "Chat") => new(h, app, "w" + h, @"C:\chat.exe", front);
    private static DockItem App(params AppWindow[] w) => new("Chat", "Chat app", null, true, w);
    private static NotificationItem Note(int minute, string app = "Chat", string name = "x") => new((uint)minute, app, name, "", T0.AddMinutes(minute));

    [Fact]
    public void Next_GoesRound_AndStartsAtTheFirst()
    {
        Assert.Null(DockRules.Next([]));
        Assert.Equal(1, DockRules.Next([W(1), W(2)])!.Handle);
        Assert.Equal(2, DockRules.Next([W(1, true), W(2)])!.Handle);
        Assert.Equal(1, DockRules.Next([W(1), W(2, true)])!.Handle);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, "1")]
    [InlineData(9, "9")]
    [InlineData(10, "9+")]
    public void Badge(int n, string? says) => Assert.Equal(says, DockRules.Badge(n));

    [Fact]
    public void RecentIds_OwnId_ThenPathWithTheKnownFolder()
    {
        (string, string)[] folders = [(@"C:\Windows", "{W}"), (@"C:\Windows\System32", "{S}"), (@"C:\Program Files", "{P}"), ("", "{none}")];
        Assert.Equal(["Chrome", @"{P}\G\chrome.exe"], DockRules.RecentIds("Chrome", @"C:\Program Files\G\chrome.exe", folders));
        Assert.Equal([@"{S}\mspaint.exe"], DockRules.RecentIds(@"c:\windows\system32\mspaint.exe", @"C:\Windows\System32\mspaint.exe", folders));
        Assert.Equal([@"C:\Program Files (x86)\a.exe"], DockRules.RecentIds("", @"C:\Program Files (x86)\a.exe", folders)); // not "Program Files"
        Assert.Empty(DockRules.RecentIds("pid:12", null, folders));
    }

    [Fact]
    public void Unread_CountsOnlyWhatCameSinceTheAppWasInFront()
    {
        var u = new UnreadCounts(T0);
        NotificationItem[] all = [Note(-5), Note(1), Note(2), Note(3, "Other")];
        Assert.Equal(2, u.Count(all, App(W(1)), T0.AddMinutes(4)));        // not the one from before NotWin started
        Assert.Equal(0, u.Count(all, App(W(1, true)), T0.AddMinutes(5)));  // opened
        Assert.Equal(0, u.Count(all, App(W(1)), T0.AddMinutes(6)));        // left again: they were seen
        Assert.Equal(1, u.Count([.. all, Note(7)], App(W(1)), T0.AddMinutes(8)));
    }

    [Fact]
    public void Unread_MatchesByIdWindowOrName_NeverNotWinsOwn()
    {
        var u = new UnreadCounts(T0);
        var byPath = new DockItem(@"c:\chat.exe", "Chat app", null, true, [W(1, app: "Com.Chat")]);
        Assert.Equal(1, u.Count([Note(1, "Com.Chat")], byPath, T0));
        Assert.Equal(1, u.Count([Note(1, "whatever", "chat APP")], byPath, T0));
        Assert.Equal(0, u.Count([Note(1, "", "Chat app")], byPath, T0));
    }

    [Fact]
    public void Attention_LastsUntilTheAppIsInFront_OrTheWindowIsGone()
    {
        var a = new AttentionList();
        Assert.False(a.Ask(9, [W(1)]));       // not a window of the dock
        Assert.False(a.Ask(1, [W(1, true)])); // already in front
        Assert.True(a.Ask(1, [W(1)]));
        Assert.True(a.Wants(App(W(1))));
        Assert.False(a.Wants(App(W(1, true))));
        Assert.False(a.Wants(App(W(1))));
        a.Ask(1, [W(1)]);
        a.Keep([]);
        Assert.False(a.Wants(App(W(1))));
    }

    [Fact]
    public void Drag_WaitsOverOneIcon_ThenAgainForTheNextWindow()
    {
        var d = new DragDwell();
        static TimeSpan Ms(int n) => TimeSpan.FromMilliseconds(n);
        Assert.False(d.Update(null, Ms(0)));
        Assert.Null(d.NextCheckAt);
        Assert.False(d.Update("a", Ms(0)));
        Assert.False(d.Update("a", Ms(499)));
        Assert.True(d.Update("a", Ms(500)));
        Assert.False(d.Update("a", Ms(1500)));
        Assert.True(d.Update("a", Ms(1600)));
        Assert.False(d.Update("b", Ms(1700))); // another icon starts afresh
        Assert.False(d.Update(null, Ms(5000)));
        Assert.Null(d.NextCheckAt);
    }

    private const uint Win = 0x5B, Shift = 0xA0, Ctrl = 0xA2, Three = 0x33;

    [Fact]
    public void WinNumber_OpensTheApp_AndKeepsStartClosed()
    {
        var d = new LoneWinDetector { NumberKeys = true };
        d.OnKey(Win, true, false);
        var v = d.OnKey(Three, true, false);
        Assert.Equal((true, 3, false), (v.Swallow, v.AppNumber, v.NewWindow));
        Assert.Equal(0, d.OnKey(Three, true, false).AppNumber); // held down: once
        Assert.True(d.OnKey(Three, false, false).Swallow);
        v = d.OnKey(Win, false, false);
        Assert.Equal((true, false), (v.InjectMaskFirst, v.OpenLauncher));
    }

    [Fact]
    public void WinShiftNumber_IsANewWindow_OtherCombosStayWindows()
    {
        var d = new LoneWinDetector { NumberKeys = true };
        d.OnKey(Win, true, false);
        d.OnKey(Shift, true, false);
        Assert.True(d.OnKey(Three, true, false).NewWindow);
        d.OnKey(Three, false, false);
        d.OnKey(Ctrl, true, false);
        Assert.False(d.OnKey(Three, true, false).Swallow);
        var off = new LoneWinDetector();
        off.OnKey(Win, true, false);
        Assert.False(off.OnKey(Three, true, false).Swallow);
        Assert.False(new LoneWinDetector { NumberKeys = true }.OnKey(Three, true, false).Swallow); // a plain 3
    }

    [Fact]
    public void Switches_AreOnByDefault() => Assert.True(new ShellSettings() is { DockNumbers: true, DockUnread: true });
}
