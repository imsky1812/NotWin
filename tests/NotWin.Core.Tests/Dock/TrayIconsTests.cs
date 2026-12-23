using System.Buffers.Binary;
using System.Text;
using NotWin.Core.Dock;

namespace NotWin.Core.Tests.Dock;

public sealed class TrayIconsTests
{
    private static byte[] Data(uint verb, uint flags, uint window = 0x1234, uint id = 7, string tip = "", uint state = 0, uint mask = 0, uint version = 0, Guid guid = default, uint icon = 5)
    {
        var d = new byte[1484];
        void U(int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(at), v);
        U(0, 0x34753423); U(4, verb); U(8, 956); U(12, window); U(16, id); U(20, flags); U(24, 0x8001); U(28, icon);
        Encoding.Unicode.GetBytes(tip).CopyTo(d, 32);
        U(288, state); U(292, mask); U(808, version);
        guid.ToByteArray().CopyTo(d, 944);
        return d;
    }
    private static TrayNote Note(uint verb, uint flags = 7, uint window = 0x1234, uint id = 7, string tip = "Chat", uint state = 0, uint mask = 0, uint version = 0, Guid guid = default, uint icon = 5) =>
        TrayNote.Read(Data(verb, flags, window, id, tip, state, mask, version, guid, icon))!;

    [Fact]
    public void Read_TakesOnlyWhatTheFlagsName()
    {
        var n = Note(0);
        Assert.Equal((TrayVerb.Add, (nint)0x1234, 7u, (uint?)0x8001, (nint?)5, "Chat"), (n.Verb, n.Window, n.Id, n.Callback, n.Icon, n.Tip));
        Assert.Null(n.Hidden);
        n = Note(1, 0);
        Assert.True(n is { Callback: null, Icon: null, Tip: null, Hidden: null });
        Assert.True(Note(1, 8, state: 1, mask: 1).Hidden);
        Assert.Null(Note(1, 8, state: 1, mask: 2).Hidden); // another state
        Assert.Equal((nint)(-16), Note(0, icon: 0xFFFFFFF0).Icon);
    }

    [Fact]
    public void Read_RefusesAnythingElse()
    {
        Assert.Null(TrayNote.Read([]));
        Assert.Null(TrayNote.Read(new byte[1484]));
        Assert.Null(TrayNote.Read(Data(0, 7).AsSpan(0, 100)));
        Assert.Null(TrayNote.Read(Data(9, 7)));
    }

    [Fact]
    public void List_AddsChangesAndRemoves_InOrder()
    {
        var l = new TrayList();
        Assert.Equal((true, true), l.Apply(Note(0), "a", true));
        Assert.Equal((true, true), l.Apply(Note(0, id: 8), "b", false)); // Windows had it already: NotWin takes it all the same
        Assert.Equal((true, false), l.Apply(Note(1), "a", true));
        Assert.Equal((true, true), l.Apply(Note(1, tip: "2 new"), "a", true));
        Assert.Equal((true, true), l.Apply(Note(1, 0) with { Tip = "3 new" }, null, true));
        Assert.Equal(("3 new", "a"), (l.Shown[0].Tip, l.Shown[0].Picture)); // no picture named: the old one stays
        Assert.Equal((true, false), l.Apply(Note(4, version: 4), null, true));
        Assert.Equal(4u, l.Shown[0].Version);
        l.Apply(Note(1, 8, state: 1, mask: 1), null, true);
        Assert.Equal([8u], l.Shown.Select(i => i.Id));
        Assert.True(l.Apply(Note(2, id: 8), null, true).Changed);
        Assert.Empty(l.Shown);
    }

    [Fact]
    public void List_KnowsLateIcons_AndForgetsDeadOnes()
    {
        var l = new TrayList();
        Assert.False(l.Apply(Note(1), "a", false).Accepted); // nobody knows it
        Assert.True(l.Apply(Note(1), "a", true).Changed);    // Windows does: it was there before NotWin
        Assert.False(l.Prune(_ => true));
        Assert.True(l.Prune(_ => false));
        Assert.Empty(l.Shown);
    }

    [Fact]
    public void List_GuidNamesTheIcon_AndTheDocksOwnAreLeftOut()
    {
        var l = new TrayList();
        var g = Guid.NewGuid();
        l.Apply(Note(0, 0x27, guid: g), "a", true);
        l.Apply(Note(0, 0x27, window: 99, guid: g), "b", true); // started again
        Assert.Equal((nint)99, Assert.Single(l.Shown).Window);
        l.Apply(Note(0, 0x27, guid: new("7820ae73-23e3-4229-82c1-e41cb67d5b9c")), "sound", true);
        Assert.Single(l.Shown);
    }

    [Fact]
    public void Presses_AsTheProgramExpectsThem()
    {
        var l = new TrayList();
        l.Apply(Note(0), "a", true);
        Assert.Equal([((nint)7, (nint)0x202)], TrayPresses.Messages(l.Shown[0], TrayPress.LeftUp, 10, 20));
        l.Apply(Note(4, version: 4), null, true);
        var at = (nint)(20 << 16 | 10);
        Assert.Equal([(at, (nint)(7 << 16 | 0x205)), (at, (nint)(7 << 16 | 0x7B))], TrayPresses.Messages(l.Shown[0], TrayPress.RightUp, 10, 20));
        Assert.Equal(unchecked((nint)0xFFF6FFFBL), TrayPresses.Messages(l.Shown[0], TrayPress.LeftDown, -5, -10).Single().W); // a screen to the left
    }
}
