# Update Window with "What's New" Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Clicking the update row opens an "Update available" window that lists the new version's release notes, and only downloads/runs the installer when the user presses Update now.

**Architecture:** A pure, tested release-notes parser in `NotWin.Core/Update`; `UpdateService` additionally parses the release `body` and exposes the available update (version + notes); a code-built `UpdateWindow` in the shell style shows it; the panel-row click opens the window instead of downloading, and the window's Update now calls the unchanged `DownloadAndRunAsync`.

**Tech Stack:** C#/.NET 10, WPF, xUnit. `System.Text.Json` (already used), WPF `Window` built in code like `SettingsWindow`.

**Spec:** `docs/superpowers/specs/2026-12-04-update-window-whats-new-design.md`

## Global Constraints

- No extra network call: the release notes come from the `body` field of the `releases/latest` response `UpdateService` already fetches.
- The download path is unchanged: Update now calls the existing `UpdateService.DownloadAndRunAsync` (same github.com-pinned trusted asset URL).
- Guarded like the rest of the shell: a null/garbage `body` degrades to "no notes shown", never a crash.
- `Later` closes the window but keeps the panel update row (reopenable); notify-once behavior is unchanged.
- No Claude attribution in commits/PRs.

## Review Focus

- Release `body` that is null/empty → notes list is empty, window shows a fallback line, no crash → Task 1 test.
- `body` with `##` headings, `-`/`*` bullets, and a trailing "Download … below" boilerplate line → headings kept as plain text, bullets become "• …", boilerplate dropped → Task 1 test.
- Newer release with a trusted asset → `Available` exposes the version and parsed notes → Task 2 test.
- No update / newer-but-no-asset → `Available` is null (nothing to open a window for) → Task 2 test.
- Update now downloads exactly once and Later never downloads → Task 3 (confirm callback wiring; build + manual).

---

### Task 1: Release-notes parser

**Files:**
- Create: `src/NotWin.Core/Update/ReleaseNotes.cs`
- Test: `tests/NotWin.Core.Tests/Update/ReleaseNotesTests.cs`

**Interfaces:**
- Produces: `static IReadOnlyList<string> ReleaseNotes.ToLines(string? body)` — turns GitHub release Markdown into display lines: trims; drops blank lines and collapses blank runs; strips leading `#`+ heading markers (keeping the heading text); turns `- `/`* ` bullets into `"• " + text`; drops a trailing line that starts with "Download " (the installer boilerplate). Returns an empty list for null/whitespace.

- [ ] **Step 1: Write the failing tests** in `ReleaseNotesTests.cs`:

```csharp
[Fact] public void Null_or_empty_gives_no_lines() {
    Assert.Empty(ReleaseNotes.ToLines(null));
    Assert.Empty(ReleaseNotes.ToLines("   "));
}
[Fact] public void Headings_kept_as_text_bullets_marked_boilerplate_dropped() {
    var body = "## What's new\n\n- Added the update checker\n* Fixed a crash\n\nDownload **NotWin-Setup.exe** below and run it.";
    var lines = ReleaseNotes.ToLines(body);
    Assert.Equal("What's new", lines[0]);
    Assert.Equal("• Added the update checker", lines[1]);
    Assert.Equal("• Fixed a crash", lines[2]);
    Assert.DoesNotContain(lines, l => l.StartsWith("Download", StringComparison.Ordinal));
}
[Fact] public void Plain_text_without_bullets_is_kept_as_lines() {
    var lines = ReleaseNotes.ToLines("Just a quick fix release.");
    Assert.Equal(["Just a quick fix release."], lines);
}
```

- [ ] **Step 2: Run the tests, verify they fail** — Run: `dotnet test tests/NotWin.Core.Tests -c Release`. Expected: FAIL (ReleaseNotes missing).
- [ ] **Step 3: Implement `ReleaseNotes.ToLines`** in `src/NotWin.Core/Update/ReleaseNotes.cs` to the contract above.
- [ ] **Step 4: Run the tests, verify they pass** — Run: `dotnet test tests/NotWin.Core.Tests -c Release`. Expected: PASS (all, including existing 785).
- [ ] **Step 5: Commit** — `feat(update): release-notes to display lines`.

---

### Task 2: UpdateService exposes the available update (version + notes)

**Files:**
- Modify: `src/NotWin/Update/UpdateService.cs`
- Test: `tests/NotWin.Tests/Update/UpdateServiceTests.cs`

**Interfaces:**
- Consumes: `ReleaseNotes.ToLines` (Task 1); existing `UpdateCheck`/`CheckResult`.
- Produces on `UpdateService`:
  - `public sealed record UpdateInfo(Version Version, IReadOnlyList<string> Notes);`
  - `public UpdateInfo? Available { get; }` — set during `CheckAsync` when the release is newer AND a trusted asset exists (alongside `_assetUrl`), built from `decision.Latest` and `ReleaseNotes.ToLines(body)`; stays null otherwise. `body` is read from the release JSON (`root.TryGetProperty("body", ...)`).
  - `DownloadAndRunAsync` unchanged.

- [ ] **Step 1: Write the failing tests** in `UpdateServiceTests.cs` (the `Json` fixture gains a `body`):

```csharp
const string JsonWithNotes =
    """{"tag_name":"v1.5.5","body":"## What's new\n\n- Update window\n","assets":[{"name":"NotWin-Setup.exe","browser_download_url":"https://github.com/imsky1812/NotWin/releases/download/v1.5.5/NotWin-Setup.exe"}]}""";

[Fact] public async Task Available_carries_version_and_notes_when_updatable() {
    var svc = Make(JsonWithNotes, new Version(1,5,4,0), last: null, notify: _ => {}, save: _ => {});
    await svc.CheckAsync(manual: true);
    Assert.NotNull(svc.Available);
    Assert.Equal(new Version(1,5,5), svc.Available!.Version);
    Assert.Contains("• Update window", svc.Available.Notes);
}
[Fact] public async Task Available_is_null_when_up_to_date() {
    var svc = Make(JsonWithNotes, new Version(1,5,5,0), last: null, notify: _ => {}, save: _ => {});
    await svc.CheckAsync(manual: true);
    Assert.Null(svc.Available);
}
```

- [ ] **Step 2: Run the tests, verify they fail** — Run: `dotnet test tests/NotWin.Tests -c Release`. Expected: FAIL (`Available`/`UpdateInfo` missing).
- [ ] **Step 3: Implement** `UpdateInfo`, the `Available` property, and `body` parsing in `UpdateService.cs`; set `Available` where `_assetUrl` is set (newer + trusted asset), clear it to null on the up-to-date / no-asset paths.
- [ ] **Step 4: Run the tests, verify they pass** — Run: `dotnet test tests/NotWin.Tests -c Release`. Expected: PASS.
- [ ] **Step 5: Commit** — `feat(update): expose available update version + notes`.

---

### Task 3: UpdateWindow + panel/Settings wiring

**Files:**
- Create: `src/NotWin/Update/UpdateWindow.cs`
- Modify: `src/NotWin/App.xaml.cs` (the `UpdateClicked` wiring; the `UpdateOptions` passed to `ShowSettings`)
- Modify: `src/NotWin/Settings/SettingsWindow.cs` (ABOUT card: a "What's new…" affordance)

**Interfaces:**
- Consumes: `UpdateService.Available` / `UpdateInfo` / `DownloadAndRunAsync` (Task 2).
- Produces:
  - `UpdateWindow : Window` with `public static void ShowOrActivate(UpdateService.UpdateInfo info, Action onUpdateNow)` — single-instance, topmost, activated to the front (follow `SettingsWindow`'s pattern); shows "NotWin {info.Version}", the `info.Notes` lines (or a "No release notes." fallback when empty), and **Update now** (invokes `onUpdateNow`, closes) + **Later** (closes).
  - `SettingsWindow.UpdateOptions` gains `Action ShowWhatsNew` (last positional field): `(Func<string> CurrentVersion, Func<Task<string>> CheckNow, Action ShowWhatsNew)`.

- [ ] **Step 1: Create `UpdateWindow`** in the shell style (reuse `DashChrome`/`Shell.*` resources and the window chrome pattern from `SettingsWindow`): title row, version, a vertical list of the notes lines (wrap; scroll if long), and the two buttons wired as above.
- [ ] **Step 2: Rewire the panel click** in `App.xaml.cs`: `notifications.UpdateClicked += () => { if (update.Available is { } info) Update.UpdateWindow.ShowOrActivate(info, () => _ = update.DownloadAndRunAsync()); };` (replaces the direct `DownloadAndRunAsync` call).
- [ ] **Step 3: Extend `UpdateOptions`** and the ABOUT card: add `ShowWhatsNew` to the record; in `ShowSettings` wire it to `() => { if (_update?.Available is { } info) Settings-side open the same window }` (open `UpdateWindow.ShowOrActivate(info, () => _ = _update.DownloadAndRunAsync())`); in the ABOUT card, after a manual check returns an available update, show a "What's new…" pill that calls `ShowWhatsNew`.
- [ ] **Step 4: Build and verify** — Run: `pwsh -NoProfile -ExecutionPolicy Bypass -File build/build.ps1`. Expected: builds and signs, exit 0 (the Native-AOT-watchdog warning is expected and benign).
- [ ] **Step 5: Run both suites** — Run: `dotnet test tests/NotWin.Core.Tests -c Release` and `dotnet test tests/NotWin.Tests -c Release`. Expected: PASS.
- [ ] **Step 6: Commit** — `feat(update): what's-new window on click; Settings affordance`.

---

## Notes for the executor

- `UpdateWindow` is UI; it has no unit test — it is covered by the signed build plus the Task 2 data tests. Keep its logic thin (display + two callbacks); any non-trivial decision belongs in Task 1/2 where it is tested.
- Do not bump the version or ship here — releasing is a separate step the user drives.
