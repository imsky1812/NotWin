using System.Windows;
using System.Windows.Media;

namespace NotWin.Theme;

/// <summary>
/// The dock's colours follow Windows' light / dark app theme (Plan 13 follow-up, user 2026-11-26: "everything should
/// softly blend"). <c>DockWindow.xaml</c> uses these keys as DynamicResources; <see cref="Apply"/> swaps frozen brushes
/// in the app's resources, so the open dock recolours at once. Dark = a black pill; light = a white pill
/// with ink glyphs; both frosted (slightly see-through, Lucent). The accents are the one the user chose.
/// </summary>
public static class ShellTheme
{
    public static IReadOnlyList<string> Keys { get; } =
    [
        "Dock.Bg", "Dock.Line", "Dock.Text", "Dock.Dim", "Dock.Hover", "Dock.Active", "Dock.RunDot", "Dock.Ink",
        "Shell.Glass", "Shell.GlassAcrylic", "Shell.Pill", "Shell.PillEdge", "Shell.Text", "Shell.Dim", "Shell.Soft", "Shell.Faint", "Shell.Line",
        "Shell.Tile", "Shell.Card", "Shell.Disc", "Shell.Hover", "Shell.OnBg", "Shell.OnText", "Shell.OnDim", "Shell.Fill", "Shell.Accent", "Shell.Ink",
        "Shell.Field", "Shell.Circle", "Shell.Icon", "Shell.Placeholder", "Shell.RowSel", "Shell.Scrim", "Shell.BestCard",
        "Shell.Danger", "Shell.ScrollThumb", "Shell.ScrollThumbHover",
    ];

    /// <summary>True after <see cref="Apply"/> with light (for code that picks colours when it builds).</summary>
    public static bool Light { get; private set; }

    /// <summary>The theme was applied (code that sets colours itself re-applies them).</summary>
    public static event Action? Changed;

    private static readonly Dictionary<string, (Color Dark, Color Light)> Colours = new()
    {
        // Notch pill, quick settings, window previews (user 2026-11-26). Dark values are the old fixed colours.
        ["Shell.Glass"] = (Color.FromRgb(0x14, 0x14, 0x14), Color.FromArgb(0xF2, 0xF7, 0xF7, 0xF7)),   // panel / preview card
        // Quick panel fill over its DWM acrylic backdrop (non-layered window): translucent so the system blur reads
        // through, tinted to the Nothing near-black. Light value tuned by analogy to Shell.Glass (more opaque than dark
        // so text stays legible over an arbitrary wallpaper's blur).
        ["Shell.GlassAcrylic"] = (Color.FromArgb(0x73, 0x12, 0x12, 0x12), Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
        ["Shell.Pill"] = (Color.FromRgb(0x00, 0x00, 0x00), Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),    // the notch
        ["Shell.PillEdge"] = (Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x14, 0x00, 0x00, 0x00)),
        ["Shell.Text"] = (Color.FromRgb(0xE8, 0xE8, 0xE8), Color.FromRgb(0x10, 0x10, 0x10)),
        ["Shell.Dim"] = (Color.FromRgb(0x99, 0x99, 0x99), Color.FromRgb(0x6B, 0x6B, 0x6B)),
        ["Shell.Soft"] = (Color.FromRgb(0xCC, 0xCC, 0xCC), Color.FromRgb(0x33, 0x33, 0x33)),
        ["Shell.Faint"] = (Color.FromRgb(0x77, 0x77, 0x77), Color.FromRgb(0x9A, 0x9A, 0x9A)),
        ["Shell.Line"] = (Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x14, 0x00, 0x00, 0x00)),
        ["Shell.Tile"] = (Color.FromRgb(0x26, 0x26, 0x26), Color.FromRgb(0xE4, 0xE4, 0xE4)),           // off tile, track, chip
        ["Shell.Card"] = (Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF), Color.FromRgb(0xFF, 0xFF, 0xFF)),    // notification card
        ["Shell.Disc"] = (Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF), Color.FromRgb(0xEC, 0xEC, 0xEC)),    // a round button or pill on a card
        ["Shell.Hover"] = (Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x0A, 0x00, 0x00, 0x00)),
        // Nothing red accent in quick settings (user 2026-12-05): an "on" tile and the slider fills are red in both
        // modes, matching the desktop toggle widget's red-on. White text/glyphs sit on the red.
        // Shell.OnBg, Shell.Fill and Shell.Accent come from the chosen accent (Apply).
        ["Shell.OnText"] = (Color.FromRgb(0xF2, 0xF2, 0xF2), Color.FromRgb(0xF2, 0xF2, 0xF2)),
        ["Shell.OnDim"] = (Color.FromArgb(0xC2, 0xFF, 0xFF, 0xFF), Color.FromArgb(0xC2, 0xFF, 0xFF, 0xFF)),
        ["Shell.Ink"] = (Color.FromRgb(0x00, 0x00, 0x00), Color.FromRgb(0xFF, 0xFF, 0xFF)),            // a glyph cut out of Fill
        // The launcher (user 2026-11-26: "why did you leave the start menu like that"). Dark values = the old tokens.
        ["Shell.Field"] = (Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x0D, 0x00, 0x00, 0x00)),     // search box
        ["Shell.Circle"] = (Color.FromRgb(0x26, 0x26, 0x26), Color.FromRgb(0xE6, 0xE6, 0xE6)),                // app icon circle
        ["Shell.Icon"] = (Color.FromRgb(0xAA, 0xAA, 0xAA), Color.FromRgb(0x55, 0x55, 0x55)),
        ["Shell.Placeholder"] = (Color.FromRgb(0x66, 0x66, 0x66), Color.FromRgb(0x9A, 0x9A, 0x9A)),
        ["Shell.RowSel"] = (Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x0F, 0x00, 0x00, 0x00)),
        ["Shell.Scrim"] = (Color.FromArgb(0x73, 0x00, 0x00, 0x00), Color.FromArgb(0x33, 0x00, 0x00, 0x00)),
        ["Shell.BestCard"] = (Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x0A, 0x00, 0x00, 0x00)),
        // Destructive-text red: the soft #FF6B72 reads on dark glass; light mode needs a deeper red for contrast on near-white.
        ["Shell.Danger"] = (Color.FromRgb(0xFF, 0x6B, 0x72), Color.FromRgb(0xC8, 0x10, 0x2E)),
        // Thin scrollbar thumb: dark greys on dark panels, mid-greys on light panels (so it stays visible in both).
        ["Shell.ScrollThumb"] = (Color.FromRgb(0x3A, 0x3A, 0x3A), Color.FromRgb(0xC8, 0xC8, 0xC8)),
        ["Shell.ScrollThumbHover"] = (Color.FromRgb(0x5A, 0x5A, 0x5A), Color.FromRgb(0xAE, 0xAE, 0xAE)),
        ["Dock.Bg"] = (Color.FromArgb(0xE6, 0x00, 0x00, 0x00), Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF)), // frosted (Lucent)
        ["Dock.Line"] = (Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x14, 0x00, 0x00, 0x00)),
        ["Dock.Text"] = (Color.FromRgb(0xE8, 0xE8, 0xE8), Color.FromRgb(0x10, 0x10, 0x10)),
        ["Dock.Dim"] = (Color.FromRgb(0x99, 0x99, 0x99), Color.FromRgb(0x6B, 0x6B, 0x6B)),
        ["Dock.Hover"] = (Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x0F, 0x00, 0x00, 0x00)),
        ["Dock.Active"] = (Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x1A, 0x00, 0x00, 0x00)),
        ["Dock.RunDot"] = (Color.FromRgb(0xBB, 0xBB, 0xBB), Color.FromRgb(0x55, 0x55, 0x55)),
        ["Dock.Ink"] = (Color.FromRgb(0x10, 0x10, 0x10), Color.FromRgb(0xFF, 0xFF, 0xFF)), // the battery bolt's fill = the pill
    };

    public static void Apply(ResourceDictionary resources, bool light)
    {
        Light = light;
        foreach (var key in Keys)
        {
            var (dark, lite) = key switch
            {
                "Shell.OnBg" or "Shell.Fill" => (Accent.FillColour, Accent.DeepColour), // light: a deeper, calmer one on the near-white panel
                "Shell.Accent" => (Accent.FillColour, Accent.FillColour),
                _ => Colours[key],
            };
            var brush = new SolidColorBrush(light ? lite : dark);
            brush.Freeze();
            resources[key] = brush;
        }
        Changed?.Invoke();
    }
}

/// <summary>Binds a property to a theme resource and returns the element (for object initialisers in code).</summary>
public static class ThemedExtensions
{
    public static T Themed<T>(this T element, DependencyProperty property, string key) where T : FrameworkElement
    {
        element.SetResourceReference(property, key);
        return element;
    }
}
