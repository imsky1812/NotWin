using System.Globalization;

namespace NotWin.Core.Calc;

/// <summary>
/// The Programmer calculator: whole numbers of 8 to 64 bits, seen as HEX, DEC, OCT and BIN at once. Keys: 0-9 A-F
/// + − × ÷ mod AND OR XOR NOT &lt;&lt; &gt;&gt; ± = CE back. It works from left to right and runs over like the processor does.
/// </summary>
public sealed class Programmer
{
    private long _value;
    private long? _left;
    private string? _op;
    private bool _fresh = true;

    public int Radix { get; private set; } = 10;
    public int Bits { get; private set; } = 64;
    public long Value => _value;
    public string Line { get; private set; } = "";
    public bool Wrong { get; private set; }

    public static IReadOnlyList<int> Sizes { get; } = [64, 32, 16, 8];
    public static string SizeName(int bits) => bits switch { 64 => "QWORD", 32 => "DWORD", 16 => "WORD", _ => "BYTE" };

    public void Use(int radix) { Radix = radix; _fresh = true; }
    public void Resize(int bits) { Bits = bits; _value = Cut(_value); if (_left is { } l) _left = Cut(l); }
    public bool Takes(char digit) => Digit(digit) is >= 0 and var d && d < Radix;
    public bool Bit(int at) => (_value >> at & 1) != 0;
    public void Flip(int at) { _value = Cut(_value ^ 1L << at); _fresh = true; Wrong = false; }
    public void Put(long v) { _value = Cut(v); _fresh = true; Wrong = false; }

    /// <summary>The number in one base: hexadecimal and binary in groups of four, octal in threes.</summary>
    public string Show(int radix) => Show(_value, radix);

    private string Show(long v, int radix)
    {
        if (radix == 10) return v.ToString("#,0", CultureInfo.InvariantCulture);
        var u = Bits == 64 ? (ulong)v : (ulong)v & (1UL << Bits) - 1;
        if (u == 0) return "0";
        var s = "";
        var group = radix == 8 ? 3 : 4;
        for (var n = 0; u > 0; u /= (ulong)radix, n++) s = "0123456789ABCDEF"[(int)(u % (ulong)radix)] + (n > 0 && n % group == 0 ? " " : "") + s;
        return s;
    }

    public void Press(string key)
    {
        if (Wrong) { Wrong = false; Reset(); if (key is not [_]) return; }
        if (key.Length == 1 && Digit(key[0]) is >= 0 and var d)
        {
            if (d >= Radix) return;
            if (_fresh) { _value = 0; _fresh = false; if (_op is null) Line = ""; }
            if (Grown(d) is { } v) _value = v;
            return;
        }
        switch (key)
        {
            case "CE": _value = 0; _fresh = true; break;
            case "back": if (!_fresh) _value = Radix == 10 ? _value / 10 : Cut((long)(Unsigned(_value) / (ulong)Radix)); break;
            case "±": _value = Cut(unchecked(-_value)); break;
            case "NOT": _value = Cut(~_value); _fresh = true; break;
            case "=":
                if (_op is null) { _fresh = true; break; }
                var line = $"{Show(_left!.Value, Radix)} {_op} {Show(_value, Radix)}";
                if (Work() is { } r) { _value = r; Line = line; }
                (_op, _left, _fresh) = (null, null, true);
                break;
            case "+" or "−" or "×" or "÷" or "mod" or "AND" or "OR" or "XOR" or "<<" or ">>":
                if (_op is not null && !_fresh) { if (Work() is not { } v) return; _value = v; }
                (_left, _op, _fresh) = (_value, key, true);
                Line = $"{Show(_value, Radix)} {key}";
                break;
        }
    }

    public void Clear() { Wrong = false; Reset(); }

    private void Reset() => (_value, _left, _op, _fresh, Line) = (0, null, null, true, "");

    // One more figure, unless the number would not fit.
    private long? Grown(int d)
    {
        if (Radix == 10)
        {
            var big = (Int128)_value * 10 + (_value < 0 ? -d : d);
            var most = ((Int128)1 << Bits - 1) - 1;
            return big > most || big < -most - 1 ? null : (long)big;
        }
        var u = (UInt128)Unsigned(_value) * (UInt128)Radix + (UInt128)d;
        return u >> Bits != 0 ? null : Cut(unchecked((long)(ulong)u));
    }

    private ulong Unsigned(long v) => Bits == 64 ? unchecked((ulong)v) : unchecked((ulong)v) & (1UL << Bits) - 1;

    private long? Work()
    {
        var (a, b) = (_left!.Value, _value);
        if (_op is "÷" or "mod" && b == 0) { Reset(); Wrong = true; Line = "Can't divide by zero"; return null; }
        unchecked
        {
            return Cut(_op switch
            {
                "+" => a + b, "−" => a - b, "×" => a * b, "÷" => b == -1 ? -a : a / b, "mod" => b == -1 ? 0 : a % b,
                "AND" => a & b, "OR" => a | b, "XOR" => a ^ b,
                "<<" => b < 0 || b >= Bits ? 0 : a << (int)b, _ => b < 0 || b >= Bits ? a < 0 ? -1 : 0 : a >> (int)b,
            });
        }
    }

    private long Cut(long v) => Bits switch { 64 => v, 32 => (int)v, 16 => (short)v, _ => (sbyte)v };

    private static int Digit(char c) => c is >= '0' and <= '9' ? c - '0' : c is >= 'A' and <= 'F' ? c - 'A' + 10 : -1;
}

/// <summary>The time between two days, as Windows' calculator says it.</summary>
public static class DateSpan
{
    public static (int Years, int Months, int Weeks, int Days, int AllDays) Between(DateOnly a, DateOnly b)
    {
        if (a > b) (a, b) = (b, a);
        var months = (b.Year - a.Year) * 12 + b.Month - a.Month;
        if (a.AddMonths(months) > b) months--;
        var rest = b.DayNumber - a.AddMonths(months).DayNumber;
        return (months / 12, months % 12, rest / 7, rest % 7, b.DayNumber - a.DayNumber);
    }

    public static string Say(DateOnly a, DateOnly b)
    {
        var (y, m, w, d, all) = Between(a, b);
        if (all == 0) return "The same day";
        var parts = new[] { (y, "year"), (m, "month"), (w, "week"), (d, "day") }.Where(p => p.Item1 > 0).Select(p => $"{p.Item1} {p.Item2}{(p.Item1 == 1 ? "" : "s")}");
        return string.Join(", ", parts);
    }

    public static DateOnly? Add(DateOnly from, int years, int months, int days)
    {
        try { return from.AddMonths(checked(years * 12 + months)).AddDays(days); }
        catch (Exception e) when (e is ArgumentOutOfRangeException or OverflowException) { return null; }
    }
}
