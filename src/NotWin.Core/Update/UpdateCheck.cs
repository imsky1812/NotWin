namespace NotWin.Core.Update;

/// <summary>
/// The outcome of comparing the latest GitHub release to the running build.
/// <paramref name="IsUpdate"/> is true when the latest tag parses and is newer; <paramref name="ShouldNotify"/> is
/// true when it is newer AND differs from the tag we last told the user about (so we notify once per version).
/// </summary>
public sealed record UpdateDecision(bool IsUpdate, bool ShouldNotify, Version? Latest, string? LatestTag);

/// <summary>
/// Pure release-version logic for the update checker (design 2026-12-04). No IO: the WPF-side UpdateService does the
/// HTTP, download and launch and feeds the strings here. The repo owner/name are pinned by the caller, never read
/// from a response.
/// </summary>
public static class UpdateCheck
{
    public static string LatestReleaseApiUrl(string owner, string repo) =>
        $"https://api.github.com/repos/{owner}/{repo}/releases/latest";

    /// <summary>
    /// Parses a release tag (an optional leading "v") into a version normalized to Major.Minor.Build so it compares
    /// cleanly against a 4-part assembly version. Returns null when the tag is not a plain numeric version
    /// (e.g. a pre-release like "v1.6.0-beta", or "latest").
    /// </summary>
    public static Version? ParseTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var t = tag.Trim();
        if (t.Length > 0 && (t[0] == 'v' || t[0] == 'V')) t = t[1..];
        return Version.TryParse(t, out var v) ? Normalize(v) : null;
    }

    public static UpdateDecision Decide(string? latestTag, Version current, string? lastNotifiedTag)
    {
        var latest = ParseTag(latestTag);
        var isUpdate = latest is not null && latest > Normalize(current);
        var shouldNotify = isUpdate && !string.Equals(latestTag, lastNotifiedTag, StringComparison.Ordinal);
        return new UpdateDecision(isUpdate, shouldNotify, latest, latestTag);
    }

    /// <summary>The download URL of the asset named <paramref name="assetName"/>, or null if the release has none.</summary>
    public static string? PickSetupAssetUrl(IEnumerable<(string Name, string Url)> assets, string assetName = "NotWin-Setup.exe")
    {
        foreach (var (name, url) in assets)
            if (string.Equals(name, assetName, StringComparison.OrdinalIgnoreCase))
                return url;
        return null;
    }

    /// <summary>True only for an https URL on github.com (or a *.github.com host): the trust anchor for the download.</summary>
    public static bool IsTrustedAssetUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttps) return false;
        return string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)
            || uri.Host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase);
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}
