namespace NotWin.Core;

/// <summary>One choice of accent colour, as 0xRRGGBB. White text reads on <paramref name="Fill"/> and <paramref name="Deep"/>.</summary>
/// <param name="Fill">Lit switches, knobs, dots and the bigger buttons.</param>
/// <param name="Deep">The same on NotWin's near-white panels.</param>
/// <param name="OnDark">Small text on a dark card.</param>
/// <param name="OnLight">Small text on a light card.</param>
public sealed record AccentColour(string Id, string Name, uint Fill, uint Deep, uint OnDark, uint OnLight);

/// <summary>What the red may be instead. Warnings, "end task" and delete stay red whatever is chosen.</summary>
public static class AccentColours
{
    public static IReadOnlyList<AccentColour> All { get; } =
    [
        new("red", "Red", 0xD71921, 0xBE1C24, 0xFF5A60, 0xC8141C),
        new("orange", "Orange", 0xC2410C, 0xAD3A0B, 0xFF8A4C, 0xB23C0B),
        new("green", "Green", 0x15803D, 0x137237, 0x4ADE80, 0x15733A),
        new("teal", "Teal", 0x0F766E, 0x0E6A63, 0x2DD4BF, 0x0F6B64),
        new("blue", "Blue", 0x2563EB, 0x1F56CF, 0x6EA8FF, 0x1D4FC4),
        new("violet", "Violet", 0x7C3AED, 0x6D31D4, 0xB08CFF, 0x6930CC),
        new("pink", "Pink", 0xBE2A6B, 0xAB2560, 0xFF7AB0, 0xAD2560),
        new("grey", "Grey", 0x6B6B6B, 0x5E5E5E, 0xBDBDBD, 0x555555),
    ];

    /// <summary>Unknown or none: red.</summary>
    public static AccentColour Of(string? id) => All.FirstOrDefault(a => a.Id == id) ?? All[0];

    /// <summary>The choice in a settings file, for the programs that only read it; null when it cannot be read now.</summary>
    public static string? InSettings(string dataFolder)
    {
        try
        {
            using var s = new FileStream(Path.Combine(dataFolder, "settings.json"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var j = System.Text.Json.JsonDocument.Parse(s);
            return j.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object && j.RootElement.TryGetProperty("accent", out var a) && a.ValueKind == System.Text.Json.JsonValueKind.String ? Of(a.GetString()).Id : All[0].Id;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return null; }
    }
}
