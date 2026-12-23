namespace NotWin.Core.Tasks;

/// <summary>What the memory modules say about themselves in the PC's SMBIOS table.</summary>
public sealed record MemoryModules(int Used, int Slots, int Speed, string Form)
{
    /// <param name="raw">As GetSystemFirmwareTable gives it: 8 bytes of head, then the table.</param>
    public static MemoryModules? Read(ReadOnlySpan<byte> raw)
    {
        var (used, slots, speed, form) = (0, 0, 0, "");
        for (var at = 8; at + 4 <= raw.Length;)
        {
            var length = raw[at + 1];
            if (length < 4 || at + length > raw.Length) break;
            if (raw[at] == 17 && length >= 0x17)
            {
                var part = raw.Slice(at, length);
                slots++;
                if ((part[0x0C] | part[0x0D] << 8) != 0)
                {
                    used++;
                    var now = length >= 0x22 ? part[0x20] | part[0x21] << 8 : 0;
                    speed = Math.Max(speed, now > 0 ? now : part[0x15] | part[0x16] << 8);
                    form = part[0x0E] switch { 9 => "DIMM", 0x0D => "SODIMM", 0x0B => "Row of chips", _ => form };
                }
            }
            at += length;
            while (at + 1 < raw.Length && (raw[at] != 0 || raw[at + 1] != 0)) at++; // its words, up to two zeros
            at += 2;
        }
        return slots == 0 ? null : new(used, slots, speed, form);
    }
}

/// <summary>What Windows keeps about a startup entry the user turned on or off.</summary>
public static class StartupSwitch
{
    /// <summary>Nothing kept: on. An odd first byte: off.</summary>
    public static bool IsOn(byte[]? kept) => kept is not { Length: > 0 } || (kept[0] & 1) == 0;

    public static byte[] Bytes(bool on, DateTime now)
    {
        var b = new byte[12];
        b[0] = (byte)(on ? 2 : 3);
        if (!on) BitConverter.TryWriteBytes(b.AsSpan(4), now.ToFileTimeUtc());
        return b;
    }
}

/// <summary>A line as typed into "Run": the program and what goes to it.</summary>
public static class RunLine
{
    public static (string File, string Args) Split(string typed, Func<string, bool> exists)
    {
        var t = typed.Trim();
        if (t.StartsWith('"') && t.IndexOf('"', 1) is > 0 and var end) return (t[1..end], t[(end + 1)..].Trim());
        if (exists(t)) return (t, "");
        // A path with spaces but without quotes: the longest start that is a file.
        for (var i = t.LastIndexOf(' '); i > 0; i = t.LastIndexOf(' ', i - 1)) if (exists(t[..i])) return (t[..i], t[(i + 1)..].Trim());
        return t.IndexOf(' ') is > 0 and var gap && !t.Contains("://") ? (t[..gap], t[(gap + 1)..].Trim()) : (t, "");
    }

    /// <summary>The program's file in a command line from the registry.</summary>
    public static string FileOf(string command, Func<string, bool> exists) => Split(Environment.ExpandEnvironmentVariables(command), exists).File;
}
