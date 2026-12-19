namespace NotWin.Core;

public sealed record ShellSettings
{
    public bool KeepDockVisible { get; init; } = false;
    public bool StartWithWindows { get; init; } = true;
    public string WidgetScale { get; init; } = "M";

    /// <summary>Spec §5 global widget scale: S 50 %, M 65 % (default), L 80 %.</summary>
    public static double ScaleFactor(string? scale) => scale switch { "S" => 0.5, "L" => 0.8, _ => 0.65 };
    public IReadOnlyList<PinnedApp> PinnedApps { get; init; } = [];
    public bool PinsImported { get; init; } = false;

    /// <summary>The panel's one-time "turn off Windows' pop-ups" tip was dismissed ("Got it").</summary>
    public bool BannerTipDismissed { get; init; } = false;

    /// <summary>The notch dashboard's pages and removed tiles (null = the default layout). Sanitized on use.</summary>
    public Notch.DashboardLayout? NotchLayout { get; init; }

    /// <summary>The timer's length in minutes (spec §6.5 default 25), saved when − / + change it while idle.</summary>
    public int TimerMinutes { get; init; } = 25;

    /// <summary>The weather tile's place (spec §6.5: a city the user types in Settings); null until set.</summary>
    public Forecast.WeatherPlace? Weather { get; init; }

    /// <summary>
    /// Plan 5 layout (one widget per kind, no ids). Read once to convert into <see cref="WidgetList"/> and never written
    /// again, so an older build reading this file still finds its layout.
    /// </summary>
    public Widgets.DesktopLayout? Widgets { get; init; }

    /// <summary>The desktop widget instances (Plan 5b): null = not converted yet. Sanitized on use.</summary>
    public Widgets.DesktopLayout? WidgetList { get; init; }

    /// <summary>Plan 7: live window previews when hovering a running app in the dock.</summary>
    public bool WindowPreviews { get; init; } = true;

    /// <summary>The "notifs" toggle: when on, the notch hides notification bodies and shows only which app notified.</summary>
    public bool NotificationPrivacy { get; init; }

    /// <summary>
    /// "Hide notch" (user 2026-12-19): when on, the notch stays hidden and comes down only while the pointer dwells at
    /// the top edge; transient notifications still pop. Off (default) keeps the notch always on, its original behaviour.
    /// </summary>
    public bool NotchAutoHide { get; init; }

    /// <summary>The snake widget's best score.</summary>
    public int SnakeBest { get; init; }


    /// <summary>Plan 9: the folder settings, notes and alarms are kept in for other PCs (null: sync off). Per PC.</summary>
    public string? SyncFolder { get; init; }

    /// <summary>The tic-tac-toe widget's score (Plan 9).</summary>
    public Widgets.GameScore TicTacToeScore { get; init; } = new();

    /// <summary>A picture the user chose as the wallpaper (Plan 15, user 2026-12-03); null uses the Lucent wallpapers. Per PC.</summary>
    public string? CustomWallpaper { get; init; }

    /// <summary>Bumped each time the custom wallpaper is regenerated, so its file name changes and Windows drops the cached copy.</summary>
    public int CustomWallpaperGen { get; init; }

    /// <summary>
    /// First run has adopted the user's own Windows wallpaper as the NotWin wallpaper (user 2026-12-04): tried once so a
    /// fresh install inherits what was already on the desktop, blurred + dotted. Per PC.
    /// </summary>
    public bool WallpaperSeeded { get; init; }

    /// <summary>
    /// The GitHub release tag the user was last told about (update checker, 2026-12-04), so the automatic check
    /// notifies once per new version instead of every launch. Null until the first notice.
    /// </summary>
    public string? LastUpdateNotified { get; init; }
}
