# NotWin Update Checker Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Each installed NotWin notices when a newer GitHub release exists and offers a one-click download-and-run of the new installer, with no server or telemetry.

**Architecture:** Pure version/decision logic in `NotWin.Core/Update` (unit-tested); HTTP fetch, download, launch, and notch/panel wiring in `NotWin/Update/UpdateService.cs` with IO injected so it is testable. The notice rides the existing `NotifyLocal` (notch) + `AddLocal` (quick-panel list) path; the panel row carries the click that triggers the download.

**Tech Stack:** C#/.NET 10, WPF, xUnit. `HttpClient` (as used by `WeatherService`), `System.Text.Json`, `System.Version`.

**Spec:** `docs/superpowers/specs/2026-12-04-update-checker-design.md`

## Global Constraints

- Repo owner/name pinned in code: owner `imsky1812`, repo `NotWin`. Never read the repo identity from a response.
- Download only from a release asset `browser_download_url` whose scheme is `https` and whose host is `github.com` or ends with `.github.com`. Refuse anything else.
- GitHub API calls send a generic `User-Agent: NotWin-UpdateCheck` and `Accept: application/vnd.github+json`. Never put the user's name/email in any request.
- Every entry point runs inside try/catch and fails silently (logged via `NotWin.Core.Log`) — the shell must never go down because of the update check.
- Asset file name to match: `NotWin-Setup.exe`.
- No Claude attribution in commits (user is sole contributor).

## Review Focus

- Tag without revision (`v1.5.3`) vs 4-part running version (`1.5.3.0`): must compare equal, not "newer" → Task 1 test.
- Non-numeric / pre-release tag (`v1.6.0-beta`, `latest`): treated as no update, no throw → Task 1 test.
- Release has no `NotWin-Setup.exe` asset (only source archives): no actionable download, no throw → Task 1 test (`PickSetupAssetUrl` → null).
- Asset URL on an untrusted host (tampered response): download/run refuses → Task 3 test (`IsTrustedAssetUrl`).
- GitHub unreachable / non-success / malformed JSON / rate-limited 403: `CheckAsync` returns a Failed result, nothing persisted, no throw → Task 3 test.
- Same newer version already notified: automatic check does not re-notify; manual check still reports it available → Task 1 `Decide` test + Task 3 test.

---

### Task 1: Core update-decision logic

**Files:**
- Create: `src/NotWin.Core/Update/UpdateCheck.cs`
- Modify: `src/NotWin.Core/ShellSettings.cs` (add one property)
- Test: `tests/NotWin.Core.Tests/Update/UpdateCheckTests.cs`

**Interfaces:**
- Produces:
  - `static string UpdateCheck.LatestReleaseApiUrl(string owner, string repo)`
  - `static Version? UpdateCheck.ParseTag(string? tag)` — strips a leading `v`/`V`, parses to `System.Version` normalized to `Major.Minor.Build` (Build floored at 0); `null` if it does not parse.
  - `static string? UpdateCheck.PickSetupAssetUrl(IEnumerable<(string Name, string Url)> assets, string assetName = "NotWin-Setup.exe")`
  - `static bool UpdateCheck.IsTrustedAssetUrl(string? url)` — `https` and host `github.com` / `*.github.com`.
  - `record UpdateDecision(bool IsUpdate, bool ShouldNotify, Version? Latest, string? LatestTag)`
  - `static UpdateDecision UpdateCheck.Decide(string? latestTag, Version current, string? lastNotifiedTag)` — `IsUpdate` = tag parses and normalized `> ` normalized current; `ShouldNotify` = `IsUpdate && !string.Equals(latestTag, lastNotifiedTag, StringComparison.Ordinal)`.
  - `ShellSettings.LastUpdateNotified` — `public string? LastUpdateNotified { get; init; }`.

- [ ] **Step 1: Write the failing tests** in `UpdateCheckTests.cs`:

```csharp
[Fact] public void Tag_without_revision_is_not_newer_than_four_part_current() {
    var d = UpdateCheck.Decide("v1.5.3", new Version(1,5,3,0), null);
    Assert.False(d.IsUpdate);
}
[Fact] public void Higher_patch_is_an_update() {
    var d = UpdateCheck.Decide("v1.5.4", new Version(1,5,3,0), null);
    Assert.True(d.IsUpdate);
    Assert.Equal(new Version(1,5,4), d.Latest);
}
[Fact] public void Prerelease_or_garbage_tag_is_no_update() {
    Assert.False(UpdateCheck.Decide("v1.6.0-beta", new Version(1,5,3,0), null).IsUpdate);
    Assert.False(UpdateCheck.Decide("latest", new Version(1,5,3,0), null).IsUpdate);
    Assert.Null(UpdateCheck.ParseTag("v1.6.0-beta"));
}
[Fact] public void Already_notified_version_still_an_update_but_not_renotified() {
    var d = UpdateCheck.Decide("v1.5.4", new Version(1,5,3,0), "v1.5.4");
    Assert.True(d.IsUpdate);
    Assert.False(d.ShouldNotify);
}
[Fact] public void New_version_should_notify() {
    Assert.True(UpdateCheck.Decide("v1.5.4", new Version(1,5,3,0), "v1.5.3").ShouldNotify);
}
[Fact] public void PickSetupAsset_returns_matching_url_else_null() {
    var assets = new[] { ("source.zip","https://x/s.zip"), ("NotWin-Setup.exe","https://github.com/imsky1812/NotWin/releases/download/v1.5.4/NotWin-Setup.exe") };
    Assert.EndsWith("NotWin-Setup.exe", UpdateCheck.PickSetupAssetUrl(assets));
    Assert.Null(UpdateCheck.PickSetupAssetUrl(new[] { ("source.zip","https://x/s.zip") }));
}
[Fact] public void ApiUrl_is_pinned_releases_latest() {
    Assert.Equal("https://api.github.com/repos/imsky1812/NotWin/releases/latest", UpdateCheck.LatestReleaseApiUrl("imsky1812","NotWin"));
}
```

- [ ] **Step 2: Run the tests, verify they fail** — Run: `dotnet test tests/NotWin.Core.Tests -c Release`. Expected: FAIL (UpdateCheck does not exist).
- [ ] **Step 3: Implement `UpdateCheck` and the `UpdateDecision` record** in `src/NotWin.Core/Update/UpdateCheck.cs` to the signatures above; normalization in `ParseTag` constructs `new Version(v.Major, v.Minor, Math.Max(v.Build, 0))`.
- [ ] **Step 4: Add `LastUpdateNotified`** to `ShellSettings.cs` beside `WallpaperSeeded`.
- [ ] **Step 5: Run the tests, verify they pass** — Run: `dotnet test tests/NotWin.Core.Tests -c Release`. Expected: PASS (all, including the existing 777).
- [ ] **Step 6: Commit** — `feat(update): core release-version decision logic`.

---

### Task 2: Notification update hook + panel routing

**Files:**
- Modify: `src/NotWin/Notifications/NotificationService.cs`
- Modify: `src/NotWin/Panel/NotificationsSection.cs:119-123`
- Test: `tests/NotWin.Tests/Notifications/UpdateNotificationTests.cs`

**Interfaces:**
- Consumes: nothing from Task 1.
- Produces on `NotificationService`:
  - `public const string UpdateAppId = "notwin:update";`
  - `public NotificationItem AddUpdate(string text)` — like `AddLocal` but with `AppId = UpdateAppId`; de-duplicates by removing any existing local item whose AppId is `UpdateAppId` first (only one update row at a time).
  - `public event Action? UpdateClicked;`
  - `public void RaiseUpdateClicked()` — invokes `UpdateClicked` (via `Post`).

- [ ] **Step 1: Write the failing tests** in `UpdateNotificationTests.cs`:

```csharp
[Fact] public async Task AddUpdate_lists_one_update_item_with_sentinel_appid() {
    var s = new NotificationService();
    s.AddUpdate("NotWin v1.5.4 is available");
    s.AddUpdate("NotWin v1.5.5 is available"); // replaces, not stacks
    var all = await s.GetAllAsync();
    var updates = all.Where(i => i.AppId == NotificationService.UpdateAppId).ToList();
    Assert.Single(updates);
    Assert.Contains("1.5.5", updates[0].Text);
}
[Fact] public void RaiseUpdateClicked_fires_event() {
    var s = new NotificationService();
    var fired = false;
    s.UpdateClicked += () => fired = true;
    s.RaiseUpdateClicked();
    Assert.True(fired);
}
```

- [ ] **Step 2: Run the tests, verify they fail** — Run: `dotnet test tests/NotWin.Tests -c Release`. Expected: FAIL (members missing).
- [ ] **Step 3: Implement `UpdateAppId`, `AddUpdate`, `UpdateClicked`, `RaiseUpdateClicked`** in `NotificationService.cs`.
- [ ] **Step 4: Route the panel click** in `NotificationsSection.cs` card handler: `if (g.AppId == NotificationService.UpdateAppId) _service.RaiseUpdateClicked(); else _service.OpenApp(g.AppId);` then `_closePanel();`.
- [ ] **Step 5: Run the tests, verify they pass** — Run: `dotnet test tests/NotWin.Tests -c Release`. Expected: PASS.
- [ ] **Step 6: Commit** — `feat(update): notification update row + panel click routing`.

---

### Task 3: UpdateService orchestration

**Files:**
- Create: `src/NotWin/Update/UpdateService.cs`
- Test: `tests/NotWin.Tests/Update/UpdateServiceTests.cs`

**Interfaces:**
- Consumes: `UpdateCheck`, `UpdateDecision`, `ShellSettings.LastUpdateNotified` (Task 1); `NotificationService.AddUpdate` + `UpdateClicked` (Task 2).
- Produces `public sealed class UpdateService`:
  - ctor `UpdateService(Func<Version> currentVersion, Func<ShellSettings> getSettings, Action<Func<ShellSettings,ShellSettings>> updateSettings, Action<string> notify, Func<string,CancellationToken,Task<string>> httpGetJson, Func<string,CancellationToken,Task<string>> downloadToTemp, Action<string> launch)` — `notify(text)` is the notch+panel announcement; `httpGetJson(url, ct)` returns the response body; `downloadToTemp(url, ct)` returns the local path; `launch(path)` starts the installer.
  - `enum CheckOutcome { UpToDate, UpdateAvailable, Failed }`
  - `record CheckResult(CheckOutcome Outcome, Version? Latest)`
  - `async Task<CheckResult> CheckAsync(bool manual, CancellationToken ct = default)` — GET `UpdateCheck.LatestReleaseApiUrl(owner,repo)`, parse `tag_name` + `assets[]` (name, browser_download_url) with `System.Text.Json`; `UpdateCheck.Decide(...)`; when `IsUpdate` and the asset url is picked and `IsTrustedAssetUrl`, store it in a field; when `ShouldNotify` (auto) or `manual && IsUpdate`, call `notify(...)` and persist `LastUpdateNotified = latestTag`. Any exception / non-JSON / missing tag → `Failed`, nothing persisted.
  - `async Task DownloadAndRunAsync(CancellationToken ct = default)` — only if a trusted asset url is stored: `downloadToTemp` then `launch`; otherwise log and return.
  - owner/repo are `const` (`imsky1812` / `NotWin`).

- [ ] **Step 1: Write the failing tests** in `UpdateServiceTests.cs` using fakes for the injected delegates:

```csharp
const string Json = """{"tag_name":"v1.5.4","assets":[{"name":"NotWin-Setup.exe","browser_download_url":"https://github.com/imsky1812/NotWin/releases/download/v1.5.4/NotWin-Setup.exe"}]}""";

[Fact] public async Task Newer_release_notifies_and_persists() {
    string? notified = null; string? saved = null;
    var svc = Make(Json, cur: new Version(1,5,3,0), last: null, notify: t => notified = t, save: tag => saved = tag);
    var r = await svc.CheckAsync(manual: false);
    Assert.Equal(UpdateService.CheckOutcome.UpdateAvailable, r.Outcome);
    Assert.Contains("1.5.4", notified);
    Assert.Equal("v1.5.4", saved);
}
[Fact] public async Task Already_notified_does_not_renotify_on_auto() {
    string? notified = null;
    var svc = Make(Json, new Version(1,5,3,0), last: "v1.5.4", notify: t => notified = t, save: _ => {});
    await svc.CheckAsync(manual: false);
    Assert.Null(notified);
}
[Fact] public async Task Manual_reports_available_even_if_already_notified() {
    var svc = Make(Json, new Version(1,5,3,0), last: "v1.5.4", notify: _ => {}, save: _ => {});
    Assert.Equal(UpdateService.CheckOutcome.UpdateAvailable, (await svc.CheckAsync(manual: true)).Outcome);
}
[Fact] public async Task Http_failure_returns_Failed_and_persists_nothing() {
    var saved = false;
    var svc = Make(json: null /* httpGet throws */, new Version(1,5,3,0), null, _ => {}, _ => saved = true);
    Assert.Equal(UpdateService.CheckOutcome.Failed, (await svc.CheckAsync(manual: true)).Outcome);
    Assert.False(saved);
}
[Fact] public async Task Untrusted_asset_host_is_not_downloaded() {
    const string bad = """{"tag_name":"v1.5.4","assets":[{"name":"NotWin-Setup.exe","browser_download_url":"https://evil.example/NotWin-Setup.exe"}]}""";
    var launched = false;
    var svc = Make(bad, new Version(1,5,3,0), null, _ => {}, _ => {}, launch: _ => launched = true);
    await svc.CheckAsync(manual: true);
    await svc.DownloadAndRunAsync();
    Assert.False(launched);
}
[Fact] public async Task Trusted_asset_downloads_then_launches() {
    var launched = (string?)null;
    var svc = Make(Json, new Version(1,5,3,0), null, _ => {}, _ => {}, launch: p => launched = p);
    await svc.CheckAsync(manual: true);
    await svc.DownloadAndRunAsync();
    Assert.NotNull(launched);
}
```

(`Make(...)` is a test helper that builds `UpdateService` with a fake `httpGetJson` returning `json` — or throwing when `json` is null — a `downloadToTemp` returning a fixed fake path, and the given `currentVersion`/settings/notify/save/launch.)

- [ ] **Step 2: Run the tests, verify they fail** — Run: `dotnet test tests/NotWin.Tests -c Release`. Expected: FAIL (UpdateService missing).
- [ ] **Step 3: Implement `UpdateService`** to the interface above; JSON parsed with `System.Text.Json` (`JsonDocument`); the stored asset url is set only when `UpdateCheck.IsTrustedAssetUrl` passes.
- [ ] **Step 4: Run the tests, verify they pass** — Run: `dotnet test tests/NotWin.Tests -c Release`. Expected: PASS.
- [ ] **Step 5: Commit** — `feat(update): UpdateService check/download/run with injected IO`.

---

### Task 4: App startup wiring + Settings "Check now" row

**Files:**
- Modify: `src/NotWin/App.xaml.cs` (in/after the notifications block in `StartLauncher`, and `ShowSettings`)
- Modify: `src/NotWin/Settings/SettingsWindow.cs` (add `UpdateOptions` record; render a row)

**Interfaces:**
- Consumes: `UpdateService` (Task 3), `NotificationService` (Task 2), `_notch.NotifyLocal` ([NotchController.cs:101](src/NotWin/Notch/NotchController.cs#L101)).
- Produces on `SettingsWindow`: `public sealed record UpdateOptions(Func<string> CurrentVersion, Func<Task<string>> CheckNow);` added as the last optional parameter of `ShowOrActivate`.

- [ ] **Step 1: Construct `UpdateService` in `StartLauncher`** after `_notifications.StartAsync()`, inside a try/catch:
  - `currentVersion` = `() => System.Reflection.Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0,0,0)`.
  - `notify` = `text => { _notch?.NotifyLocal("NotWin", text, icon); _notifications?.AddUpdate(text); }` where `icon` is an existing notch icon key (use the same one the Timer notice uses, `"timer"`, unless a more fitting key already exists in the notch's icon set).
  - `httpGetJson` = an `HttpClient` GET with the `User-Agent`/`Accept` headers from Global Constraints.
  - `downloadToTemp` = GET bytes → `Path.Combine(Path.GetTempPath(), "NotWin-Setup.exe")`.
  - `launch` = `path => Process.Start(new ProcessStartInfo(path){ UseShellExecute = true })` (the setup self-elevates → UAC).
  - Subscribe `_notifications.UpdateClicked += () => _ = updateService.DownloadAndRunAsync();`.
- [ ] **Step 2: Schedule the startup check** — a one-shot `DispatcherTimer` (~5 s) that runs `_ = updateService.CheckAsync(manual: false)` once, then stops.
- [ ] **Step 3: Add `UpdateOptions`** to `SettingsWindow` and pass it from `ShowSettings`: `CurrentVersion` returns the assembly version string; `CheckNow` runs `CheckAsync(manual: true)` and maps the outcome to a user string ("You're on the latest version." / "NotWin vX.Y.Z is available — open the notifications panel to update." / "Couldn't check for updates right now.").
- [ ] **Step 4: Render the Settings row** — current version label + a "Check now" button (reusing the window's existing button style) that calls `CheckNow` and shows the returned string.
- [ ] **Step 5: Build and verify** — Run: `pwsh -NoProfile -ExecutionPolicy Bypass -File build/build.ps1`. Expected: builds and signs, exit 0 (the Native-AOT-watchdog warning is expected and benign).
- [ ] **Step 6: Commit** — `feat(update): startup check, notch/panel notice, Settings check-now`.

---

## Notes for the executor

- `NotWin.Tests` is a WPF test project that already references the app assembly (it tests `AppIconCache`); if a test needs STA, use the project's existing STA fact attribute pattern. The Task 2/3 tests avoid UI and should not need STA.
- Full app build/sign is `build/build.ps1`; Core-only tests run via `dotnet test tests/NotWin.Core.Tests`. Do not ship/version-bump here — releasing is a separate step the user drives.
