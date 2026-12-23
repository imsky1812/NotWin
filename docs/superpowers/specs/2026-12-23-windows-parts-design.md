# Eight more parts of Windows, in NotWin's look (approved 2026-12-23)

The user approved nine mockups ("build all of them", every button and reading must really work).

## Where each one lives
- **In the shell** (needs its keyboard hook and must be above everything): volume and brightness card in the notch,
  window switcher (Alt+Tab), clipboard panel (Win+V), screenshots (Win+Shift+S).
- **Programs of their own**, at normal rights, so a crash never takes the taskbar along: `NotWin.Photos` (photos and
  video), `NotWin.Tasks`, `NotWin.Notepad`, `NotWin.Calculator`. One library, `NotWin.Apps`; `NotWin.AppHost` is built
  once per program so that each has its own exe, icon and place in Windows' default-app list.

## Rules
- Each replaced shortcut has its own switch in Settings; off, or if anything fails, Windows' own one works as before.
- What a password manager marks private is never kept by the clipboard. Names, texts and paths are never logged.
- Readings that a PC does not give (temperature, headphone battery) are left out, never made up.
- Nothing is saved over a file without the user saying so; deleting goes to the Recycle Bin.
- NotWin cannot make itself the default app: Windows leaves that to the user. Setup only offers the programs.
- Windows shows its own brightness pop-up for laptop keys that never reach the keyboard hook; ours comes as well.
