using System.Text.Json;
using NotWin.Core;
using NotWin.Core.Update;

namespace NotWin.Update;

/// <summary>
/// Checks GitHub for a newer NotWin release and, on a click, downloads and runs its installer (update checker,
/// 2026-12-04). All IO is injected so the orchestration is unit-tested; the pure version logic lives in
/// <see cref="UpdateCheck"/>. The repo owner/name are pinned here, never read from a response, and the installer is
/// only ever fetched from a trusted github.com asset URL (<see cref="UpdateCheck.IsTrustedAssetUrl"/>).
/// </summary>
public sealed class UpdateService
{
    private const string Owner = "imsky1812";
    private const string Repo = "NotWin";

    private readonly Func<Version> _currentVersion;
    private readonly Func<ShellSettings> _getSettings;
    private readonly Action<Func<ShellSettings, ShellSettings>> _updateSettings;
    private readonly Action<string> _notify;
    private readonly Func<string, CancellationToken, Task<string>> _httpGetJson;
    private readonly Func<string, IProgress<double>?, CancellationToken, Task<string>> _downloadToTemp;
    private readonly Action<string> _launch;

    private string? _assetUrl; // set only when the latest release carries a trusted NotWin-Setup.exe asset

    /// <summary>The update window's data: a newer, installable release's version and its "what's new" lines. Null when there is no actionable update.</summary>
    public UpdateInfo? Available { get; private set; }

    public UpdateService(
        Func<Version> currentVersion,
        Func<ShellSettings> getSettings,
        Action<Func<ShellSettings, ShellSettings>> updateSettings,
        Action<string> notify,
        Func<string, CancellationToken, Task<string>> httpGetJson,
        Func<string, IProgress<double>?, CancellationToken, Task<string>> downloadToTemp,
        Action<string> launch)
    {
        _currentVersion = currentVersion;
        _getSettings = getSettings;
        _updateSettings = updateSettings;
        _notify = notify;
        _httpGetJson = httpGetJson;
        _downloadToTemp = downloadToTemp;
        _launch = launch;
    }

    public enum CheckOutcome { UpToDate, UpdateAvailable, Failed }

    public sealed record CheckResult(CheckOutcome Outcome, Version? Latest);

    /// <summary>A newer, installable release: its version and its release notes as display lines.</summary>
    public sealed record UpdateInfo(Version Version, IReadOnlyList<string> Notes);

    /// <summary>
    /// Fetches the latest release, compares it to the running version, and — when it is newer and not yet notified —
    /// raises the notice and remembers the tag. <paramref name="manual"/> distinguishes the Settings "Check now" call
    /// (its result is reported to the user either way) from the quiet startup check. Never throws: any failure is
    /// logged and returned as <see cref="CheckOutcome.Failed"/>.
    /// </summary>
    public async Task<CheckResult> CheckAsync(bool manual, CancellationToken ct = default)
    {
        string json;
        try { json = await _httpGetJson(UpdateCheck.LatestReleaseApiUrl(Owner, Repo), ct); }
        catch (Exception e) { Log.Error("update check: fetch failed", e); return new CheckResult(CheckOutcome.Failed, null); }

        string? tag;
        string? body = null;
        List<(string Name, string Url)> assets = [];
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
            body = root.TryGetProperty("body", out var bd) ? bd.GetString() : null;
            if (root.TryGetProperty("assets", out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var a in arr.EnumerateArray())
                {
                    var name = a.TryGetProperty("name", out var n) ? n.GetString() : null;
                    var url = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                    if (name is not null && url is not null) assets.Add((name, url));
                }
        }
        catch (Exception e) { Log.Error("update check: bad response", e); return new CheckResult(CheckOutcome.Failed, null); }

        if (string.IsNullOrWhiteSpace(tag)) { Log.Info("update check: no tag_name in response"); return new CheckResult(CheckOutcome.Failed, null); }

        var decision = UpdateCheck.Decide(tag, _currentVersion(), _getSettings().LastUpdateNotified);
        if (!decision.IsUpdate)
        {
            Log.Info("update check: up to date");
            _assetUrl = null;
            Available = null;
            return new CheckResult(CheckOutcome.UpToDate, decision.Latest);
        }

        var assetUrl = UpdateCheck.PickSetupAssetUrl(assets);
        _assetUrl = UpdateCheck.IsTrustedAssetUrl(assetUrl) ? assetUrl : null;
        if (_assetUrl is null)
        {
            // Newer version exists but nothing to run: report it (Settings still says "available") but don't show a
            // clickable row that would dead-end on a no-op download.
            Log.Info("update check: newer release but no trusted NotWin-Setup.exe asset; no actionable row shown");
            Available = null;
            return new CheckResult(CheckOutcome.UpdateAvailable, decision.Latest);
        }

        Available = new UpdateInfo(decision.Latest!, ReleaseNotes.ToLines(body));

        // Notify on the once-per-version auto path, and always on a manual "Check now" so the user who deferred an
        // update in an earlier session still gets the actionable panel row when they ask (plan Task 3). The notice uses
        // the normalized version so it reads the same as the Settings message.
        if (decision.ShouldNotify || manual)
        {
            _notify($"NotWin {decision.Latest} is available");
            _updateSettings(s => s with { LastUpdateNotified = tag });
            Log.Info($"update check: notified about {tag} (manual={manual})");
        }
        return new CheckResult(CheckOutcome.UpdateAvailable, decision.Latest);
    }

    /// <summary>Which step the update is on, so the window can show a matching styled view instead of native dialogs.</summary>
    public enum Phase { Downloading, Installing, Failed }

    /// <summary>
    /// Downloads the stored installer asset (reporting progress) and launches it quietly (the installer shows no native
    /// dialogs; UAC still follows). No-op unless a trusted asset was found. <paramref name="progress"/> gets 0..1 while
    /// downloading; <paramref name="onPhase"/> reports each step so the update window can swap its view in place.
    /// </summary>
    public async Task DownloadAndRunAsync(IProgress<double>? progress = null, Action<Phase>? onPhase = null, CancellationToken ct = default)
    {
        var url = _assetUrl;
        if (url is null || !UpdateCheck.IsTrustedAssetUrl(url)) { Log.Info("update: no trusted installer to run"); onPhase?.Invoke(Phase.Failed); return; }
        try
        {
            onPhase?.Invoke(Phase.Downloading);
            var path = await _downloadToTemp(url, progress, ct);
            onPhase?.Invoke(Phase.Installing);
            _launch(path);
            Log.Info("update: installer launched (quiet)");
        }
        catch (Exception e) { Log.Error("update: download/launch failed", e); onPhase?.Invoke(Phase.Failed); }
    }
}
