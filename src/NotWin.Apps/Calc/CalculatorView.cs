using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Core.Calc;
using NotWin.Notch;

namespace NotWin.Apps.Calc;

internal enum CalcMode { Standard, Scientific, Programmer, Converter, Dates, Graphs }

/// <summary>The calculator (approved mockup 2026-12-23) with the modes Windows' own has: standard, scientific, programmer, converter, dates and graphs.</summary>
internal sealed partial class CalculatorView : AppView
{
    private sealed class Kept
    {
        public CalcMode Mode { get; set; }
        public string? From { get; set; } // currencies
        public string? To { get; set; }
        public string[] Graphs { get; set; } = ["sin(x)", "", ""];
    }

    private readonly Kept _kept;

    private static readonly double Gap = 9;
    private readonly Calculator _calc;
    private readonly Programmer _bits;
    private readonly List<CalcLine> _typedHistory; // the scientific mode's
    private readonly Grid _body = new();
    private readonly TextBlock _head = Look.Words("Calculator", 15, strong: true);
    private bool _history;
    private Action<string>? _press; // the mode's keys
    private Action _show = () => { };

    // scientific
    private string _typed = "", _askedBefore = "";
    private bool _done, _second;
    private double _turn = 180;
    private decimal _last;
    // converter
    private string _kind = "length", _fromUnit = "mm", _toUnit = "m", _amount = "1";
    // dates
    private DateOnly _a = DateOnly.FromDateTime(DateTime.Today), _b = DateOnly.FromDateTime(DateTime.Today);
    private bool _adding;
    private int _years, _months, _days;

    public CalcMode Mode { get; private set; }
    public override string Title => "Calculator";
    public override Size Start => new(336, 560);
    public override Size Least => new(320, 520);
    public override bool Resizes => true;

    public CalculatorView() : this(new(), new(), [], Remembered.Load<Kept>("calculator")) => Use(_kept.Mode, false);

    private CalculatorView(Calculator calc, Programmer bits, List<CalcLine> typed, Kept kept)
    {
        _kept = kept;
        if (_kept.Graphs is not { Length: 3 }) _kept.Graphs = ["", "", ""];
        for (var i = 0; i < 3; i++) _kept.Graphs[i] ??= "";
        (_calc, _bits, _typedHistory) = (calc, bits, typed);
        Background = Look.Light ? Look.Window : Look.Of(0xFF0A0A0A);
        var top = Look.Columns("* Auto", _head, Look.Row(Look.Round("list", "Modes and history", () => MenuUnder(_head, Modes()), 38, 16), Look.Round("min", "Minimise", () => Host?.Shrink(), 38, 14), Look.CloseDot(() => Host?.Close(), 38)));
        top.Height = 38;
        top.Margin = new(12, 0, 0, 0);
        var all = new Grid { Margin = new(14, 10, 14, 16) };
        all.RowDefinitions.Add(new() { Height = GridLength.Auto });
        all.RowDefinitions.Add(new());
        all.Children.Add(top);
        all.Children.Add(_body.At(row: 1).Gap(top: 8));
        Children.Add(all);
        PreviewKeyDown += OnKey;
        PreviewTextInput += (_, e) => { if (!Busy && e.OriginalSource is not TextBox && e.Text.Length > 0 && Type(e.Text)) e.Handled = true; };
        Use(CalcMode.Standard, false);
    }

    public override AppView Again()
    {
        var v = new CalculatorView(_calc, _bits, _typedHistory, _kept)
        {
            _money = _money, _moneyAsked = _moneyAsked, _graphTurn = _graphTurn, _place = _place,
            _typed = _typed, _askedBefore = _askedBefore, _done = _done, _turn = _turn, _last = _last, _kind = _kind, _fromUnit = _fromUnit, _toUnit = _toUnit, _amount = _amount,
            _a = _a, _b = _b, _adding = _adding, _years = _years, _months = _months, _days = _days,
        };
        v.Use(Mode, false);
        return v;
    }

    /// <summary>The launcher hands over the sum that was typed there.</summary>
    public override void Open(IReadOnlyList<string> args)
    {
        if (args.Count == 0 || Sum.Typed(args[0]) is not { } v) return;
        var asked = Sum.Pretty(args[0]);
        _calc.Put(v);
        if (Mode == CalcMode.Scientific) { (_typed, _askedBefore, _done, _last) = (Sum.Show(v), asked, true, v); }
        else { Use(CalcMode.Standard); _given = asked; }
        _show();
    }

    private string? _given; // the launcher's sum, until a key is pressed

    private List<MenuRow> Modes() =>
    [
        .. Enum.GetValues<CalcMode>().Select(m => new MenuRow(m switch { CalcMode.Standard => "calc", CalcMode.Scientific => "sort", CalcMode.Programmer => "chip", CalcMode.Converter => "globe", CalcMode.Graphs => "pen", _ => "doc" }, m.ToString(), () => Use(m), $"Alt {(int)m + 1}", m == Mode)),
        MenuRow.Line,
        new("undo", "History", Mode is CalcMode.Standard or CalcMode.Scientific ? () => { _history = !_history; Build(); Motion.Arrive(_body, fromY: 6); } : null, "Ctrl H", _history),
        new("copy", "Copy", Copy, "Ctrl C"), new("paste", "Paste", Paste, "Ctrl V"),
        new("pin", "Keep on top", () => { if (Host is { } h) h.Topmost = !h.Topmost; }, "", Host?.Topmost == true),
    ];

    public void Use(CalcMode mode, bool remember = true)
    {
        var other = mode != Mode;
        (Mode, _history) = (mode, false);
        if (remember) { _kept.Mode = mode; Remembered.Save("calculator", _kept); }
        Build();
        if (other) Motion.Arrive(_body, fromY: 6);
    }

    private void Build()
    {
        _head.Text = Mode == CalcMode.Standard ? "Calculator" : Mode.ToString();
        _body.Children.Clear();
        _body.RowDefinitions.Clear();
        _press = null;
        _body.Children.Add(_history ? History() : Mode switch
        {
            CalcMode.Scientific => Scientific(), CalcMode.Programmer => Bits(), CalcMode.Converter => Converter(), CalcMode.Dates => Dates(), CalcMode.Graphs => Graphs(), _ => Standard(),
        });
        _show();
        Keyboard.Focus(this);
    }

    // ---- parts

    private static Border Card(UIElement content, double height) => new() { Height = height, CornerRadius = new(24), Background = Look.Card, Padding = new(18, 10, 18, 16), Child = content, ClipToBounds = true };

    private static Grid Stacked(UIElement top, UIElement rest)
    {
        var g = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new() } };
        g.Children.Add(top);
        g.Children.Add(rest.At(row: 1));
        return g;
    }

    /// <summary>The answer in dots; a long one gets smaller dots, not cut.</summary>
    private static Viewbox Result(DotMatrix dots, double height = 48) => new() { Child = dots, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, MaxHeight = height };

    private static TextBlock Asked() { var t = Look.Mono("", 14); t.HorizontalAlignment = HorizontalAlignment.Right; return t; }

    private Chip Small(string text, string says, Action act)
    {
        var c = new Chip { Height = 32, Padding = new(8, 0, 8, 0), Radius = new(16), Content = Look.Mono(text, 13), ToolTip = says };
        AutomationProperties.SetName(c, says);
        c.Click += (_, _) => { act(); Keyboard.Focus(this); };
        return c;
    }

    private Chip Press(string text, string says, Action act, char look = ' ', double size = 21)
    {
        var (fill, over, ink) = look switch
        {
            '=' => (Look.Accent, Look.AccentHover, Look.White),
            'o' => (Look.FolderBack, Look.Light ? Look.Of(0xFFB6B6B6) : Look.Of(0xFF404040), Look.Text),
            'd' => (Look.Card, Look.CardHover, Look.Dim),
            _ => (Look.Card, Look.CardHover, Look.Text),
        };
        var label = Look.Words(text, look == 'd' ? Math.Min(18, size) : size, ink, look != 'd');
        var c = new Chip
        {
            Rest = fill, Over = over, Radius = new(38), Margin = new(0, 0, Gap, Gap), HorizontalContentAlignment = HorizontalAlignment.Center, ToolTip = says == text ? null : says,
            Content = text == "back" ? Look.Icon("back2", 17) : label, Focusable = false,
        };
        AutomationProperties.SetName(c, says);
        c.Click += (_, _) => act();
        return c;
    }

    private static Grid Pad(int columns, IReadOnlyList<Chip> keys)
    {
        var g = new Grid { Margin = new(0, 9, -Gap, -Gap) };
        for (var i = 0; i < columns; i++) g.ColumnDefinitions.Add(new());
        for (var i = 0; i < (keys.Count + columns - 1) / columns; i++) g.RowDefinitions.Add(new());
        for (var i = 0; i < keys.Count; i++) g.Children.Add(keys[i].At(i % columns, i / columns));
        return g;
    }

    private static readonly Dictionary<string, string> Names = new()
    {
        ["C"] = "Clear", ["CE"] = "Clear entry", ["±"] = "Plus or minus", ["%"] = "Percent", ["÷"] = "Divide", ["×"] = "Multiply", ["−"] = "Minus", ["+"] = "Plus", ["="] = "Equals", ["."] = "Point", ["back"] = "Backspace",
        ["√"] = "Square root", ["x²"] = "Square", ["1/x"] = "One over", ["MC"] = "Memory clear", ["MR"] = "Memory recall", ["M+"] = "Memory add", ["M−"] = "Memory subtract",
    };

    private List<Chip> Keys(string layout, Func<string, char> look, double size = 21) => [.. layout.Split(' ').Select(k => Press(k, Mode == CalcMode.Programmer && k == "C" ? k : Names.GetValueOrDefault(k, k), () => _press?.Invoke(k), look(k), size))];

    // ---- standard

    private Grid Standard()
    {
        var asked = Asked();
        var dots = Look.Dots("0", 5.2, 1.7);
        var memory = Small("MR", "Memory recall", () => _press!("MR"));
        var clear = Small("MC", "Memory clear", () => _press!("MC"));
        var tools = Look.Row(clear, memory);
        foreach (var k in new[] { "M+", "M−", "√", "x²", "1/x", "CE" }) tools.Children.Add(Small(k, Names[k], () => _press!(k)));
        tools.HorizontalAlignment = HorizontalAlignment.Left;
        tools.Margin = new(-8, 0, -8, 0);
        var low = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children = { asked.Gap(bottom: 9), Result(dots) } };
        _press = k => { _given = null; _calc.Press(k); _show(); };
        _show = () =>
        {
            asked.Text = _given ?? _calc.Line;
            dots.Text = _calc.Wrong ? "E" : _calc.Entry.Replace('−', '-');
            memory.IsEnabled = clear.IsEnabled = _calc.Memory is not null;
            if (_calc.Memory is { } m) memory.ToolTip = "Memory: " + Sum.Show(m);
        };
        return Stacked(Card(new Grid { Children = { tools.Top(), low } }, 148),
            Pad(4, Keys("C ± % ÷ 7 8 9 × 4 5 6 − 1 2 3 + 0 . back =", k => k is "=" ? '=' : k is "÷" or "×" or "−" or "+" ? 'o' : k is "C" or "±" or "%" ? 'd' : ' ')));
    }

    // ---- scientific: the sum is written out, with its brackets and its order

    private Grid Scientific()
    {
        var asked = Look.Mono("", 15, Look.Text);
        asked.HorizontalAlignment = HorizontalAlignment.Right;
        asked.TextWrapping = TextWrapping.Wrap;
        asked.TextAlignment = TextAlignment.Right;
        asked.MaxHeight = 42;
        asked.VerticalAlignment = VerticalAlignment.Bottom;
        var dots = Look.Dots("0", 4.2, 1.4);
        Chip angle = null!;
        angle = Small("DEG", "Angles", () => { _turn = _turn == 180 ? Math.PI : _turn == 200 ? 180 : 200; _show(); });
        var tools = Look.Row(angle, Small("2nd", "Second functions", () => { _second = !_second; Build(); }), Small("MC", "Memory clear", () => _calc.Press("MC")), Small("MR", "Memory recall", () => { if (_calc.Memory is { } m) Put(Sum.Show(m)); }),
            Small("M+", "Memory add", () => Remember("M+")), Small("M−", "Memory subtract", () => Remember("M−"))).Gap(-8);
        tools.HorizontalAlignment = HorizontalAlignment.Left;
        _press = Sci;
        _show = () =>
        {
            ((TextBlock)angle.Content).Text = _turn == 180 ? "DEG" : _turn == 200 ? "GRAD" : "RAD";
            asked.Text = _done ? _askedBefore : _typed;
            var now = _done ? _last : Sum.Evaluate(_typed, _turn);
            dots.Text = now is { } v ? Sum.Show(v) : _typed.Length == 0 ? "0" : _sciWrong ? "E" : dots.Text;
        };
        var low = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children = { asked.Gap(bottom: 8), Result(dots, 38) } };
        var f = _second ? "asin acos atan 2^ e^ x³ ∛ sinh cosh tanh" : "sin cos tan 10^ log x² √ ln π e";
        var keys = Keys($"{f} ( ) x^y n! mod 7 8 9 back C 4 5 6 × ÷ 1 2 3 + − 0 . 1/x % =", k => k is "=" ? '=' : k is "÷" or "×" or "−" or "+" ? 'o' : k.Length == 1 && char.IsAsciiDigit(k[0]) || k is "." or "back" ? ' ' : 'd', 16);
        return Stacked(Card(new Grid { Children = { tools.Top(), low } }, 146), Pad(5, keys));
    }

    private bool _sciWrong;

    private void Remember(string key)
    {
        if ((_done ? _last : Sum.Evaluate(_typed, _turn)) is not { } v) return;
        _calc.Put(v);
        _calc.Press(key);
    }

    private void Put(string s)
    {
        if (_done) (_typed, _done) = ("", false);
        _typed += s;
        _show();
    }

    private void Sci(string k)
    {
        _sciWrong = false;
        switch (k)
        {
            case "C": (_typed, _done, _askedBefore) = ("", false, ""); break;
            case "back":
                if (_done) { (_typed, _done) = ("", false); break; }
                var cut = _typed.Length > 0 && _typed[^1] == '(' ? _typed[..^1].TrimEnd([.. "abcdefghijklmnopqrstuvwxyz√∛"]) : _typed.TrimEnd();
                _typed = cut.Length < _typed.TrimEnd().Length && _typed.EndsWith('(') ? cut : _typed.EndsWith(" mod ") ? _typed[..^5] : cut.Length > 0 ? cut[..^1].TrimEnd() : "";
                break;
            case "=":
                if (_done || _typed.Length == 0) break;
                if (Sum.Evaluate(_typed, _turn) is not { } v) { _sciWrong = true; break; }
                (_askedBefore, _last, _done) = (_typed, v, true);
                _typedHistory.Insert(0, new(_typed, v));
                if (_typedHistory.Count > 50) _typedHistory.RemoveAt(50);
                break;
            default:
                var then = k is "+" or "−" or "×" or "÷" or "%" or "x²" or "x³" or "x^y" or "n!" or "mod"; // goes on from what is there
                if (_done) (_typed, _done) = (then ? Sum.Show(_last) : "", false);
                if (then && _typed.Length == 0 && k != "−") _typed = "0";
                _typed += k switch
                {
                    "+" or "−" or "×" or "÷" => $" {k} ", "mod" => " mod ", "x²" => "^2", "x³" => "^3", "x^y" => "^", "n!" => "!", "10^" => "10^", "2^" => "2^", "e^" => "exp(", "∛" => "cbrt(", "√" => "√(", "1/x" => "1÷(",
                    "sin" or "cos" or "tan" or "asin" or "acos" or "atan" or "sinh" or "cosh" or "tanh" or "log" or "ln" => k + "(", _ => k,
                };
                break;
        }
        _show();
    }

    // ---- programmer

    private Grid Bits()
    {
        var asked = Asked();
        var list = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        var bits = new Border { Height = 52, Margin = new(4, 8, 4, 0) };
        var size = Small("QWORD", "Word size", () => { _bits.Resize(Programmer.Sizes[(Programmer.Sizes.ToList().IndexOf(_bits.Bits) + 1) % 4]); _show(); });
        var keys = Keys("AND OR XOR NOT << >> A B 7 8 9 ÷ C D 4 5 6 × E F 1 2 3 − mod ± 0 CE back +", k => k is "÷" or "×" or "−" or "+" ? 'o' : k.Length == 1 && char.IsAsciiDigit(k[0]) || k == "back" ? ' ' : 'd', 15);
        var pad = Pad(6, [.. keys, Press("AC", "Clear", () => _press!("AC"), 'd', 15)]); // C is a figure here
        var equals = Press("=", "Equals", () => _press!("="), '=');
        pad.Children.Add(equals.At(1, 5, 5));
        _press = k =>
        {
            if (k == "AC") _bits.Clear(); else _bits.Press(k);
            _show();
        };
        _show = () =>
        {
            asked.Text = _bits.Line;
            ((TextBlock)size.Content).Text = Programmer.SizeName(_bits.Bits);
            list.Children.Clear();
            foreach (var (name, radix) in new[] { ("HEX", 16), ("DEC", 10), ("OCT", 8), ("BIN", 2) })
            {
                var on = _bits.Radix == radix;
                var text = Look.Mono(_bits.Wrong ? "" : _bits.Show(radix), on ? 17 : 12.5, on ? Look.Text : Look.Dim);
                text.TextAlignment = TextAlignment.Right;
                text.TextWrapping = TextWrapping.Wrap;
                var c = new Chip { Radius = new(10), Padding = new(8, 3, 8, 3), Margin = new(-8, 0, -8, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch, Focusable = false, Content = Look.Columns("44 *", Look.Mono(name, 11, on ? Look.Danger : Look.Dim), text) };
                AutomationProperties.SetName(c, name);
                c.Click += (_, _) => { _bits.Use(radix); _show(); };
                list.Children.Add(c);
            }
            foreach (var b in pad.Children.OfType<Chip>())
                if (AutomationProperties.GetName(b) is [var d] && (char.IsAsciiDigit(d) || d is >= 'A' and <= 'F')) b.IsEnabled = _bits.Takes(d);
            bits.Child = BitRow();
        };
        var card = Card(Stacked(Look.Columns("Auto *", size.Gap(-8), asked), list), 192);
        return Stacked(new StackPanel { Children = { card, bits } }, pad);
    }

    // Every bit is a dot; a click turns it over.
    private Grid BitRow()
    {
        var g = new Grid();
        for (var i = 0; i < 32; i++) g.ColumnDefinitions.Add(new());
        for (var i = 0; i < 2; i++) g.RowDefinitions.Add(new() { Height = new(26) });
        for (var i = 0; i < _bits.Bits; i++)
        {
            var at = i;
            var on = _bits.Bit(i);
            var dot = new Border { Background = Look.Clear, Cursor = Cursors.Hand, ToolTip = "Bit " + i, Child = new Border { Width = 7, Height = 7, CornerRadius = new(3.5), Background = on ? Look.Text : Look.Unlit }, Margin = new(i % 4 == 3 && i % 32 != 31 ? 2 : 0, 0, 0, 0) };
            dot.MouseLeftButtonUp += (_, _) => { _bits.Flip(at); _show(); };
            AutomationProperties.SetName(dot, "Bit " + i);
            g.Children.Add(dot.At(31 - i % 32, 1 - i / 32));
        }
        return g;
    }

    // ---- converter

    private Grid Converter()
    {
        var from = Look.Dots("1", 4.2, 1.4);
        var to = Look.Dots("0", 4.2, 1.4);
        Chip Unit(Func<string> now, Action<string> use)
        {
            Chip c = null!;
            c = Look.Pill(null, now(), () => MenuUnder(c, [.. UnitsNow.Select(u => new MenuRow("sort", _kind == Money ? MoneyRates.NameOf(u) : u, () => use(u), _kind == Money ? u : "", u == now()))]), false, 34);
            c.Rest = Look.FolderBack;
            return c;
        }
        var a = Unit(() => _fromUnit, u => UseUnit(true, u));
        var b = Unit(() => _toUnit, u => UseUnit(false, u));
        AutomationProperties.SetName(a, "From unit");
        AutomationProperties.SetName(b, "To unit");
        Chip kind = null!;
        kind = Look.Pill("sort", Units.KindName(_kind), () => MenuUnder(kind, [.. Units.Kinds.Append(Money).Select(k => new MenuRow(k == Money ? "globe" : "sort", Units.KindName(k), () => Kind(k), "", k == _kind))]), false, 34);
        AutomationProperties.SetName(kind, "What to convert");
        var swap = Look.Round("redo", "Swap", () => { (_fromUnit, _toUnit) = (_toUnit, _fromUnit); KeepMoney(); Build(); }, 34, 16, Look.Card);
        _press = k =>
        {
            _amount = k switch
            {
                "C" => "0", "back" => _amount.Length <= 1 || _amount is ['-', _] ? "0" : _amount[..^1],
                "±" => _kind != "heat" && _kind != "angle" || _amount == "0" ? _amount : _amount[0] == '-' ? _amount[1..] : "-" + _amount,
                "." => _amount.Contains('.') ? _amount : _amount + ".",
                [>= '0' and <= '9'] => _amount.Count(char.IsAsciiDigit) >= 13 ? _amount : _amount == "0" ? k : _amount + k,
                _ => _amount,
            };
            _show();
        };
        _show = () =>
        {
            from.Text = _amount;
            to.Text = decimal.TryParse(_amount, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && Converted(n) is { } v ? Sum.Show(v) : _kind == Money && _money is null ? "0" : "E";
        };
        Border Side(Chip unit, DotMatrix dots) => Card(Look.Columns("Auto 14 *", unit, new Border(), Result(dots, 38)), 76);
        a.VerticalAlignment = b.VerticalAlignment = VerticalAlignment.Center;
        var top = new StackPanel { Children = { Look.Columns("Auto * Auto", kind, new Border(), swap).Gap(bottom: 10), Side(a, from), Side(b, to).Gap(top: 9) } };
        if (_kind == Money) top.Children.Add(Look.Mono(MoneySays, 11.5).Gap(20, 11));
        var keys = Keys("7 8 9 4 5 6 1 2 3 ± 0 . C back", k => k is "±" or "C" ? 'd' : ' ', 19);
        var pad = Pad(3, keys);
        Grid.SetColumnSpan(keys[^1], 2); // the last row is full too
        return Stacked(top, pad);
    }

    // ---- dates

    private StackPanel Dates()
    {
        var p = new StackPanel();
        Chip Tab(string text, bool adding) => Look.Pill(null, text, () => { _adding = adding; Build(); }, _adding == adding, 34);
        p.Children.Add(Look.Row(Tab("Between two days", false).Gap(right: 8), Tab("Add or take away", true)));
        var big = Look.Dots("0", 5.2, 1.7);
        var says = Look.Words("", 15, Look.Dim);
        says.TextWrapping = TextWrapping.Wrap;
        p.Children.Add(Card(new Grid { Children = { says.Top(), new Viewbox { Child = big, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, MaxHeight = 48 } } }, 136).Gap(top: 12));
        p.Children.Add(Day("From", () => _a, d => _a = d));
        if (_adding)
        {
            p.Children.Add(Step("Years", () => _years, n => _years = n, 999));
            p.Children.Add(Step("Months", () => _months, n => _months = n, 999));
            p.Children.Add(Step("Days", () => _days, n => _days = n, 99999));
        }
        else p.Children.Add(Day("To", () => _b, d => _b = d));
        _show = () =>
        {
            if (_adding)
            {
                var d = DateSpan.Add(_a, _years, _months, _days);
                (says.Text, big.Text) = d is { } on ? (on.ToString("dddd, d MMMM yyyy", CultureInfo.CurrentCulture), on.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)) : ("Too far away", "E");
            }
            else (says.Text, big.Text) = (DateSpan.Say(_a, _b), DateSpan.Between(_a, _b).AllDays.ToString(CultureInfo.InvariantCulture));
        };
        return p;
    }

    private Border Day(string name, Func<DateOnly> now, Action<DateOnly> use)
    {
        var field = Look.Field(15);
        field.Text = now().ToString("d", CultureInfo.CurrentCulture);
        AutomationProperties.SetName(field, name);
        void Set(DateOnly d) { use(d); field.Text = d.ToString("d", CultureInfo.CurrentCulture); _show(); }
        field.TextChanged += (_, _) => { if (DateOnly.TryParse(field.Text, CultureInfo.CurrentCulture, out var d)) { use(d); field.Foreground = Look.Text; _show(); } else field.Foreground = Look.Danger; };
        return Line(name, Look.Columns("* Auto Auto Auto", field, Look.Round("back", name + " a day earlier", () => { if (now() > DateOnly.MinValue) Set(now().AddDays(-1)); }, 34, 15), Look.Round("fwd", name + " a day later", () => { if (now() < DateOnly.MaxValue) Set(now().AddDays(1)); }, 34, 15), Small("Today", name + " today", () => Set(DateOnly.FromDateTime(DateTime.Today)))));
    }

    private Border Step(string name, Func<int> now, Action<int> use, int most)
    {
        var field = Look.Field(15);
        field.Text = now().ToString(CultureInfo.InvariantCulture);
        AutomationProperties.SetName(field, name);
        field.TextChanged += (_, _) => { var ok = int.TryParse(field.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) && Math.Abs(n) <= most; field.Foreground = ok ? Look.Text : Look.Danger; if (ok) { use(n); _show(); } };
        void By(int d) => field.Text = Math.Clamp(now() + d, -most, most).ToString(CultureInfo.InvariantCulture);
        return Line(name, Look.Columns("* Auto Auto", field, Look.Round("min", "Fewer " + name.ToLowerInvariant(), () => By(-1), 34, 15), Look.Round("plus", "More " + name.ToLowerInvariant(), () => By(1), 34, 15)));
    }

    private static Border Line(string name, UIElement rest) => new() { Height = 48, CornerRadius = new(24), Background = Look.Card, Padding = new(18, 0, 8, 0), Margin = new(0, 9, 0, 0), Child = Look.Columns("54 *", Look.Mono(name, 12), rest) };

    // ---- history

    private Grid History()
    {
        var list = new StackPanel();
        var lines = Mode == CalcMode.Scientific ? _typedHistory : _calc.History;
        foreach (var l in lines)
        {
            var asked = Look.Mono(l.Asked + " =", 12.5);
            var row = new Chip { Radius = new(22), Rest = Look.Card, Over = Look.CardHover, Padding = new(20, 14, 20, 16), Margin = new(0, 0, 0, 8), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = new StackPanel { Children = { asked, Look.Dots(Sum.Show(l.Answer), 3, 1).Gap(top: 10) } } };
            AutomationProperties.SetName(row, $"{l.Asked} = {Sum.Show(l.Answer)}");
            row.Click += (_, _) =>
            {
                if (Mode == CalcMode.Scientific) (_typed, _askedBefore, _last, _done) = (l.Asked, l.Asked, l.Answer, true);
                else { _calc.Put(l.Answer); _given = l.Asked; }
                _history = false;
                Build();
            };
            list.Children.Add(row);
        }
        if (lines.Count == 0) list.Children.Add(Look.Words("Nothing worked out yet", 15, Look.Dim).Gap(12, 20));
        _show = () => { };
        var back = Look.Pill("back", "Back", () => { _history = false; Build(); }, false, 34);
        var clear = Look.Pill("bin", "Clear history", () => { if (Mode == CalcMode.Scientific) _typedHistory.Clear(); else _calc.Forget(); Build(); }, false, 34);
        clear.IsEnabled = lines.Count > 0;
        return Stacked(Look.Row(back.Gap(right: 8), clear), Look.Scroller(list).Gap(top: 14));
    }

    // ---- keyboard

    private string Shown() => Mode switch
    {
        CalcMode.Programmer => _bits.Show(_bits.Radix).Replace(" ", "").Replace(",", ""),
        CalcMode.Scientific => (_done ? _last : Sum.Evaluate(_typed, _turn)) is { } v ? Sum.Show(v) : "",
        CalcMode.Converter => decimal.TryParse(_amount, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && Converted(n) is { } to ? Sum.Show(to) : "",
        CalcMode.Dates => _adding ? DateSpan.Add(_a, _years, _months, _days)?.ToString("d", CultureInfo.CurrentCulture) ?? "" : DateSpan.Say(_a, _b),
        _ => _calc.Entry,
    };

    private void Copy()
    {
        try { if (Shown() is { Length: > 0 } s) Clipboard.SetText(s); }
        catch (System.Runtime.InteropServices.COMException) { } // another program holds the clipboard
    }

    private void Paste()
    {
        string text;
        try { text = Clipboard.GetText().Trim(); }
        catch (System.Runtime.InteropServices.COMException) { return; }
        PasteText(text);
    }

    internal void PasteText(string text)
    {
        if (text.Length is 0 or > 200 || Mode == CalcMode.Graphs) return;
        if (Mode == CalcMode.Programmer) { foreach (var c in text.ToUpperInvariant().Replace("0X", "")) if (_bits.Takes(c)) _bits.Press(c.ToString()); }
        else if (Sum.Evaluate(text) is not { } v) return;
        else if (Mode == CalcMode.Scientific) { Put(text.Replace('*', '×').Replace('/', '÷')); return; }
        else if (Mode == CalcMode.Converter) _amount = Sum.Show(v);
        else { _calc.Put(v); _given = Sum.Typed(text) is null ? null : Sum.Pretty(text); }
        _show();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (Busy) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Hot(key, Keyboard.Modifiers, e.OriginalSource is TextBox)) e.Handled = true;
    }

    internal bool Hot(Key key, ModifierKeys with, bool typing)
    {
        if (with == ModifierKeys.Alt && key is >= Key.D1 and <= Key.D6) { Use((CalcMode)(key - Key.D1)); return true; }
        if (typing) return false;
        if (with == ModifierKeys.Control)
        {
            switch (key)
            {
                case Key.C: Copy(); return true;
                case Key.V: Paste(); return true;
                case Key.H when Mode is CalcMode.Standard or CalcMode.Scientific: _history = !_history; Build(); return true;
                case Key.M or Key.R or Key.P or Key.Q or Key.L when Mode == CalcMode.Standard:
                    // Windows' own keys: memory store, recall, add, subtract, clear
                    if (key == Key.M) _press?.Invoke("MC");
                    _press?.Invoke(key switch { Key.R => "MR", Key.Q => "M−", Key.L => "MC", _ => "M+" });
                    return true;
            }
            return false;
        }
        var k = key switch
        {
            Key.Enter => "=", Key.Back => "back", Key.Delete => Mode is CalcMode.Standard or CalcMode.Programmer ? "CE" : "C",
            Key.Escape => Mode == CalcMode.Programmer ? "AC" : "C", Key.F9 => "±", Key.Decimal => ".", _ => null,
        };
        if (k is null || _press is null) return false;
        if (_history) { if (k == "C") { _history = false; Build(); } return true; }
        _press(k);
        return true;
    }

    /// <summary>What a typed letter means; false: nothing here.</summary>
    internal bool Type(string text)
    {
        if (_press is null || _history || text.Length != 1) return false;
        var c = text[0];
        var k = c switch
        {
            '*' or 'x' when Mode != CalcMode.Programmer || c == '*' => "×", '/' => "÷", '-' => "−", '+' => "+", '=' => "=", '.' or ',' => ".", >= '0' and <= '9' => text,
            _ => Mode switch
            {
                CalcMode.Standard => c switch { '%' => "%", '@' => "√", 'q' => "x²", 'r' => "1/x", _ => null },
                CalcMode.Programmer => c switch { '%' => "mod", '&' => "AND", '|' => "OR", '^' => "XOR", '~' => "NOT", '<' => "<<", '>' => ">>", _ when _bits.Takes(char.ToUpperInvariant(c)) => char.ToUpperInvariant(c).ToString(), _ => null },
                CalcMode.Scientific => c switch { '(' or ')' or '%' or 'e' => text, '^' => "x^y", '!' => "n!", 'p' => "π", 's' => "sin", 'o' => "cos", 't' => "tan", 'l' => "log", 'n' => "ln", '@' => "√", _ => null },
                _ => null,
            },
        };
        if (k is null) return false;
        _press(k);
        return true;
    }
}

internal static class Tops
{
    public static T Top<T>(this T e) where T : FrameworkElement { e.VerticalAlignment = VerticalAlignment.Top; return e; }
}
