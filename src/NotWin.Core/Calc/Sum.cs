using System.Globalization;

namespace NotWin.Core.Calc;

/// <summary>Works out a typed sum: + − × ÷ ^, brackets, "10%", "18% of 1248", sqrt / sin / log and pi. Null: not a sum.</summary>
public static class Sum
{
    /// <summary>Only what is meant as one: there is an operator, a % or a function in it ("2026" alone is a search).</summary>
    public static decimal? Typed(string? text)
    {
        var t = Clean(text);
        return t.Length is 0 or > 200 || !t.TrimStart('-').Any(c => "+-*/^%(".Contains(c)) && !t.Contains("sqrt") || !t.Any(char.IsDigit) && !t.Contains("pi") ? null : Evaluate(t);
    }

    /// <param name="turn">How many of the angle's own unit make half a turn: 180 degrees, pi radians, 200 gradians.</param>
    public static decimal? Evaluate(string? text, double turn = 180)
    {
        var p = new Parser(Clean(text), turn);
        try { return p.All(); }
        catch (Exception e) when (e is FormatException or OverflowException or DivideByZeroException) { return null; }
    }

    /// <summary>The value with x put in; not a number when there is none. x may stand right before a function: "2xsin(x)".</summary>
    internal static double With(string text, double turn, decimal x)
    {
        try { return (double)new Parser(CleanX(text), turn, x).All(); }
        catch (Exception e) when (e is FormatException or OverflowException or DivideByZeroException) { return double.NaN; }
    }

    /// <summary>Its words and brackets are right, whether or not it has a value anywhere.</summary>
    internal static bool Reads(string text, double turn)
    {
        try { new Parser(CleanX(text), turn, 1, false).All(); return true; }
        catch (Exception e) when (e is OverflowException or DivideByZeroException) { return true; }
        catch (FormatException) { return false; }
    }

    private static string CleanX(string text) => Clean(text.Replace("×", "*"));

    private static string Clean(string? text) => (text ?? "").Trim().TrimEnd('=').ToLowerInvariant()
        .Replace('×', '*').Replace('·', '*').Replace('÷', '/').Replace('−', '-').Replace("√", "sqrt").Replace("π", "pi").Replace(",", "").Replace(" of ", "*").Replace(" x ", "*").Replace(" ", "");

    /// <summary>At most 12 figures, no thousands marks; very large or small ones as 1.5E+20.</summary>
    public static string Show(decimal v)
    {
        if (v == 0) return "0";
        var size = Math.Abs(v);
        if (size >= 1e15m || size < 1e-9m) return ((double)v).ToString("0.######E+0", CultureInfo.InvariantCulture);
        var whole = size < 1 ? 1 : (int)Math.Floor(Math.Log10((double)size)) + 1;
        return Math.Round(v, Math.Clamp(13 - whole, 0, 12)).ToString("0.############", CultureInfo.InvariantCulture);
    }

    /// <summary>For reading: "1248 × 1.18".</summary>
    public static string Pretty(string text)
    {
        var t = text.Trim().TrimEnd('=').Trim().Replace("*", " × ").Replace("/", " ÷ ").Replace("+", " + ");
        return string.Join(' ', t.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <param name="strict">False: a function without a value counts as 1, to look only at how it is written.</param>
    private sealed class Parser(string s, double turn, decimal? x = null, bool strict = true)
    {
        private int _i, _deep;

        public decimal All()
        {
            var v = Plus();
            return _i == s.Length ? v : throw new FormatException();
        }

        private bool Is(char c)
        {
            if (_i >= s.Length || s[_i] != c) return false;
            _i++;
            return true;
        }

        private decimal Plus()
        {
            if (++_deep > 60) throw new FormatException();
            var v = Times(out _);
            while (_i < s.Length && s[_i] is '+' or '-')
            {
                var minus = s[_i++] == '-';
                var r = Times(out var share);
                if (share) r *= v; // 200 + 10% is 220, as on any calculator
                v = minus ? v - r : v + r;
            }
            _deep--;
            return v;
        }

        // share: this part is only a percentage
        private decimal Times(out bool share)
        {
            var v = Signed(out share);
            while (true)
            {
                if (s.AsSpan(_i).StartsWith("mod")) { _i += 3; v %= Signed(out _); }
                else if (Is('*')) v *= Signed(out _);
                else if (Is('/')) v /= Signed(out _);
                else if (_i < s.Length && (s[_i] == '(' || char.IsLetter(s[_i]))) v *= Signed(out _); // 2(3+4), 2pi
                else return v;
                share = false;
            }
        }

        private decimal Signed(out bool share)
        {
            if (Is('-')) return -Signed(out share);
            if (Is('+')) return Signed(out share);
            var v = One();
            while (Is('!')) v = v >= 0 && v <= 27 && v == Math.Floor(v) ? Enumerable.Range(1, (int)v).Aggregate(1m, (a, b) => a * b) : strict ? throw new FormatException() : 1;
            if (Is('^')) v = Real(Math.Pow((double)v, (double)Signed(out _)));
            share = false;
            while (Is('%')) { v /= 100; share = true; }
            return v;
        }

        private decimal One()
        {
            if (Is('('))
            {
                var v = Plus();
                if (!Is(')') && _i < s.Length) throw new FormatException(); // the last ) may be left out
                return v;
            }
            var start = _i;
            while (_i < s.Length && (char.IsAsciiDigit(s[_i]) || s[_i] == '.')) _i++;
            if (_i > start) return decimal.Parse(s.AsSpan(start, _i - start), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            if (x is { } put && Is('x')) return put;
            while (_i < s.Length && char.IsAsciiLetter(s[_i])) _i++;
            var name = s[start.._i];
            if (name == "e") return 2.7182818284590452353602874714m;
            if (name == "pi") return 3.1415926535897932384626433833m;
            if (++_deep > 60) throw new FormatException();
            Func<double, double> f = name switch
            {
                "sqrt" => Math.Sqrt, "abs" => Math.Abs, "ln" => Math.Log, "log" => Math.Log10, "exp" => Math.Exp, "cbrt" => Math.Cbrt, "floor" => Math.Floor, "ceil" => Math.Ceiling,
                "sin" => x => Math.Sin(x * Math.PI / turn), "cos" => x => Math.Cos(x * Math.PI / turn), "tan" => x => Math.Abs(Math.Cos(x * Math.PI / turn)) < 1e-12 ? double.NaN : Math.Tan(x * Math.PI / turn),
                "asin" => x => Math.Asin(x) * turn / Math.PI, "acos" => x => Math.Acos(x) * turn / Math.PI, "atan" => x => Math.Atan(x) * turn / Math.PI,
                "sinh" => Math.Sinh, "cosh" => Math.Cosh, "tanh" => Math.Tanh,
                _ => throw new FormatException(),
            };
            var got = Real(f((double)One()));
            _deep--;
            return got;
        }

        private decimal Real(double d) => double.IsFinite(d) ? Math.Round((decimal)d, 14) : strict ? throw new FormatException() : 1;
    }
}
