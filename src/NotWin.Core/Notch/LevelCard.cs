namespace NotWin.Core.Notch;

public enum LevelKind { Volume, Brightness, Device }

/// <summary>What the notch shows after a volume or brightness key, or when the sound goes to another device.</summary>
/// <param name="Name">The device; <paramref name="Battery"/> only when it reports one.</param>
public sealed record LevelCard(LevelKind Kind, int Percent, bool Muted = false, string? Name = null, int? Battery = null)
{
    /// <summary>Windows says "Headphones (WH-1000XM4)": the first part is what the user calls it, unless it says nothing.</summary>
    public static string ShortName(string name)
    {
        var at = name.IndexOf(" (", StringComparison.Ordinal);
        return at > 0 ? name[..at].Trim() : name.Trim();
    }

    public static bool IsWorn(string? name) => name is not null && new[] { "head", "ear", "bud", "pod" }.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Which brightness changes were the user's: Windows also reports its own (light sensor, plugging in or out). A key moves it
/// by a good step at once; the sensor creeps.
/// </summary>
public sealed class BrightnessSteps
{
    private int? _last;
    private DateTimeOffset _quietUntil;

    /// <summary>The level last reported.</summary>
    public int? Last => _last;

    public void Quiet(DateTimeOffset until) => _quietUntil = until;

    public bool IsKey(int percent, DateTimeOffset now)
    {
        var before = _last;
        _last = percent;
        return before is { } b && Math.Abs(percent - b) >= 4 && now >= _quietUntil;
    }
}
