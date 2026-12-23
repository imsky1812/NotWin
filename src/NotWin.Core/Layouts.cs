using System.Text.Json;
using NotWin.Core.Notch;
using NotWin.Core.Widgets;

namespace NotWin.Core;

/// <summary>What using a layout replaced, to go back to it.</summary>
public sealed record LayoutBefore(DesktopLayout? Desktop, DashboardLayout? Notch, string Scale, string? Accent);

/// <summary>
/// A look that can be given to someone else: where the widgets and the notch's tiles are, their size and the accent.
/// Nothing personal is in it: no photos, apps, links, files, folder names, places or ids.
/// </summary>
public sealed record SharedLayout(string Name, string? Accent, string? Scale, DesktopLayout? Desktop, DashboardLayout? Notch, int NotWinLayout = 1)
{
    public const int MostWidgets = 60, LongestName = 40;
    private const int LargestFile = 256 * 1024;

    public static SharedLayout From(ShellSettings s, string name) => new(Tidy(name), AccentColours.Of(s.Accent).Id, s.WidgetScale,
        new([.. (s.WidgetList?.Widgets ?? []).Select(p => p with { Id = "", Config = Plain(p) })]), DashboardLayout.Sanitize(s.NotchLayout));

    private static WidgetConfig? Plain(WidgetPlacement p) =>
        p.Config is { } c && (c.Shape ?? c.Choice) is not null ? new(Shape: c.Shape, Choice: c.Choice) : null;

    public string Text() => JsonSerializer.Serialize(this, JsonFile.Options);

    /// <summary>Null: not a layout. The text may come from anyone: whatever it holds beyond a layout is dropped.</summary>
    public static SharedLayout? Read(string text)
    {
        if (text.Length > LargestFile) return null;
        try
        {
            if (JsonSerializer.Deserialize<SharedLayout>(text, JsonFile.Options) is not { NotWinLayout: >= 1, Desktop: { Widgets: { } widgets } } l) return null;
            if (!text.Contains("\"notWinLayout\"", StringComparison.Ordinal)) return null; // some other JSON
            return new(Tidy(l.Name), AccentColours.Of(l.Accent).Id, l.Scale is "S" or "M" or "L" ? l.Scale : "M",
                new([.. widgets.Where(p => p is not null && Enum.IsDefined(p.Kind)).Take(MostWidgets).Select(p => p with
                {
                    Id = "",
                    Config = p.Config is null ? null : new(Shape: p.Config.Shape == "circle" ? "circle" : p.Config.Shape is null ? null : "square",
                        Choice: WidgetChoices.HasChoice(p.Kind) ? WidgetChoices.Normalize(p.Kind, p.Config.Choice) : null),
                })]),
                l.Notch is { Pages: not null, Removed: not null } n ? DashboardLayout.Sanitize(n) : null);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or ArgumentException or NullReferenceException) { return null; }
    }

    /// <summary>
    /// These settings with this layout. A widget that is on the desktop already keeps its photos, apps, links and files;
    /// one too far out for this screen moves to the nearest free place there is.
    /// </summary>
    public ShellSettings On(ShellSettings mine, int areaW, int areaH, Func<string>? newId = null)
    {
        newId ??= () => DesktopLayout.NewId(Random.Shared);
        var left = (mine.WidgetList?.Widgets ?? []).ToList();
        var used = left.Select(p => p.Id).ToHashSet();
        var next = new List<WidgetPlacement>();
        foreach (var p in Desktop?.Widgets ?? [])
        {
            // The one of its kind that shows the same comes first: two toggles do not change places.
            var own = left.FirstOrDefault(m => m.Kind == p.Kind && m.Config?.Choice == p.Config?.Choice) ?? left.FirstOrDefault(m => m.Kind == p.Kind);
            if (own is not null) left.Remove(own);
            var id = own?.Id;
            while (string.IsNullOrEmpty(id)) id = newId() is { } made && used.Add(made) ? made : null;
            next.Add(p with { Id = id, Config = own?.Config is { } c ? c with { Shape = p.Config?.Shape ?? c.Shape, Choice = p.Config?.Choice ?? c.Choice } : p.Config });
        }
        return mine with
        {
            WidgetList = DesktopLayout.Sanitize(new(next), areaW, areaH, newId).Settled(areaW, areaH),
            NotchLayout = Notch ?? mine.NotchLayout, WidgetScale = Scale ?? mine.WidgetScale, Accent = Accent,
            LayoutBefore = new(mine.WidgetList, mine.NotchLayout, mine.WidgetScale, mine.Accent),
        };
    }

    public static ShellSettings Back(ShellSettings s) => s.LayoutBefore is not { } b ? s
        : s with { WidgetList = b.Desktop, NotchLayout = b.Notch, WidgetScale = b.Scale, Accent = b.Accent, LayoutBefore = null };

    /// <summary>A name that is also a file's: no path, no control letters.</summary>
    public static string Tidy(string? name)
    {
        var t = new string([.. (name ?? "").Where(c => !char.IsControl(c) && !Path.GetInvalidFileNameChars().Contains(c) && c is not ('<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*'))]).Trim(' ', '.');
        if (t.Length > LongestName) t = t[..LongestName].Trim(' ', '.');
        return t.Length == 0 || Files.FileNames.Problem(t + ".x") is not null ? "Layout" : t;
    }
}

/// <summary>The layouts that were saved or opened, one file each.</summary>
public sealed class LayoutShelf(string dataFolder)
{
    public const string Kind = ".notwin";
    private readonly string _folder = Path.Combine(dataFolder, "layouts");

    public IReadOnlyList<string> Names()
    {
        try { return Directory.Exists(_folder) ? [.. Directory.EnumerateFiles(_folder, "*" + Kind).Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.CurrentCultureIgnoreCase).Take(100)] : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    private string PathOf(string name) => Path.Combine(_folder, SharedLayout.Tidy(name) + Kind);

    /// <summary>Never over another one: "Work", "Work 2". Returns the name it got.</summary>
    public string Add(SharedLayout l)
    {
        Directory.CreateDirectory(_folder);
        var name = l.Name;
        for (var i = 2; File.Exists(PathOf(name)); i++) name = $"{l.Name[..Math.Min(l.Name.Length, SharedLayout.LongestName - 4)]} {i}";
        File.WriteAllText(PathOf(name), (l with { Name = name }).Text());
        return name;
    }

    public SharedLayout? Get(string name) => ReadFile(PathOf(name));
    public void Delete(string name) => File.Delete(PathOf(name));

    public static SharedLayout? ReadFile(string path)
    {
        try { return new FileInfo(path) is { Exists: true, Length: < 1 << 20 } ? SharedLayout.Read(File.ReadAllText(path)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
