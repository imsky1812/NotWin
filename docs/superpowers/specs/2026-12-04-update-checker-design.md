# NotWin update checker — design

**Date:** 2026-12-04
**Status:** awaiting approval

## Intent / why

Everyone who installs NotWin via `NotWin-Setup.exe` is on a fixed version with no way
to learn that a newer release exists. We want each installed copy to notice when a newer
GitHub release is published and offer to update — without any server, telemetry, or list
of who installed. The check is **pull-based**: the app asks GitHub, nothing is pushed to it.

## Goals

- On startup (a few seconds in, in the background) and on demand from Settings, compare the
  running version to the latest GitHub release of `imsky1812/NotWin`.
- When a newer release exists, announce it through NotWin's own notch (transient, ~3.6s) and
  — the part that matters for the action — leave a **persistent, clickable row in the quick
  panel's notification list** (the same `NotifyLocal` + `AddLocal` path the Timer and alarms
  use). Notify once per new version.
- Clicking the panel row **downloads `NotWin-Setup.exe` from that release and launches it**
  (Windows still shows the UAC prompt; the user completes the install). The notch banner is
  transient and click-through, so it is the announcement, not the action surface.
- A Settings row shows the current version and a "Check now" button with inline feedback
  ("up to date" / "v1.5.4 available" / "couldn't check").

## Non-goals

- No server, no push notifications, no analytics, no collecting who has installed.
- No silent/automatic install — the user always sees UAC and completes it themselves.
- No background polling loop beyond the once-per-launch check (plus manual).
- No in-place patching; we reuse the existing full installer.

## Anti-goals (would make this a failure even if it "works")

- Nagging on every launch about the same version the user has chosen to skip for now.
- Running an executable from any source other than the pinned repo's release asset over HTTPS.
- Taking the shell down if GitHub is unreachable, rate-limited, or returns junk — the check
  must fail silently (logged) like the other guarded services.

## Constraints

- **Trust anchor:** the download URL must be the `browser_download_url` of the
  `NotWin-Setup.exe` asset on the latest release of `imsky1812/NotWin`, fetched over HTTPS
  from `api.github.com`. The repo owner/name is pinned in code, never taken from a response
  field that could redirect it. (NotWin's setup exe has no trusted publisher Authenticode
  signature — it's signed per-PC at install — so we cannot verify a publisher signature on the
  download. SHA-256 verification is possible later once releases publish a checksum; out of scope now.)
- **Rate limit:** unauthenticated GitHub API is 60 req/hr/IP; once-per-launch is far under it.
- **No new failure surface:** created and run inside a try/catch in `OnStartup`, like every
  other service; any failure is logged and ignored.
- No Claude attribution in commits/PRs (user is sole contributor).

## Approaches considered

1. **Pull from GitHub Releases API, notify via the existing notch/panel path.** *(chosen)*
   Pure version/decision logic in `NotWin.Core` (testable), HTTP + download + launch + notch
   wiring in the WPF app. Reuses `NotifyLocal`/`AddLocal`, `ShellLinkNative`, the Settings
   option-record pattern, and the HttpClient style already used by weather/calendar. Smallest
   new surface, fits the codebase exactly.
2. **Windows toast via `AppNotificationManager`.** Rejected: NotWin deliberately has no toast-
   *sending* code; it renders notices in its own notch. A toast would be a brand-new, separate
   notification surface inconsistent with the rest of the shell.
3. **Push (server → clients).** Rejected in the prior conversation: needs a backend and an
   install list, contradicts the no-telemetry / personal-use nature of the project.

## Decisions made (the "how" the user chose or I defaulted)

- **Click action:** download `NotWin-Setup.exe` from the release and launch it (user choice).
- **Cadence:** once per launch (background, ~a few seconds after start) + manual in Settings
  (user choice).
- **Notify once per version** *(my call)*: persist the last-notified release tag in
  `ShellSettings`; the automatic notice fires only when the latest tag differs from both the
  running version and the last-notified tag. The manual "Check now" always reports the result,
  even for a version already notified.
- **Version model** *(my call)*: parse the release `tag_name` by stripping a leading `v` and
  reading it as a `System.Version`; compare against the running assembly version. A tag that
  doesn't parse is treated as "no update" (logged).
- **Where the code lives** *(my call)*: `NotWin.Core/Update/` for pure logic
  (`UpdateCheck` — URL building, tag parsing, is-newer, should-notify) with unit tests;
  `NotWin/Update/UpdateService.cs` for the HTTP GET, the download-to-temp, the launch, and the
  notch/panel wiring; a new `UpdateOptions` record passed into the Settings window.
- **Download location** *(my call)*: a temp file in `%TEMP%` (not Downloads), launched then left
  for the OS to clean — we're handing off to the installer, not archiving the binary.

## What's left to the builder

- Exact JSON shape to deserialize from `releases/latest` (need `tag_name` and `assets[].name` /
  `assets[].browser_download_url`); pick `NotWin-Setup.exe` by asset name.
- The Settings UI row's visual treatment (consistent with existing rows).
- The panel's notification rows currently invoke `NotificationService.OpenApp(appId)` on click.
  The update row needs a **different** action (download + run), so the builder adds an update-
  specific click path — e.g. a reserved AppId the panel recognizes, or a small action hook on
  the notification item — rather than overloading `OpenApp`.
- Delay/debounce for the startup check (a few seconds after the shell is up).
```
