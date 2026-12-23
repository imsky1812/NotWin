using System.Globalization;

namespace NotWin.Core.Calc;

public sealed record CalcLine(string Asked, decimal Answer);

/// <summary>
/// The pocket calculator behind the keys: like Windows' Standard one it works from left to right, = again repeats the last
/// step, and % is a share of what is being added to. Keys: 0-9 . + − × ÷ = C CE ± % back √ x² 1/x MC MR M+ M−.
/// </summary>
public sealed class Calculator
{
    private const int Most = 16;
    private string _entry = "0";
    private decimal? _left;
    private string? _op;
    private (string Op, decimal By)? _again;
    private bool _fresh = true; // the next figure starts a new number
    private string _line = "";
    private readonly List<CalcLine> _history = [];

    public string Entry => Wrong ? "" : _entry;
    public string Line => _line;
    public bool Wrong { get; private set; }
    public decimal? Memory { get; private set; }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<CalcLine> History => _history;
    public void Forget() => _history.Clear();

    private decimal Value => decimal.TryParse(_entry, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    /// <summary>Puts a number in, as if typed (paste, a line of the history, memory).</summary>
    public void Put(decimal v)
    {
        if (Wrong) Press("C");
        _entry = Sum.Show(v);
        _fresh = true;
        if (_op is null) _line = "";
    }

    public void Press(string key)
    {
        if (Wrong && key != "C") { if (key is "CE" or "=" or "back" || key.Length == 1 && char.IsAsciiDigit(key[0])) Clear(); else return; if (key is "CE" or "=" or "back") return; }
        try { Do(key); }
        catch (Exception e) when (e is OverflowException or DivideByZeroException) { Clear(); Wrong = true; _line = key == "√" ? "Not a real number" : e is DivideByZeroException ? "Can't divide by zero" : "Too large"; }
    }

    private void Do(string key)
    {
        switch (key)
        {
            case [>= '0' and <= '9']:
                if (_fresh) { _entry = key; _fresh = false; if (_op is null) _line = ""; }
                else if (_entry.Count(char.IsAsciiDigit) < Most) _entry = _entry == "0" ? key : _entry + key;
                break;
            case ".":
                if (_fresh) { _entry = "0."; _fresh = false; if (_op is null) _line = ""; }
                else if (!_entry.Contains('.')) _entry += ".";
                break;
            case "+" or "−" or "×" or "÷":
                if (_op is not null && !_fresh) { var v = Work(_left!.Value, _op, Value); _left = v; _entry = Sum.Show(v); }
                else if (_op is null) _left = Value;
                _op = key;
                _fresh = true;
                _again = null;
                _line = $"{Sum.Show(_left!.Value)} {_op}";
                break;
            case "=":
                Equal();
                break;
            case "C": Clear(); break;
            case "CE": _entry = "0"; _fresh = true; if (_op is null) _line = ""; break;
            case "±":
                if (_entry != "0") _entry = _entry[0] == '-' ? _entry[1..] : "-" + _entry;
                break;
            case "%":
                One(_op is "+" or "−" ? _left!.Value * Value / 100 : Value / 100, null);
                break;
            case "back":
                if (_fresh) break;
                _entry = _entry.Length <= 1 || _entry.Length == 2 && _entry[0] == '-' ? "0" : _entry[..^1];
                break;
            case "√":
                if (Value < 0) throw new OverflowException();
                One((decimal)Math.Sqrt((double)Value), $"√({_entry})");
                break;
            case "x²": One(Value * Value, $"({_entry})²"); break;
            case "1/x": One(1 / Value, $"1 ÷ ({_entry})"); break;
            case "MC": Memory = null; break;
            case "MR": if (Memory is { } m) Put(m); break;
            case "M+": Memory = (Memory ?? 0) + Value; _fresh = true; break;
            case "M−": Memory = (Memory ?? 0) - Value; _fresh = true; break;
        }
    }

    private void One(decimal v, string? asked)
    {
        _entry = Sum.Show(v);
        _fresh = _op is null;
        if (_op is not null || asked is null) { _fresh = false; return; }
        _line = asked;
        Keep(asked, v);
    }

    private void Equal()
    {
        var (left, op, by) = _op is not null ? (_left!.Value, _op, Value) : _again is { } a ? (Value, a.Op, a.By) : (0m, "", 0m);
        if (op.Length == 0) { _fresh = true; return; }
        var v = Work(left, op, by);
        _line = $"{Sum.Show(left)} {op} {Sum.Show(by)}";
        Keep(_line, v);
        _entry = Sum.Show(v);
        _again = (op, by);
        (_op, _left, _fresh) = (null, null, true);
    }

    private void Keep(string asked, decimal v) { _history.Insert(0, new(asked, v)); if (_history.Count > 50) _history.RemoveAt(50); }

    private static decimal Work(decimal a, string op, decimal b) => op switch { "+" => a + b, "−" => a - b, "×" => a * b, _ => a / b };

    private void Clear() => (_entry, _left, _op, _again, _fresh, _line, Wrong) = ("0", null, null, null, true, "", false);
}
