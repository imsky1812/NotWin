using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace NotWin.Core.Calc;

/// <param name="Day">The day the rates are of.</param>
/// <param name="Rates">How much of each one euro buys; the euro itself is in it.</param>
public sealed record MoneyRates(DateOnly Day, Dictionary<string, decimal> Rates)
{
    /// <summary>The European Central Bank's daily list (free, no account).</summary>
    public static MoneyRates? Read(string xml)
    {
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), new() { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 1 << 20 });
            var cubes = XDocument.Load(reader).Descendants().Where(e => e.Name.LocalName == "Cube").ToList();
            if (!DateOnly.TryParseExact(cubes.Select(c => c.Attribute("time")?.Value).FirstOrDefault(t => t is not null), "yyyy-MM-dd", out var day)) return null;
            var rates = new Dictionary<string, decimal> { ["EUR"] = 1 };
            foreach (var c in cubes)
                if (c.Attribute("currency")?.Value is { Length: 3 } name && decimal.TryParse(c.Attribute("rate")?.Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var rate) && rate > 0) rates[name] = rate;
            return rates.Count > 1 ? new(day, rates) : null;
        }
        catch (XmlException) { return null; }
    }

    public decimal? Between(decimal n, string from, string to)
    {
        if (!Rates.TryGetValue(from, out var a) || !Rates.TryGetValue(to, out var b)) return null;
        try { var v = n / a * b; return Math.Abs(v) is < 0.01m and > 0 ? Math.Round(v, 6) : Math.Abs(v) < 1 ? Math.Round(v, 4) : Math.Round(v, 2); }
        catch (OverflowException) { return null; }
    }

    private static readonly Dictionary<string, string> Names = new()
    {
        ["EUR"] = "Euro", ["USD"] = "US dollar", ["JPY"] = "Japanese yen", ["BGN"] = "Bulgarian lev", ["CZK"] = "Czech koruna", ["DKK"] = "Danish krone", ["GBP"] = "British pound", ["HUF"] = "Hungarian forint", ["PLN"] = "Polish zloty",
        ["RON"] = "Romanian leu", ["SEK"] = "Swedish krona", ["CHF"] = "Swiss franc", ["ISK"] = "Icelandic krona", ["NOK"] = "Norwegian krone", ["TRY"] = "Turkish lira", ["AUD"] = "Australian dollar", ["BRL"] = "Brazilian real",
        ["CAD"] = "Canadian dollar", ["CNY"] = "Chinese yuan", ["HKD"] = "Hong Kong dollar", ["IDR"] = "Indonesian rupiah", ["ILS"] = "Israeli shekel", ["INR"] = "Indian rupee", ["KRW"] = "South Korean won", ["MXN"] = "Mexican peso",
        ["MYR"] = "Malaysian ringgit", ["NZD"] = "New Zealand dollar", ["PHP"] = "Philippine peso", ["SGD"] = "Singapore dollar", ["THB"] = "Thai baht", ["ZAR"] = "South African rand",
    };

    public static string NameOf(string code) => Names.GetValueOrDefault(code, code);
}
