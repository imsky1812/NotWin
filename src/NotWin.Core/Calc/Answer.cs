namespace NotWin.Core.Calc;

/// <summary>What the launcher answers by itself: a sum, or a measure in another unit.</summary>
/// <param name="More">Further lines: what it is, what was asked, the answer.</param>
public sealed record Answer(string Asked, string Value, string Unit, IReadOnlyList<(string Label, string Asked, string Value)> More)
{
    /// <summary>What Enter copies.</summary>
    public string Copied => Value;

    public static Answer? For(string? query)
    {
        if (Units.Convert(query) is { } u)
        {
            var parts = u.Answer.Split(' ', 2);
            return new(u.Asked, parts[0], parts[1], []);
        }
        if (Sum.Typed(query) is not { } v) return null;
        var asked = Sum.Pretty(query!);
        var more = new List<(string, string, string)>();
        // "1248 × 1.18" is mostly a tax or a tip: the share alone is worth seeing.
        if (asked.Split(" × ") is [var a, var b] && decimal.TryParse(a, System.Globalization.CultureInfo.InvariantCulture, out var x) && decimal.TryParse(b, System.Globalization.CultureInfo.InvariantCulture, out var y) && y is > 1 and < 2)
            more.Add(("Also", $"{Sum.Show((y - 1) * 100)}% of {a}", Sum.Show(x * (y - 1))));
        if (asked.Split(' ') is [var first, ..] && decimal.TryParse(first, System.Globalization.CultureInfo.InvariantCulture, out var n) && n is >= 10 and < 1e9m && Units.Convert(first + " mm") is { } mm)
            more.Add(("Units", mm.Asked, mm.Answer));
        return new(asked + " =", Sum.Show(v), "", more);
    }
}
