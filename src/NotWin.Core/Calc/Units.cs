using System.Globalization;
using System.Text.RegularExpressions;

namespace NotWin.Core.Calc;

/// <summary>"1248 mm" or "5 km in miles" for the launcher.</summary>
public static partial class Units
{
    private readonly record struct Unit(string[] Names, string Kind, decimal Size, string Into);

    // name, kind, size in the kind's own unit, and what it is shown in when none is named
    private static readonly Unit[] All =
    [
        new(["mm"], "length", 0.001m, "m"), new(["cm"], "length", 0.01m, "in"), new(["m", "metre", "metres", "meter", "meters"], "length", 1, "ft"), new(["km"], "length", 1000, "mi"),
        new(["in", "inch", "inches"], "length", 0.0254m, "cm"), new(["ft", "foot", "feet"], "length", 0.3048m, "m"), new(["yd", "yard", "yards"], "length", 0.9144m, "m"), new(["mi", "mile", "miles"], "length", 1609.344m, "km"),
        new(["g", "gram", "grams"], "weight", 0.001m, "oz"), new(["kg", "kilo", "kilos"], "weight", 1, "lb"), new(["oz", "ounce", "ounces"], "weight", 0.028349523125m, "g"), new(["lb", "lbs", "pound", "pounds"], "weight", 0.45359237m, "kg"), new(["t", "tonne", "tonnes"], "weight", 1000, "kg"),
        new(["ml"], "volume", 0.001m, "l"), new(["l", "litre", "litres", "liter", "liters"], "volume", 1, "gal"), new(["gal", "gallon", "gallons"], "volume", 3.785411784m, "l"), new(["cup", "cups"], "volume", 0.2365882365m, "ml"),
        new(["b", "byte", "bytes"], "data", 1, "kb"), new(["kb"], "data", 1024, "mb"), new(["mb"], "data", 1048576, "gb"), new(["gb"], "data", 1073741824, "mb"), new(["tb"], "data", 1099511627776, "gb"),
        new(["kmh", "km/h", "kph"], "speed", 0.27777777777777778m, "mph"), new(["mph"], "speed", 0.44704m, "km/h"), new(["m/s"], "speed", 1, "km/h"),
        new(["sec", "secs", "second", "seconds"], "time", 1, "min"), new(["min", "mins", "minute", "minutes"], "time", 60, "h"), new(["h", "hr", "hour", "hours"], "time", 3600, "min"), new(["day", "days"], "time", 86400, "h"), new(["week", "weeks"], "time", 604800, "day"),
        new(["mm²", "mm2"], "area", 0.000001m, "cm²"), new(["cm²", "cm2"], "area", 0.0001m, "m²"), new(["m²", "m2", "sqm"], "area", 1, "ft²"), new(["ha", "hectare", "hectares"], "area", 10000, "acre"), new(["km²", "km2"], "area", 1000000, "mi²"),
        new(["in²", "in2"], "area", 0.00064516m, "cm²"), new(["ft²", "ft2", "sqft"], "area", 0.09290304m, "m²"), new(["acre", "acres"], "area", 4046.8564224m, "ha"), new(["mi²", "mi2"], "area", 2589988.110336m, "km²"),
        new(["j", "joule", "joules"], "energy", 1, "cal"), new(["kj"], "energy", 1000, "kcal"), new(["cal"], "energy", 4.184m, "J"), new(["kcal", "calories"], "energy", 4184, "kJ"), new(["wh"], "energy", 3600, "kJ"), new(["kwh"], "energy", 3600000, "kJ"), new(["btu"], "energy", 1055.05585262m, "kJ"),
        new(["watt", "watts"], "power", 1, "hp"), new(["kw"], "power", 1000, "hp"), new(["hp"], "power", 745.69987158227022m, "kW"),
        new(["pa"], "pressure", 1, "bar"), new(["kpa"], "pressure", 1000, "psi"), new(["bar"], "pressure", 100000, "psi"), new(["psi"], "pressure", 6894.757293168m, "bar"), new(["atm"], "pressure", 101325, "bar"), new(["mmhg"], "pressure", 133.322387415m, "kPa"),
        new(["deg", "degree", "degrees"], "angle", 1, "rad"), new(["rad", "radian", "radians"], "angle", 57.295779513082320877m, "deg"), new(["grad", "gradian", "gradians"], "angle", 0.9m, "deg"),
        new(["c", "°c", "celsius"], "heat", 1, "f"), new(["f", "°f", "fahrenheit"], "heat", 1, "c"), new(["kelvin"], "heat", 1, "c"),
    ];

    [GeneratedRegex(@"^\s*(-?[\d.,]+)\s*([a-z°/²]+2?)(?:\s+(?:in|to|as|=)\s+([a-z°/²]+2?))?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Shape();

    /// <summary>What was asked and the answer: ("1248 mm", "1.248 m").</summary>
    public static (string Asked, string Answer)? Convert(string? text)
    {
        if (text is null || text.Length > 60 || Shape().Match(text) is not { Success: true } m) return null;
        if (!decimal.TryParse(m.Groups[1].Value.Replace(",", ""), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)) return null;
        if (Find(m.Groups[2].Value) is not { } from || Find(m.Groups[3].Success ? m.Groups[3].Value : from.Into) is not { } to || from.Kind != to.Kind || Math.Abs(n) > 1e12m) return null;
        return ($"{Sum.Show(n)} {Name(from.Names[0])}", $"{Sum.Show(Short(Work(n, from, to)))} {Name(to.Names[0])}");
    }

    private static decimal Short(decimal v) => Math.Abs(v) is < 0.01m and > 0 ? v : Math.Round(v, Math.Abs(v) >= 100 ? 2 : 4);

    private static decimal Work(decimal n, Unit from, Unit to)
    {
        if (from.Kind != "heat") return n * from.Size / to.Size;
        var c = from.Names[0] switch { "f" => (n - 32) * 5 / 9, "kelvin" => n - 273.15m, _ => n };
        return to.Names[0] switch { "f" => c * 9 / 5 + 32, "kelvin" => c + 273.15m, _ => c };
    }

    // ---- for the converter

    public static IReadOnlyList<string> Kinds { get; } = [.. All.Select(u => u.Kind).Distinct()];
    public static string KindName(string kind) => kind == "heat" ? "Temperature" : char.ToUpperInvariant(kind[0]) + kind[1..];
    public static IReadOnlyList<string> Of(string kind) => [.. All.Where(u => u.Kind == kind).Select(u => Name(u.Names[0]))];

    /// <summary>The number in the other unit; both as <see cref="Of"/> names them.</summary>
    public static decimal? Between(decimal n, string from, string to)
    {
        try { return Find(from) is { } a && Find(to) is { } b && a.Kind == b.Kind ? Work(n, a, b) : null; }
        catch (OverflowException) { return null; }
    }

    private static string Name(string n) => n switch { "c" => "°C", "f" => "°F", "l" => "L", "ml" => "mL", "kmh" => "km/h", "b" => "bytes", "kb" or "mb" or "gb" or "tb" or "j" => n.ToUpperInvariant(), "kelvin" => "K", "watt" => "W", "kw" => "kW", "kj" => "kJ", "kwh" => "kWh", "wh" => "Wh", "btu" => "BTU", "pa" => "Pa", "kpa" => "kPa", "mmhg" => "mmHg", _ => n };

    private static Unit? Find(string name)
    {
        if (name == "K") name = "kelvin"; else if (name == "W") name = "watt";
        foreach (var u in All) if (u.Names.Contains(name.ToLowerInvariant())) return u;
        return null;
    }
}
