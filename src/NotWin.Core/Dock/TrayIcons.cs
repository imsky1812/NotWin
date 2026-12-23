using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace NotWin.Core.Dock;

public enum TrayVerb { Add, Modify, Delete, Focus, SetVersion }

/// <summary>What a program tells the taskbar about its tray icon (Shell_NotifyIcon). Null = this message does not say. Tips are never logged.</summary>
public sealed record TrayNote(TrayVerb Verb, nint Window, uint Id, Guid Guid, uint? Callback, nint? Icon, string? Tip, bool? Hidden, uint Version)
{
    private const uint Magic = 0x34753423;
    private const int Head = 8, TipAt = 32, StateAt = 288, VersionAt = 808, GuidAt = 944, Least = StateAt + 8;

    /// <summary>Reads the data of the message (it has the 32-bit layout from every program), or null when it is something else.</summary>
    public static TrayNote? Read(ReadOnlySpan<byte> d)
    {
        if (d.Length < Least || U(d, 0) != Magic || U(d, 4) > (uint)TrayVerb.SetVersion) return null;
        var flags = U(d, 20);
        var tip = MemoryMarshal.Cast<byte, char>(d[TipAt..StateAt]);
        var end = tip.IndexOf('\0');
        return new((TrayVerb)U(d, 4), Handle(U(d, Head + 4)), U(d, Head + 8),
            (flags & 0x20) != 0 && d.Length >= GuidAt + 16 ? new Guid(d.Slice(GuidAt, 16)) : Guid.Empty,
            (flags & 1) != 0 ? U(d, 24) : null,
            (flags & 2) != 0 ? Handle(U(d, 28)) : null,
            (flags & 4) != 0 ? (end < 0 ? tip : tip[..end]).ToString() : null,
            (flags & 8) != 0 && (U(d, StateAt + 4) & 1) != 0 ? (U(d, StateAt) & 1) != 0 : null,
            d.Length >= VersionAt + 4 ? U(d, VersionAt) : 0);
    }

    private static uint U(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadUInt32LittleEndian(d[at..]);
    private static nint Handle(uint v) => (nint)(int)v; // window and icon handles are 32 bits wide, with their sign
}

/// <param name="Picture">The icon's own copy, made while the program still had it.</param>
public sealed record TrayIcon(nint Window, uint Id, Guid Guid, uint Callback, uint Version, string Tip, bool Hidden, object? Picture)
{
    internal bool Is(TrayNote n) => n.Guid != Guid.Empty ? n.Guid == Guid : Guid == Guid.Empty && n.Window == Window && n.Id == Id;
}

/// <summary>The icons programs keep in the tray, in the order they came. One thread at a time.</summary>
public sealed class TrayList
{
    // The dock shows these itself: sound, network, battery.
    private static readonly HashSet<Guid> InTheDock =
        [new("7820ae73-23e3-4229-82c1-e41cb67d5b9c"), new("7820ae74-23e3-4229-82c1-e41cb67d5b9c"), new("7820ae75-23e3-4229-82c1-e41cb67d5b9c")];

    private readonly List<TrayIcon> _all = [];

    /// <summary>What there is to show.</summary>
    public IReadOnlyList<TrayIcon> Shown => _all.Where(i => !i.Hidden && i.Picture is not null).ToList();

    /// <param name="known">Windows' own tray took it: a change to an icon that came before NotWin counts as a new one.</param>
    /// <returns>Accepted: what the program is told. Changed: there is something to draw again.</returns>
    public (bool Accepted, bool Changed) Apply(TrayNote n, object? picture, bool known)
    {
        if (InTheDock.Contains(n.Guid)) return (known, false);
        var at = _all.FindIndex(i => i.Is(n));
        switch (n.Verb)
        {
            case TrayVerb.Delete:
                if (at < 0) return (known, false);
                _all.RemoveAt(at);
                return (true, true);
            case TrayVerb.SetVersion:
                if (at < 0) return (known, false);
                _all[at] = _all[at] with { Version = n.Version };
                return (true, false);
            case TrayVerb.Add or TrayVerb.Modify:
                if (at < 0)
                {
                    if (n.Verb == TrayVerb.Modify && !known) return (false, false);
                    _all.Add(new(n.Window, n.Id, n.Guid, n.Callback ?? 0, 0, n.Tip ?? "", n.Hidden ?? false, picture));
                    return (true, true);
                }
                var was = _all[at];
                // A program that was started again keeps its place, with its new window.
                var now = was with { Window = n.Window, Id = n.Id, Callback = n.Callback ?? was.Callback, Tip = n.Tip ?? was.Tip, Hidden = n.Hidden ?? was.Hidden, Picture = n.Icon is null ? was.Picture : picture };
                _all[at] = now;
                return (true, now != was);
            default:
                return (known, false);
        }
    }

    /// <summary>Takes out the icons of programs that ended without a word.</summary>
    public bool Prune(Func<nint, bool> alive) => _all.RemoveAll(i => !alive(i.Window)) > 0;
}

public enum TrayPress { LeftDown, LeftUp, LeftDouble, RightDown, RightUp, MiddleDown, MiddleUp }

/// <summary>What a program is sent when its icon is pressed.</summary>
public static class TrayPresses
{
    public static IEnumerable<(nint W, nint L)> Messages(TrayIcon icon, TrayPress press, int x, int y)
    {
        uint[] events = press switch
        {
            TrayPress.LeftDown => [0x201],
            TrayPress.LeftUp => icon.Version >= 3 ? [0x202, 0x400 /* selected */] : [0x202],
            TrayPress.LeftDouble => [0x203],
            TrayPress.RightDown => [0x204],
            TrayPress.RightUp => icon.Version >= 3 ? [0x205, 0x7B /* menu */] : [0x205],
            TrayPress.MiddleDown => [0x207],
            _ => [0x208],
        };
        foreach (var e in events)
            yield return icon.Version >= 4
                ? ((nint)(uint)((y & 0xFFFF) << 16 | x & 0xFFFF), (nint)(uint)((icon.Id & 0xFFFF) << 16 | e))
                : ((nint)icon.Id, (nint)e);
    }
}
