using NotWin.Core.Notch;

namespace NotWin.Core.Tests.Notch;

public sealed class NotchRevealTests
{
    private static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    private static NotchReveal Enabled()
    {
        var r = new NotchReveal();
        r.SetEnabled(true);
        return r;
    }

    [Fact]
    public void Disabled_NeverReveals()
    {
        var r = new NotchReveal();
        r.Pointer(true);
        Assert.False(r.Update(Ms(0)));
        Assert.False(r.Update(Ms(5000)));
        Assert.False(r.Revealed);
    }

    [Fact]
    public void Reveals_AfterTwoSecondsInTheZone()
    {
        var r = Enabled();
        r.Pointer(true);
        Assert.False(r.Update(Ms(0)));
        Assert.Equal(Ms(0) + NotchReveal.Dwell, r.NextCheckAt);
        Assert.False(r.Update(Ms(1999)));
        Assert.True(r.Update(Ms(2000)));
        Assert.True(r.Revealed);
    }

    [Fact]
    public void MovingWithinTheZone_DoesNotResetTheDwell()
    {
        var r = Enabled();
        r.Pointer(true);
        r.Update(Ms(0));
        r.Pointer(true); // a move still inside the zone
        Assert.False(r.Update(Ms(1500)));
        Assert.True(r.Update(Ms(2000))); // still reveals 2s after first entry
    }

    [Fact]
    public void LeavingBeforeTwoSeconds_Cancels()
    {
        var r = Enabled();
        r.Pointer(true);
        r.Update(Ms(0));
        r.Pointer(false);
        Assert.False(r.Update(Ms(1000)));
        r.Pointer(true); // re-enter; the dwell restarts
        r.Update(Ms(1000));
        Assert.False(r.Update(Ms(2500)));
        Assert.True(r.Update(Ms(3000)));
    }

    [Fact]
    public void EnablingWithPointerAlreadyUpThere_WaitsForItToLeaveOnce()
    {
        var r = new NotchReveal();
        r.Pointer(true);
        r.SetEnabled(true); // turned on via the notch button, pointer still on it
        Assert.False(r.Update(Ms(5000))); // does not pop back while the pointer stays
        r.Pointer(false);
        r.Pointer(true);
        r.Update(Ms(5000));
        Assert.True(r.Update(Ms(7000))); // now the dwell works
    }

    [Fact]
    public void RehidesAfterCloseDelay_WhenPointerLeaves()
    {
        var r = Enabled();
        r.Pointer(true);
        r.Update(Ms(0));
        r.Update(Ms(2000)); // revealed
        r.Pointer(false);
        Assert.False(r.Update(Ms(2100))); // this update arms the close timer from 2100
        Assert.True(r.Update(Ms(2500)));   // CloseDelay (400ms) later it re-hides
        Assert.False(r.Revealed);
    }

    [Fact]
    public void Held_KeepsItRevealed_EvenWhenPointerLeaves()
    {
        var r = Enabled();
        r.Pointer(true);
        r.Update(Ms(0));
        r.Update(Ms(2000));
        r.SetHeld(true); // dashboard open
        r.Pointer(false);
        Assert.False(r.Update(Ms(9000)));
        Assert.True(r.Revealed);
        r.SetHeld(false);
        Assert.False(r.Update(Ms(9000))); // arms the close timer from 9000
        Assert.True(r.Update(Ms(9400)));   // CloseDelay (400ms) later it re-hides
        Assert.False(r.Revealed);
    }

    [Fact]
    public void Disabling_ClearsRevealed_Immediately()
    {
        var r = Enabled();
        r.Pointer(true);
        r.Update(Ms(0));
        r.Update(Ms(2000));
        Assert.True(r.Revealed);
        r.SetEnabled(false);
        Assert.False(r.Revealed); // the config change clears it synchronously
    }
}
