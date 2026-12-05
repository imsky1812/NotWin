using NotWin.Widgets;

namespace NotWin.Tests;

// Night light (2026-12-05): the blob transform reproduces exactly what Windows writes (state byte 0x13/0x15 + the
// 0x10 0x00 marker), so it is always a valid, reversible blob. Sample is a real OFF blob read from a Windows 11 PC.
public sealed class NightLightToggleTests
{
    private static byte[] Off() =>
    [
        0x43, 0x42, 0x01, 0x00, 0x0A, 0x02, 0x01, 0x00, 0x2A, 0x06, 0xA1, 0xF0, 0xDB, 0xD6, 0x06, 0x2A,
        0x2B, 0x0E, 0x13, 0x43, 0x42, 0x01, 0x00, 0xD0, 0x0A, 0x02, 0xC6, 0x14, 0xAD, 0xC1, 0xA8, 0xC5,
        0x98, 0x8A, 0xD8, 0xEE, 0x01, 0x00, 0x00, 0x00, 0x00,
    ];

    [Fact]
    public void TurningOn_FlipsTheStateByte_AndInsertsTheMarker()
    {
        var on = NightLightToggle.Transform(Off(), on: true);
        Assert.NotNull(on);
        Assert.Equal(0x15, on![18]);          // state byte on
        Assert.Equal(0x10, on[23]);           // marker inserted after the second header
        Assert.Equal(0x00, on[24]);
        Assert.Equal(Off().Length + 2, on.Length);
    }

    [Fact]
    public void OnThenOff_RoundTripsToTheOriginalBlob()
    {
        var on = NightLightToggle.Transform(Off(), on: true)!;
        var off = NightLightToggle.Transform(on, on: false);
        Assert.Equal(Off(), off);
    }

    [Fact]
    public void AlreadyInState_ReturnsNull()
    {
        Assert.Null(NightLightToggle.Transform(Off(), on: false)); // already off
        var on = NightLightToggle.Transform(Off(), on: true)!;
        Assert.Null(NightLightToggle.Transform(on, on: true));     // already on
    }

    [Fact]
    public void UnknownShape_ReturnsNull()
    {
        Assert.Null(NightLightToggle.Transform([0x00, 0x01, 0x02], on: true));           // too short
        var bad = Off();
        bad[0] = 0x00;                                                                    // broken magic
        Assert.Null(NightLightToggle.Transform(bad, on: true));
    }

    // Stamp rewrites the "state changed at" Unix-seconds timestamp (bytes 10-14) so Windows sees a fresh change and
    // actually re-tints the screen; everything else in the blob is left exactly as it was, and the length never moves.
    [Fact]
    public void Stamp_WritesTheGivenTimeIntoTheTimestamp_LeavingTheRestUnchanged()
    {
        var before = Off();
        const long when = 1_796_000_000; // some Unix second in the current era

        var after = NightLightToggle.Stamp(before, when);

        Assert.NotNull(after);
        Assert.Equal(before.Length, after!.Length);
        Assert.Equal(when, DecodeVarint(after, 10));
        for (var i = 0; i < after.Length; i++)
            if (i is < 10 or > 14) Assert.Equal(before[i], after[i]); // only the 5 timestamp bytes changed
    }

    [Fact]
    public void Stamp_UnknownShape_ReturnsNull() =>
        Assert.Null(NightLightToggle.Stamp([0x00, 0x01, 0x02], 1_796_000_000));

    private static long DecodeVarint(byte[] d, int at)
    {
        long value = 0;
        var shift = 0;
        for (var i = at; i < d.Length; i++, shift += 7)
        {
            value |= (long)(d[i] & 0x7F) << shift;
            if ((d[i] & 0x80) == 0) break;
        }
        return value;
    }
}
