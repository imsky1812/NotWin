using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using NotWin.Core.Calc;

namespace NotWin.Apps.Calc;

// Graphs, and the rates for the converter's currencies.
internal sealed partial class CalculatorView
{
    private const string Money = "currency";
    private static readonly Lazy<HttpClient> Http = new(() => new HttpClient { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 1 << 20 });

    /// <summary>The bank's list. Nothing about the user or the amount is sent.</summary>
    internal static Func<Task<string>> AskBank { get; set; } = () => Http.Value.GetStringAsync("https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml");

    private sealed class KeptRates
    {
        public DateTime Asked { get; set; }
        public string Day { get; set; } = "";
        public Dictionary<string, decimal> Rates { get; set; } = [];
    }

    private static readonly string[] Always = ["EUR", "USD", "GBP", "INR", "JPY"];
    private MoneyRates? _money;
    private bool _moneyAsked, _moneyFailed;

    private IReadOnlyList<string> UnitsNow => _kind == Money ? [.. (_money?.Rates.Keys.AsEnumerable() ?? Always).OrderBy(MoneyRates.NameOf, StringComparer.Ordinal)] : Units.Of(_kind);

    private decimal? Converted(decimal n) => _kind == Money ? _money?.Between(n, _fromUnit, _toUnit) : Units.Between(n, _fromUnit, _toUnit);

    private void Kind(string kind)
    {
        _kind = kind;
        if (kind == Money)
        {
            var mine = new RegionInfo(CultureInfo.CurrentCulture.Name).ISOCurrencySymbol;
            (_fromUnit, _toUnit) = (_kept.From ?? (mine == "USD" ? "EUR" : "USD"), _kept.To ?? mine);
            _ = Rates();
        }
        else { var u = Units.Of(kind); (_fromUnit, _toUnit) = (u[0], u[1]); }
        Build();
    }

    /// <summary>As the menus do.</summary>
    internal void Convert(string kind, string? from, string? to)
    {
        Kind(kind);
        if (from is not null) UseUnit(true, from);
        if (to is not null) UseUnit(false, to);
    }

    private void UseUnit(bool from, string unit)
    {
        if (from) _fromUnit = unit; else _toUnit = unit;
        KeepMoney();
        Build();
    }

    private void KeepMoney()
    {
        if (_kind != Money) return;
        (_kept.From, _kept.To) = (_fromUnit, _toUnit);
        Remembered.Save("calculator", _kept);
    }

    // The bank gives new ones once on a working day, about 16:00.
    private async Task Rates()
    {
        if (_moneyAsked) return;
        _moneyAsked = true;
        var kept = Remembered.Load<KeptRates>("rates");
        if (DateOnly.TryParseExact(kept.Day, "yyyy-MM-dd", out var day) && kept.Rates.Count > 1) _money = new(day, kept.Rates);
        if (_money is null || DateTime.UtcNow - kept.Asked is { TotalHours: > 6 or < 0 })
            try
            {
                if (MoneyRates.Read(await AskBank()) is { } now)
                {
                    _money = now;
                    Remembered.Save("rates", new KeptRates { Asked = DateTime.UtcNow, Day = now.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Rates = now.Rates });
                }
                else _moneyFailed = true;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException) { _moneyFailed = true; }
        if (_money is { } m)
        {
            if (!m.Rates.ContainsKey(_fromUnit) && _kind == Money) _fromUnit = "USD"; // the bank has no rate for this country's
            if (!m.Rates.ContainsKey(_toUnit) && _kind == Money) _toUnit = _fromUnit == "EUR" ? "USD" : "EUR";
        }
        if (_moneyFailed) _moneyAsked = false; // again the next time it is opened
        if (Mode == CalcMode.Converter && _kind == Money) Build();
        _moneyFailed = _moneyFailed && _money is null;
    }

    private string MoneySays => _money is { } m ? $"European Central Bank, {m.Day:d MMMM yyyy}" : _moneyFailed ? "No rates: the internet can't be reached" : "Fetching the rates";

    // ---- graphs

    private readonly TextBox[] _fields = new TextBox[3];
    private int _field;

    private Grid Graphs()
    {
        var graph = new Graph { Curves = [null, null, null] };
        if (_place is { } was) graph.Place = was;
        var read = Look.Mono("", 11.5, Look.Text);
        var tools = Look.Row(Small("RAD", "Angles", () => { _graphTurn = _graphTurn == 180 ? Math.PI : 180; Build(); }), Look.Round("zoomout", "Zoom out", () => Move(() => graph.Zoom(1.5)), 32, 15), Look.Round("zoomin", "Zoom in", () => Move(() => graph.Zoom(1 / 1.5)), 32, 15), Look.Round("home", "Back to the middle", () => Move(graph.Home), 32, 15));
        ((TextBlock)((Chip)tools.Children[0]).Content).Text = _graphTurn == 180 ? "DEG" : "RAD";
        var bar = new Border { CornerRadius = new(17), Background = Look.Card, Padding = new(4, 1, 2, 1), Child = tools, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(8) };
        void Move(Action a) { a(); _place = graph.Place; }
        var card = new Border { CornerRadius = new(26), Background = Look.Card, Padding = new(1), Child = new Grid { Children = { graph, read, bar } } };
        (read.HorizontalAlignment, read.VerticalAlignment, read.Margin, read.IsHitTestVisible) = (HorizontalAlignment.Left, VerticalAlignment.Top, new(18, 17, 0, 0), false);
        card.SizeChanged += (_, _) => graph.Clip = new System.Windows.Media.RectangleGeometry(new(0, 0, Math.Max(0, card.ActualWidth - 2), Math.Max(0, card.ActualHeight - 2)), 25, 25);
        graph.MouseLeftButtonUp += (_, _) => _place = graph.Place;
        graph.MouseWheel += (_, _) => _place = graph.Place;

        var lines = new StackPanel();
        var values = new TextBlock[3];
        for (var i = 0; i < 3; i++)
        {
            var at = i;
            var field = _fields[i] = Look.Field(15);
            field.Text = _kept.Graphs[i];
            field.CaretIndex = field.Text.Length;
            AutomationProperties.SetName(field, "Function " + (i + 1));
            values[i] = Look.Mono("", 11.5, Look.Text);
            void Take()
            {
                var typed = field.Text.Trim();
                var c = Curve.Read(typed, _graphTurn);
                field.Foreground = c is not null || typed.Length == 0 ? Look.Text : Look.Danger;
                graph.Curves[at] = c;
                graph.InvalidateVisual();
            }
            field.TextChanged += (_, _) => { _kept.Graphs[at] = field.Text.Length > 200 ? "" : field.Text; Take(); };
            field.GotKeyboardFocus += (_, _) => _field = at;
            field.LostKeyboardFocus += (_, _) => Remembered.Save("calculator", _kept);
            Take();
            var dot = new Border { Width = 9, Height = 9, CornerRadius = new(4.5), Background = i switch { 0 => Look.Accent, 1 => Look.Text, _ => Look.Dim }, HorizontalAlignment = HorizontalAlignment.Left };
            lines.Children.Add(new Border { Height = 44, CornerRadius = new(22), Background = Look.Card, Padding = new(17, 0, 16, 0), Margin = new(0, 8, 0, 0), Child = Look.Columns("20 26 * Auto", dot, Look.Mono("y =", 12), field, values[i].Gap(left: 8)) });
        }
        graph.Read += x =>
        {
            read.Text = x is { } v ? "x " + graph.Says(v) : "";
            for (var i = 0; i < 3; i++) values[i].Text = x is { } n && graph.Curves[i]?.At(n) is { } y ? double.IsFinite(y) ? graph.Says(y) : "none" : "";
        };
        var keys = new WrapPanel { Margin = new(-2, 10, -8, 0) };
        foreach (var (k, puts, says) in new[] { ("x", "x", "x"), ("x²", "x^2", "x squared"), ("√", "sqrt(", "Square root"), ("sin", "sin(", "sin"), ("cos", "cos(", "cos"), ("tan", "tan(", "tan"), ("ln", "ln(", "ln"), ("e^", "exp(", "e to the power of"), ("|x|", "abs(", "Size without its sign"), ("π", "pi", "Pi"), ("(", "(", "("), (")", ")", ")"), ("^", "^", "To the power of") })
        {
            var c = new Chip { Height = 30, MinWidth = 34, Radius = new(15), Rest = Look.Card, Over = Look.CardHover, Padding = new(10, 0, 10, 0), Margin = new(0, 0, 6, 6), Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Center, Content = Look.Words(k, 13), ToolTip = says };
            AutomationProperties.SetName(c, "Type " + says);
            c.Click += (_, _) =>
            {
                var f = _fields[_field];
                var i = f.SelectionStart;
                f.Text = f.Text.Remove(i, f.SelectionLength).Insert(i, puts);
                f.CaretIndex = i + puts.Length;
                Keyboard.Focus(f);
            };
            keys.Children.Add(c);
        }
        _show = () => { };
        var g = new Grid { RowDefinitions = { new(), new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } } };
        g.Children.Add(card);
        g.Children.Add(lines.At(row: 1));
        g.Children.Add(keys.At(row: 2));
        return g;
    }

    private double _graphTurn = Math.PI;
    private (double, double, double)? _place;
}
