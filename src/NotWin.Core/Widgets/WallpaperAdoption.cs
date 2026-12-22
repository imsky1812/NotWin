namespace NotWin.Core.Widgets;

/// <summary>
/// Which wallpapers NotWin blurs and dots by itself when they show up on the desktop (user 2026-12-22): any picture the
/// user applied, never NotWin's own output (that would blur the blur, again and again) and never Windows Spotlight, which
/// changes by itself.
/// </summary>
public static class WallpaperAdoption
{
    /// <param name="current">The file Windows shows; null or empty for a solid colour or a slideshow.</param>
    /// <param name="ownFolder">Where NotWin writes the wallpapers it makes.</param>
    public static bool ShouldAdopt(string? current, string ownFolder)
    {
        if (string.IsNullOrWhiteSpace(current)) return false;
        if (LucentWallpaper.Owns(current)) return false;
        if (string.Equals(Path.GetDirectoryName(current), ownFolder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return false;
        // Windows' cached copy does not say whose picture it is: it may be a copy of ours.
        if (Path.GetFileName(current).StartsWith("TranscodedWallpaper", StringComparison.OrdinalIgnoreCase)) return false;
        return !current.Contains(@"\IrisService\", StringComparison.OrdinalIgnoreCase)
               && !current.Contains("ContentDeliveryManager", StringComparison.OrdinalIgnoreCase);
    }
}
