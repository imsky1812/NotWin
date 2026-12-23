# NotWin Files: design and build plan

Approved by the user on 2026-12-23 ("Build all of it") from the second set of mockups.

**Intent.** A file explorer that looks like the rest of NotWin and does real work. It replaces the v1 non-goal "replacing File Explorer".

**Goals.** Tabs, history, crumbs and a typed path; list, gallery and preview; search; new, open, open with, cut, copy, paste, rename, recycle, undo, share, ZIP, properties; drag and drop both ways; drives, network and the Recycle Bin; copying with pause and cancel; Win+E.

**Non-goals.** Open / Save boxes in other apps, desktop icons, removing Windows' Explorer, copying engines of our own.

**Anti-goals.** Losing or overwriting a file without asking. Taking the shell down. Logging a file name or path.

## Approaches

1. **Our window, Windows' file engine (picked).** We draw everything; `IFileOperation` moves bytes, asks for admin rights and recycles.
2. Our frame around Explorer's own list view: quicker, but the list would still look like Windows.
3. Everything ourselves: own copy and delete code can lose data.

## Decisions

- `NotWin.Files.exe` is a separate, normal-level process. Other apps' menu extensions load into it, and drag and drop works. It uses NotWin.dll for fonts, theme and dot matrix. One process holds all its windows; a second start hands its folder over by pipe.
- An ordinary window with Windows' own corners, not a see-through one: snapping, shadow, video and smooth scrolling need it. Dock and menus are solid, not blurred.
- `FileLayout` (Core) decides where everything sits; the window only draws what is in view, so big folders stay quick.
- **Conflicts are asked before anything starts**: Replace / Keep both / Skip. Windows' own questions stay on as a safety net for anything that turns up later, unless the user chose Replace.
- **Undo** covers create, rename, copy, move and recycle. An operation that replaced files is not undoable and offers no undo.
- Files that live only in the cloud are never opened for thumbnails or sizes, so looking at a folder downloads nothing.
- Win+E opens it (Settings > Shell > "Win+E opens NotWin Files", on). Off, or if the exe is missing: Windows' Explorer.

## Review focus

- A file appears at the target between the question and the copy: Windows asks.
- Copying a folder into itself: refused.
- Merging folders: the question counts the files inside that would be replaced.
- A folder that disappears, or is not readable, while open: a message in the page, never a crash.
- 10,000 files: opens and scrolls without freezing.

## Build order

Core logic with tests, file operations tested in temp folders only, window and views, dock / menu / Quick look / copying, Win+E and Settings and setup, picture tests against the mockups.
