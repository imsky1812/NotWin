# Update window with "what's new" — design

**Date:** 2026-12-04
**Status:** awaiting approval
**Builds on:** `2026-12-04-update-checker-design.md` (the update checker, shipped v1.5.4)

## Intent / why

Today, clicking the update row downloads and runs the installer immediately — the user never
sees what the new version changes. The user wants a step that shows "what's new" (the release
notes they write) before anything is downloaded, in an update window.

## Goals

- Parse the GitHub release notes (`body`) from the response we already fetch — no extra API call.
- Clicking the quick-panel update row opens an **"Update available" window** showing:
  - the new version (e.g. "NotWin 1.5.5"),
  - the what's-new points from the release notes,
  - **Update now** (downloads + runs the installer — UAC follows) and **Later** (closes).
- Nothing downloads until the user presses **Update now**.
- The Settings ABOUT card, when an update is available, offers the same window (an "What's new…"
  affordance) so the notes are reachable there too.

## Non-goals

- No change to the checker's cadence, trust anchor, notify-once, or failure handling.
- No auto-popping window on startup (the notch/panel notice still announces; the window opens on a click).
- No full Markdown rendering — the notes are shown as headings + bullet lines, not rich HTML.

## Anti-goals

- Downloading or running anything before the user presses Update now.
- A window that can sit behind the always-on-top shell and be missed (it must activate to the front).

## Constraints

- Same trust anchor and pinning as the checker; the window's Update now calls the existing
  `UpdateService.DownloadAndRunAsync` — the download path is unchanged.
- Guarded like the rest of the shell: a missing/428 `body`, or a notes string that doesn't parse,
  degrades to "no notes shown", never a crash.
- No Claude attribution in commits/PRs.

## Approach (one sensible way)

1. **Core, testable:** a pure `ReleaseNotes.ToLines(string? body)` that turns the release Markdown
   into a short list of display lines — strip a leading `#`/`##` heading marker, keep `- `/`* `
   bullets as "• …" lines, drop blank runs and trailing boilerplate (e.g. the "Download … below"
   line). Returns an empty list for null/empty.
2. **UpdateService:** also read `body` from the release JSON and expose the available update as a
   small record — `UpdateInfo(Version Version, IReadOnlyList<string> Notes)` via a property
   `Available` set when a newer version with a trusted asset is found. `DownloadAndRunAsync`
   unchanged.
3. **UpdateWindow (WPF):** a code-built topmost window in the shell's style (following
   `SettingsWindow`/`AlarmRingWindow`): title, "NotWin {version}", the notes lines, and the two
   buttons. Update now invokes a supplied confirm callback then closes; Later just closes.
4. **Wiring (App):** `NotificationService.UpdateClicked` now opens the UpdateWindow (built from
   `_update.Available`) instead of downloading directly; the window's Update now calls
   `_update.DownloadAndRunAsync()`.
5. **Settings:** when a manual check finds an update, the ABOUT card shows an "What's new…" pill
   that opens the same window.

### Approaches considered

- **Inline notes in Settings only / immediate download on click** — rejected: the user asked for
  a window that shows what's new before updating.
- **Auto-pop the window at startup** — rejected (non-goal): too intrusive; the notice already
  announces and the window opens on a click.
- **Full Markdown/HTML rendering** — rejected (YAGNI): the notes are short bullet lists; plain
  heading+bullet lines are enough and keep it dependency-free.

## What's left to the builder

- Exact visual treatment of the window (reuse `DashChrome`/`Shell.*` resources and the existing
  pill/button helpers; size and wrap the notes sensibly; scroll if long).
- Where the "What's new…" affordance sits in the ABOUT card relative to "Check now".
- Whether the window is a single instance (reopen/activate if already open) — follow
  `SettingsWindow`'s single-instance pattern.
