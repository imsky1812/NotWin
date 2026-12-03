using System.Globalization;

namespace NotWin.Core.Widgets;

/// <summary>The four operators of the calculator widget.</summary>
public enum CalcOp { Add, Subtract, Multiply, Divide }

/// <summary>
/// The calculator widget's engine (user 2026-12-03): a click-driven four-function calculator. Pocket-calculator rules —
/// operators fold left to right with no precedence. Uses <see cref="decimal"/> so the display never shows float noise
/// (0.1 + 0.2 is 0.3). Pure and UI-free; the widget draws <see cref="Display"/> and calls the key methods.
/// </summary>
public sealed class Calculator
{
    private const int MaxDigits = 12;

    private decimal _acc;
    private CalcOp? _pending;
    private string _entry = "0";
    private bool _fresh = true; // the next digit starts a new number
    private bool _error;

    /// <summary>What the screen shows: the number being entered, a result, or "Error".</summary>
    public string Display => _error ? "Error" : _entry;

    public void Digit(int d)
    {
        if (d is < 0 or > 9) return;
        if (_error) Reset();
        if (_fresh) { _entry = Digits(d); _fresh = false; return; }
        if (_entry == "0") _entry = Digits(d);
        else if (_entry.Count(char.IsDigit) < MaxDigits) _entry += Digits(d);
    }

    public void Dot()
    {
        if (_error) Reset();
        if (_fresh) { _entry = "0."; _fresh = false; return; }
        if (!_entry.Contains('.')) _entry += ".";
    }

    public void Operator(CalcOp op)
    {
        if (_error) return;
        if (_pending is { } p && !_fresh)
        {
            if (!TryApply(p, _acc, Parse(_entry), out var r)) { Fail(); return; }
            _acc = r;
            _entry = Format(r);
        }
        else
        {
            _acc = Parse(_entry);
        }
        _pending = op;
        _fresh = true;
    }

    public void Equals()
    {
        if (_error || _pending is not { } p) return;
        if (!TryApply(p, _acc, Parse(_entry), out var r)) { Fail(); return; }
        _entry = Format(r);
        _acc = r;
        _pending = null;
        _fresh = true;
    }

    public void Clear() => Reset();

    public void Back()
    {
        if (_error) { Reset(); return; }
        if (_fresh) return;
        _entry = _entry.Length > 1 ? _entry[..^1] : "0";
        if (_entry is "" or "-") _entry = "0";
    }

    public void Percent()
    {
        if (_error) return;
        _entry = Format(Parse(_entry) / 100m);
        _fresh = true;
    }

    public void Negate()
    {
        if (_error || _entry == "0") return;
        _entry = _entry.StartsWith('-') ? _entry[1..] : "-" + _entry;
    }

    private void Reset()
    {
        _acc = 0;
        _pending = null;
        _entry = "0";
        _fresh = true;
        _error = false;
    }

    private void Fail()
    {
        _error = true;
        _pending = null;
        _fresh = true;
    }

    private static string Digits(int d) => d.ToString(CultureInfo.InvariantCulture);

    private static decimal Parse(string s) =>
        decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 0m;

    private static bool TryApply(CalcOp op, decimal a, decimal b, out decimal r)
    {
        try
        {
            r = op switch
            {
                CalcOp.Add => a + b,
                CalcOp.Subtract => a - b,
                CalcOp.Multiply => a * b,
                CalcOp.Divide => b == 0m ? throw new DivideByZeroException() : a / b,
                _ => b,
            };
            r = Math.Round(r, 8, MidpointRounding.AwayFromZero);
            if (r == 0m) r = 0m; // never -0
            return true;
        }
        catch (Exception) // divide by zero, or overflow of a very large product
        {
            r = 0m;
            return false;
        }
    }

    private static string Format(decimal d)
    {
        var s = d.ToString("0.########", CultureInfo.InvariantCulture);
        return s.Length == 0 ? "0" : s;
    }
}
