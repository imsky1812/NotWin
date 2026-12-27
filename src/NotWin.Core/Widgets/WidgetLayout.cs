using System.Text.Json.Serialization;
using NotWin.Core.Notch;

namespace NotWin.Core.Widgets;

/// <summary>Desktop widgets (spec §6.5).</summary>
[JsonConverter(typeof(TolerantEnumConverter<WidgetKind>))]
/// <remarks>Saved as numbers: new kinds are only ever appended (Agenda = "Up next", Plan 6b).</remarks>
public enum WidgetKind
{
    Clock, Snake, Timer, Calendar, Weather, Media, Battery, Photo, Folder, Agenda, TicTacToe, Notes, Alarm,
    // Plan 13: the Nothing widget sheet.
    Toggle, AnalogClock, WorldClock, StackedClock, Stopwatch, ScreenTime, SystemMeters, SunCompass,
    // User 2026-12-05: the Nothing lock-strip glance (date / time / weather / next event).
    Glance,
    // User 2026-12-05: a folder of URL bookmarks (opens in the browser).
    Bookmarks,
    // User 2026-12-05: a folder of file / folder shortcuts (opens in the default app / Explorer).
    Files,
    // User 2026-12-13: Nothing "Life in Dots" — year / month / day / hour elapsed as rows of dots.
    Life,
}

/// <summary>A widget's size in grid cells (136 px cells with 12 px gaps, unscaled; spec §5).</summary>
public readonly record struct WidgetSize(int W, int H)
{
    public static int Px(int cells) => cells * 136 + (cells - 1) * 12;
    [JsonIgnore] public int PxW => Px(W);
    [JsonIgnore] public int PxH => Px(H);
}

/// <summary>
/// A widget's own settings (Plan 5b): a photo frame's shape ("square" / "circle") and photo file names in its folder;
/// an app folder's dot picture and app ids; what a toggle, world clock or analogue clock shows (<see cref="Choice"/>,
/// Plan 13, see <see cref="WidgetChoices"/>); an app folder's name (<see cref="Title"/>, Plan 13). Null fields = defaults.
/// </summary>
public sealed record WidgetConfig(string? Shape = null, IReadOnlyList<string>? Photos = null, string? Picture = null, IReadOnlyList<string>? Apps = null,
    string? Choice = null, string? Title = null, IReadOnlyList<string>? Links = null, IReadOnlyList<string>? Paths = null);

/// <summary>
/// A widget instance at (X, Y): unscaled pixels from the layout origin, on the 74 px snap grid. <see cref="Id"/> tells
/// instances of the same kind apart (several photo frames and folders); "" until <see cref="DesktopLayout.Sanitize"/>
/// gives it one.
/// </summary>
public sealed record WidgetPlacement(WidgetKind Kind, WidgetSize Size, int X, int Y, string Id = "", WidgetConfig? Config = null);

public static class WidgetRules
{
    private static readonly WidgetSize S11 = new(1, 1), S21 = new(2, 1), S22 = new(2, 2), S31 = new(3, 1), S33 = new(3, 3), S42 = new(4, 2), S12 = new(1, 2);

    /// <summary>Allowed sizes in cycling order; the first is the default (mockup <c>W[].sizes</c>).</summary>
    public static IReadOnlyList<WidgetSize> Sizes(WidgetKind kind) => kind switch
    {
        WidgetKind.Clock => [S31, S21, S42],
        WidgetKind.Snake => [S22, S33],
        WidgetKind.Timer => [S22, S11, S21],
        WidgetKind.Calendar => [S22, S21, S11],
        WidgetKind.Agenda => [S22, S21, S42],
        WidgetKind.TicTacToe => [S22, S33],
        WidgetKind.Notes => [S22, S21, S42],
        WidgetKind.Alarm => [S21, S11],
        WidgetKind.Weather => [S21, S11, S22],
        WidgetKind.Media => [S21, S11, S22],
        WidgetKind.Photo => [S22, S11, S33],
        WidgetKind.Folder or WidgetKind.Bookmarks or WidgetKind.Files => [S11, S22],
        WidgetKind.Toggle or WidgetKind.WorldClock or WidgetKind.Stopwatch => [S11, S21],
        WidgetKind.AnalogClock or WidgetKind.SunCompass => [S11, S22],
        WidgetKind.StackedClock => [S12, S11],
        WidgetKind.ScreenTime or WidgetKind.SystemMeters => [S21, S22],
        WidgetKind.Glance => [S42, S21],
        WidgetKind.Life => [S22, S42],
        _ => [S11, S21, S22],
    };

    /// <summary>Photo frames, app folders, toggles and world clocks may be added any number of times; every other kind at most once.</summary>
    public static bool IsRepeatable(WidgetKind kind) => kind is WidgetKind.Photo or WidgetKind.Folder or WidgetKind.Toggle or WidgetKind.WorldClock or WidgetKind.Bookmarks or WidgetKind.Files;

    /// <summary>
    /// Round cards (Plan 13): corner radius half the shorter side, so 1×1 / 2×2 are circles and 2×1 / 1×2 pills. A photo
    /// frame is round when its shape is "circle".
    /// </summary>
    public static bool IsRound(WidgetPlacement p) => p.Kind switch
    {
        WidgetKind.Toggle or WidgetKind.AnalogClock or WidgetKind.WorldClock or WidgetKind.StackedClock or WidgetKind.Stopwatch
            or WidgetKind.SunCompass => true,
        WidgetKind.Photo => p.Config?.Shape == "circle",
        _ => false,
    };

    /// <summary>The order of the edit mode's ＋ Add picker.</summary>
    public static IReadOnlyList<WidgetKind> PickerOrder { get; } =
    [
        WidgetKind.Photo, WidgetKind.Folder, WidgetKind.Toggle, WidgetKind.Clock, WidgetKind.AnalogClock, WidgetKind.StackedClock,
        WidgetKind.WorldClock, WidgetKind.Snake, WidgetKind.TicTacToe, WidgetKind.Timer, WidgetKind.Stopwatch, WidgetKind.Calendar,
        WidgetKind.Agenda, WidgetKind.Notes, WidgetKind.Alarm, WidgetKind.Weather, WidgetKind.Media, WidgetKind.Battery,
        WidgetKind.ScreenTime, WidgetKind.SystemMeters, WidgetKind.SunCompass, WidgetKind.Glance, WidgetKind.Bookmarks, WidgetKind.Files,
        WidgetKind.Life,
    ];
}

/// <summary>
/// Where the desktop widgets are (spec §6.5 edit mode, mockup <c>W</c> / <c>overlaps</c> / drag-to-place): positions
/// snap to a 74 px grid (half a cell); a move that would overlap another widget is refused; a resize may overlap and is
/// then flagged until the widget is moved. Immutable: every change returns a new layout.
/// </summary>
public sealed record DesktopLayout(IReadOnlyList<WidgetPlacement> Widgets)
{
    public const int Snap = 74, Gap = 6;

    /// <summary>The least room kept free at the left and right of the screen.</summary>
    public const int Side = 44;

    /// <summary>
    /// Where the grid starts and how wide it is on a screen this wide: as many steps as fit, with the same room at both
    /// sides, so a widget pushed to the right ends as far from the edge as one at the left begins. (User 2026-12-23: with a
    /// fixed 80 at both sides the last step was refused for 4 pixels, and 150 stayed empty.)
    /// </summary>
    public static (double Left, int Width) Across(double screen)
    {
        const int last = Snap - 2 * Gap; // a widget ends this far past a step
        var steps = Math.Max(0, (int)Math.Floor((screen - 2 * Side - last) / Snap));
        var width = steps * Snap + last;
        return (Math.Max(0, (screen - width) / 2), width);
    }

    /// <summary>
    /// The first-run arrangement (user 2026-12-04: a tidy, good-looking desktop so a new install makes a strong first
    /// impression). A 3×3 block mixing round cards (analogue clock, dark-mode toggle, circular photo) with square ones.
    /// Choices are pre-normalized so <see cref="Sanitize"/> leaves them untouched. Only ever used when nothing is saved
    /// yet — an existing arrangement (kept in %APPDATA%, which survives reinstalls) is never replaced by this.
    /// </summary>
    public static DesktopLayout Default { get; } = new(
    [
        new(WidgetKind.AnalogClock, new(2, 2), 0, 0, Config: new WidgetConfig(Choice: "light")),
        new(WidgetKind.Weather, new(2, 1), 296, 0),
        new(WidgetKind.Calendar, new(2, 2), 592, 0),
        new(WidgetKind.Toggle, new(1, 1), 888, 0, Config: new WidgetConfig(Choice: "dark")),
        new(WidgetKind.Media, new(2, 1), 296, 148),
        new(WidgetKind.Battery, new(1, 1), 888, 148),
        new(WidgetKind.Snake, new(2, 2), 0, 296),
        new(WidgetKind.Photo, new(2, 2), 296, 296, Config: new WidgetConfig(Shape: "circle")),
        new(WidgetKind.SystemMeters, new(2, 1), 592, 296),
    ]);

    public static int SnapTo(double v) => (int)Math.Round(v / Snap, MidpointRounding.AwayFromZero) * Snap;

    /// <summary>True when widget <paramref name="index"/> overlaps another (the mockup's rule, 6 px apart).</summary>
    public bool Overlaps(int index) => OverlapsAt(Widgets, index, Widgets[index].Size, Widgets[index].X, Widgets[index].Y);

    private static bool OverlapsAt(IReadOnlyList<WidgetPlacement> all, int index, WidgetSize size, int x, int y)
    {
        for (var i = 0; i < all.Count; i++)
        {
            if (i == index) continue;
            var p = all[i];
            if (x < p.X + p.Size.PxW + Gap && x + size.PxW + Gap > p.X && y < p.Y + p.Size.PxH + Gap && y + size.PxH + Gap > p.Y)
                return true;
        }
        return false;
    }

    /// <summary>Snaps and clamps (x, y) into the area; refused (unchanged, false) when the result would overlap.</summary>
    public (DesktopLayout Layout, bool Moved) TryMove(int index, double x, double y, int areaW, int areaH)
    {
        var p = Widgets[index];
        var (nx, ny) = Clamp(p.Size, SnapTo(x), SnapTo(y), areaW, areaH);
        if (OverlapsAt(Widgets, index, p.Size, nx, ny)) return (this, false);
        return (With(index, p with { X = nx, Y = ny }), true);
    }

    /// <summary>
    /// With what a widget holds now (its notes, photos, apps) but the look it had here: undoing a move must never bring
    /// back an old note.
    /// </summary>
    public DesktopLayout Keeping(string id, WidgetConfig config)
    {
        var i = IndexOf(id);
        return i < 0 ? this : WithConfig(id, config with { Choice = Widgets[i].Config?.Choice, Shape = Widgets[i].Config?.Shape });
    }

    /// <summary>
    /// In another size, where it is or else in the nearest place that is free; null when there is no room for it.
    /// </summary>
    public DesktopLayout? Resized(int index, WidgetSize size, int areaW, int areaH)
    {
        var p = Widgets[index];
        if (!WidgetRules.Sizes(p.Kind).Contains(size)) return null;
        if (p.X + size.PxW <= areaW && p.Y + size.PxH <= areaH && !OverlapsAt(Widgets, index, size, p.X, p.Y)) return With(index, p with { Size = size });
        (int X, int Y)? best = null;
        var far = long.MaxValue;
        for (var y = 0; y + size.PxH <= areaH; y += Snap)
            for (var x = 0; x + size.PxW <= areaW; x += Snap)
            {
                long dx = x - p.X, dy = y - p.Y, d = dx * dx + dy * dy;
                if (d < far && !OverlapsAt(Widgets, index, size, x, y)) (best, far) = ((x, y), d);
            }
        return best is { } at ? With(index, p with { Size = size, X = at.X, Y = at.Y }) : null;
    }

    /// <summary>
    /// Everything moved together from the top left, in the order it is read now, without gaps; null when that does not
    /// fit or changes nothing.
    /// </summary>
    public DesktopLayout? Tidied(int areaW, int areaH)
    {
        var places = new Dictionary<int, WidgetPlacement>();
        var done = new List<WidgetPlacement>();
        foreach (var (p, i) in Widgets.Select((p, i) => (p, i)).OrderBy(t => t.p.Y).ThenBy(t => t.p.X))
        {
            if (FirstFree(done, p.Size, areaW, areaH, Snap * 2) is not { } at) return null;
            var moved = p with { X = at.X, Y = at.Y };
            done.Add(moved);
            places[i] = moved;
        }
        var tidy = Enumerable.Range(0, Widgets.Count).Select(i => places[i]).ToList();
        return tidy.SequenceEqual(Widgets) ? null : new(tidy);
    }

    /// <summary>The next allowed size; may overlap (then <see cref="Overlaps"/> flags it until moved).</summary>
    public DesktopLayout CycleSize(int index)
    {
        var p = Widgets[index];
        var sizes = WidgetRules.Sizes(p.Kind);
        var at = Math.Max(0, IndexOf(sizes, p.Size));
        return With(index, p with { Size = sizes[(at + 1) % sizes.Count] });
    }

    /// <summary>
    /// Makes a loaded layout valid for an area: null = the default seven (first run); an empty layout stays empty;
    /// unknown kinds and second copies of one-off kinds dropped (the first wins); disallowed sizes back to the default;
    /// positions snapped and clamped (overlaps kept, flagged); entries without an id, or with a repeated one, get a new
    /// id. Removed widgets are never added back (Plan 5b).
    /// </summary>
    public static DesktopLayout Sanitize(DesktopLayout? loaded, int areaW, int areaH, Func<string>? newId = null)
    {
        newId ??= () => NewId(Random.Shared);
        var source = loaded?.Widgets ?? Default.Widgets;
        var seenKinds = new HashSet<WidgetKind>();
        var seenIds = new HashSet<string>();
        var list = new List<WidgetPlacement>();
        foreach (var p in source)
        {
            if (p is null || !Enum.IsDefined(p.Kind)) continue;
            if (!WidgetRules.IsRepeatable(p.Kind) && !seenKinds.Add(p.Kind)) continue;
            var size = WidgetRules.Sizes(p.Kind).Contains(p.Size) ? p.Size : WidgetRules.Sizes(p.Kind)[0];
            var (x, y) = Clamp(size, SnapTo(p.X), SnapTo(p.Y), areaW, areaH);
            // Ids name folders on disk (photo frames): only short letters-and-digits ids are kept (security review).
            var id = p.Id is { Length: > 0 and <= 32 } i && i.All(char.IsAsciiLetterOrDigit) ? p.Id : "";
            while (string.IsNullOrEmpty(id) || !seenIds.Add(id)) id = newId();
            // Plan 13: a choice this build or PC doesn't know (sync, newer build) falls back to the kind's default.
            var config = WidgetChoices.HasChoice(p.Kind)
                ? (p.Config ?? new WidgetConfig()) with { Choice = WidgetChoices.Normalize(p.Kind, p.Config?.Choice) }
                : p.Config;
            list.Add(p with { Size = size, X = x, Y = y, Id = id, Config = config });
        }
        return new DesktopLayout(list);
    }

    /// <summary>
    /// For an arrangement made on another screen: a widget that ended up on an earlier one moves to the first free
    /// place. With no room left it stays, flagged as overlapping.
    /// </summary>
    public DesktopLayout Settled(int areaW, int areaH)
    {
        var list = new List<WidgetPlacement>();
        foreach (var p in Widgets)
            list.Add(OverlapsAt(list, -1, p.Size, p.X, p.Y) && FirstFree(list, p.Size, areaW, areaH) is { } free ? p with { X = free.X, Y = free.Y } : p);
        return new(list);
    }

    /// <summary>A new instance id: 8 lowercase hex characters.</summary>
    public static string NewId(Random rng) => rng.Next().ToString("x8", System.Globalization.CultureInfo.InvariantCulture)[..8];

    /// <summary>The index of the widget with <paramref name="id"/>, or -1.</summary>
    public int IndexOf(string id)
    {
        for (var i = 0; i < Widgets.Count; i++) if (Widgets[i].Id == id) return i;
        return -1;
    }

    /// <summary>What ＋ Add offers: repeatable kinds always, a one-off kind only while it is not on the desktop.</summary>
    public IReadOnlyList<WidgetKind> Addable() =>
        WidgetRules.PickerOrder.Where(k => WidgetRules.IsRepeatable(k) || Widgets.All(p => p.Kind != k)).ToList();

    /// <summary>
    /// A new widget at its default size in the first free snapped spot (from the top-left); with no room, at the
    /// top-left, where it is flagged as overlapping until moved.
    /// </summary>
    public (DesktopLayout Layout, string Id) Add(WidgetKind kind, int areaW, int areaH, Func<string> newId, WidgetConfig? config = null)
    {
        var size = WidgetRules.Sizes(kind)[0];
        var (x, y) = FirstFree(Widgets, size, areaW, areaH) ?? (0, 0);
        var id = newId();
        while (IndexOf(id) >= 0) id = newId();
        return (new DesktopLayout([.. Widgets, new WidgetPlacement(kind, size, x, y, id, config)]), id);
    }

    /// <summary>Without the widget <paramref name="id"/> (unchanged when there is none).</summary>
    public DesktopLayout Remove(string id) =>
        IndexOf(id) < 0 ? this : new DesktopLayout(Widgets.Where(p => p.Id != id).ToList());

    /// <summary>The widget <paramref name="id"/> with new settings (unchanged when there is none).</summary>
    public DesktopLayout WithConfig(string id, WidgetConfig config)
    {
        var i = IndexOf(id);
        return i < 0 ? this : With(i, Widgets[i] with { Config = config });
    }

    private static (int X, int Y)? FirstFree(IReadOnlyList<WidgetPlacement> list, WidgetSize size, int areaW, int areaH, int step = Snap)
    {
        for (var y = 0; y + size.PxH <= areaH; y += step)
            for (var x = 0; x + size.PxW <= areaW; x += step)
                if (!OverlapsAt(list, -1, size, x, y)) return (x, y);
        return null;
    }

    private static (int X, int Y) Clamp(WidgetSize size, int x, int y, int areaW, int areaH)
    {
        var maxX = Math.Max(0, (areaW - size.PxW) / Snap * Snap);
        var maxY = Math.Max(0, (areaH - size.PxH) / Snap * Snap);
        return (Math.Clamp(x, 0, maxX), Math.Clamp(y, 0, maxY));
    }

    private DesktopLayout With(int index, WidgetPlacement p)
    {
        var list = Widgets.ToList();
        list[index] = p;
        return new DesktopLayout(list);
    }

    private static int IndexOf(IReadOnlyList<WidgetSize> sizes, WidgetSize s)
    {
        for (var i = 0; i < sizes.Count; i++) if (sizes[i] == s) return i;
        return -1;
    }
}
