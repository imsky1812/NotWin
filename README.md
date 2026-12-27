<p align="center">
  <img alt="NotWin logo" src="docs/brand/png/notwin-128.png" width="96">
</p>

<p align="center">
  <a href="https://github.com/imsky1812/NotWin/releases/latest"><img alt="NotWin: a Nothing-style shell for Windows 11" src="docs/readme/banner.png" width="100%"></a>
</p>

<p align="center">
  <a href="https://github.com/imsky1812/NotWin/releases/latest"><img src="https://img.shields.io/github/v/release/imsky1812/NotWin?style=flat&color=d71921" alt="Latest release"></a>
  <a href="https://github.com/imsky1812/NotWin/releases"><img src="https://img.shields.io/github/downloads/imsky1812/NotWin/total?style=flat" alt="Downloads"></a>
  <a href="https://github.com/imsky1812/NotWin/commits/main"><img src="https://img.shields.io/github/last-commit/imsky1812/NotWin?style=flat" alt="Last commit"></a>
  <img src="https://img.shields.io/badge/Windows-11%20(64--bit)-black?style=flat" alt="Windows 11, 64-bit">
  <img src="https://img.shields.io/badge/.NET-10-black?style=flat" alt=".NET 10">
</p>

<p align="center"><b>Your Windows 11 desktop, the Nothing way.</b></p>

<p align="center">
  <a href="https://github.com/imsky1812/NotWin/releases/latest/download/NotWin-Setup.exe">Download</a> |
  <a href="https://github.com/imsky1812/NotWin/releases">Releases</a> |
  <a href="#add-your-google-calendar">Calendar guide</a> |
  <a href="#build-from-source">Build from source</a>
</p>

# NotWin: a Nothing-style shell for Windows 11

NotWin replaces the Windows taskbar and dresses up the desktop in the style of Nothing OS: dot-matrix numbers,
monochrome with one red accent, round tiles and soft frosted cards. You get a floating **dock**, a **launcher**,
**quick settings** with your notifications, a **notch** at the top of the screen that opens into a dashboard, and
**desktop widgets**, all in light or dark. Everything runs on your PC, and quitting NotWin always gives the
Windows taskbar back.

![The notch dashboard: weather, clipboard, notes and timer tiles](docs/readme/notch.png)

## See it move

Five short films, about 14 seconds each. Click one to play it full size, with sound.

[![Widgets film: a clock, the weather, the playing song and the sun, then a whole wall of widgets](docs/readme/intro/widgets.webp)](https://cdn.jsdelivr.net/gh/imsky1812/NotWin@7256834/docs/readme/intro/widgets.mp4)

**Widgets**: the time, the weather, the song and the sun, at a glance.

| | |
|---|---|
| [![Notch film: the pill is a clock, a player, a timer and a heads-up, then opens into the dashboard](docs/readme/intro/notch.webp)](https://cdn.jsdelivr.net/gh/imsky1812/NotWin@7256834/docs/readme/intro/notch.mp4) | [![Dock film: a floating dock with live window previews that hides and comes back](docs/readme/intro/dock.webp)](https://cdn.jsdelivr.net/gh/imsky1812/NotWin@7256834/docs/readme/intro/dock.mp4) |
| **Notch**: a clock, a player, a timer and a heads-up in one pill | **Dock**: live previews, gone when you look away |
| [![Search film: press Win and type to find an app, do a sum or switch on dark mode](docs/readme/intro/search.webp)](https://cdn.jsdelivr.net/gh/imsky1812/NotWin@7256834/docs/readme/intro/search.mp4) | [![Theme film: one switch turns the whole desktop from light to dark](docs/readme/intro/theme.webp)](https://cdn.jsdelivr.net/gh/imsky1812/NotWin@7256834/docs/readme/intro/theme.mp4) |
| **Search**: press **Win**, then just type | **Theme**: one switch, and everything follows |

## Quickstart

**[⬇ Download NotWin-Setup.exe](https://github.com/imsky1812/NotWin/releases/latest/download/NotWin-Setup.exe)**
(about 115 MB). It needs Windows 11, 64-bit, and nothing else: .NET is built in.

1. Double-click **NotWin-Setup.exe**. SmartScreen may say *"Windows protected your PC"*, because the file isn't
   signed by a known publisher. Click **More info**, then **Run anyway**.
2. Click **Yes** on the admin prompt. NotWin's setup card opens: click **Install**.
3. The card shows each step. About half a minute later the dock replaces your taskbar and the card says *"NotWin is
   installed"*. NotWin now starts with Windows.

Push the mouse to the bottom edge for the dock, tap **Win** for the launcher, rest the mouse on the notch for the
dashboard, and right-click any widget for **Edit widgets**. Settings is the small gear in the open notch, and in the
start button's right-click menu.

**Quit it?** Search for **NotWin** in Start and open it: NotWin comes back. Open it while it runs to update, restart or
uninstall it, or to open Settings.

**Updating:** NotWin offers new versions by itself, and downloads and installs them when you click **Update now**. Or
run a newer `NotWin-Setup.exe` the same way. Your widgets, notes and settings are kept.
**Uninstalling:** go to **Settings > Apps > Installed apps > NotWin > Uninstall**. Your taskbar comes back.

## In place of Windows' own

Each of these answers the keys you already use. **Settings > Instead of Windows** gives any of them back to Windows.
The same card has **Quiet clicks**, off until you want them: a small click when a switch moves or the timer starts or stops.

| | |
|---|---|
| **Files** (Win+E) | Tabs, search, undo, zip, the Recycle Bin and quick look |
| **Alt+Tab** | Live windows, with closing and searching |
| **Volume and brightness** | A dot scale that comes down from the notch |
| **Clipboard** (Win+V) | The last 50 copies, with pins and search; paste as text |
| **Screenshots** (Win+Shift+S) | Region, window, screen or freehand; draw, blur, copy the text |
| **Tasks** (Ctrl+Shift+Esc) | Apps with their network use, app history, hardware, startup and its impact, services and every process |
| **Photos** | Photos and videos, with crop, light, drawing, captions, video trimming and a small window on top |
| **Notepad** | Tabs that come back, find and replace, encodings, printing |
| **Calculator** | Standard, scientific, programmer, graphs, units, currency and dates; sums work in the launcher too |
| **Window layouts** | Drag a window to the notch and drop it on a layout |

To open photos, videos or text files with NotWin from everywhere, use **Photos by default** and **Notepad by default**
in the same Settings card: Windows only lets you choose that yourself. Windows has its own bar of layouts at the top
of the screen; **Windows' own layouts bar** opens the page where you can turn it off.

## Colours and layouts

**Settings > Theme** has eight accent colours. **Settings > Layouts** keeps the places and sizes of your widgets and
notch tiles, with the colour, under a name, and saves them to a small `.notwin` file you can give to others. Your
photos, apps, links and files are never in it.

## Widgets

Every widget follows the theme. Toggles take the accent colour when they're on. Round widgets sit in circles, the rest in
rounded cards that snap to a dot grid.

| | |
|---|---|
| ![Dark: analogue clock, sun compass, Wi-Fi and Bluetooth toggles, world clock, stopwatch, system meters, dark mode toggle and stacked clock](docs/readme/widgets-dark.png) | ![The same widgets in the light theme](docs/readme/widgets-light.png) |
| **Dark**, on the Lucent wallpaper | **Light**, the same widgets |

The full list:

| Widget | What it shows |
|---|---|
| **Clock** · **Analogue clock** · **Stacked clock** | The time in dots, with hands (light or dark face), or hours over minutes |
| **World clock** | Another time zone, with its offset from yours |
| **Toggles** | Wi-Fi, Bluetooth, Dark mode, Keep awake, Mic access, Camera access: one tap each |
| **Stopwatch** · **Timer** · **Alarm** | A dot ring that fills; a dot grid that goes out (the same timer as the notch); alarms with snooze |
| **Weather** · **Sun compass** | Now and the next days; sunrise, sunset and where the sun is |
| **Calendar** · **Up next** | Your month with event dots, and your coming meetings and trips (Google Calendar, read-only) |
| **Screen time** · **System meters** | How long the PC was in use today and this week; CPU, memory and network as dot bars |
| **Media** · **Battery** | The playing song with seekable dots; the laptop and Bluetooth devices |
| **Photo frame** · **App folder** · **Notes** | A slideshow (square or circle); a peek at a folder's apps; the notch's note |
| **Snake** · **Tic-tac-toe** | Snake speeds up as it grows and keeps your best score; tic-tac-toe against Nothing |

## What's in it

| Part | What it does |
|---|---|
| **Dock** | Start and search, pinned and running apps, tray (Wi-Fi, volume, battery, clock). Hides until the mouse touches the bottom edge, or stays up. Rest on an app for live window previews. |
| **Start** | Tap **Win**. The time, the day and the weather in dots, the next alarm, pinned apps (drag to rearrange), recent files, **All apps**, power. Type to search. |
| **Search** | The dock's search button. Apps, settings and files on this PC (nothing is looked up on the web), with a tile for each action: switch to it, open, run as administrator, file location, pin, close, uninstall. Finishes what you type (**Right** takes it), does sums, opens an address or path typed in full, and knows *lock*, *sleep*, *restart*, *shut down*, *dark mode*, *screenshot*, *clipboard* and *quick settings*. **Ctrl+1** to **Ctrl+4** list everything, apps, settings or files. |
| **Quick settings** | **Win+A** or **Win+N**. Wi-Fi, Bluetooth, volume and output device, brightness, and notifications grouped by app. |
| **Notch** | A black pill at the top: the time in a serif font, battery, the playing song, new notifications, a running timer, charging. |
| **Notch dashboard** | Rest the mouse on the notch. Two pages of tiles: Timer, Media, Clipboard, Notes, Shelf, Keep awake, Weather, and tools (Grab text, Color, Snip, Phone, Draw, Settings). **Edit** resizes, removes and adds tiles. |
| **Desktop widgets** | Under your windows, still there after Win+D. Drag, resize and add them in edit mode. |
| **Theme** | **Settings › Theme** or the Dark mode toggle switch Windows' own light / dark mode, and the dock, notch, popups, Settings and every widget follow it. |
| **Lucent wallpaper** | Blurred light and dark wallpapers that take their colours from your photo frame and change with its slideshow. |
| **Sync** | Point Settings › Sync at a folder (OneDrive, say) to share settings, pins, widget layout, notes and alarms between PCs. |

## How it works

### The dock sits above every window

To float above other windows, elevated ones included, the dock needs Windows' `uiAccess`. Windows only grants
that to a signed program in Program Files. So setup makes a certificate just for your PC and signs NotWin with it.
The certificate's private key only ever lives in setup's memory, so once setup closes nothing else can be signed
with it. Setup then installs into `C:\Program Files\NotWin` and starts NotWin as you, not as admin.

### The taskbar always comes back

A small watchdog runs next to NotWin. If NotWin quits, crashes or is killed, the watchdog restores the taskbar and
its auto-hide setting. A Release build won't hide the taskbar at all unless the watchdog is running.

### Light, dark and Lucent

One theme switch drives everything: the dock, notch, notch tiles, quick settings, launcher, previews, popups,
Settings and every widget. The Lucent wallpaper is drawn on your PC from the colours of your photo frame's current
photo, so the desktop shifts with the slideshow, and every wallpaper change cross-fades.

### Quick, never slow

Popups arrive with a short fade-and-scale (170 ms) and leave faster (110 ms). Notch tiles fade in one after another
and lift slightly under the mouse. The notch reuses its tiles instead of rebuilding them each time it opens. Turn
off animation effects in Windows (Settings › Accessibility › Visual effects) and everything is instant.

### Private by design

No account, no analytics. NotWin goes online only for the weather (your city, to Open-Meteo), its update check
(GitHub), the icons of sites you bookmark (the site's name, to DuckDuckGo or Google) and, if you connect it, Google
Calendar (read-only, through a sign-in you own). [PRIVACY.md](PRIVACY.md) has the full list. NotWin's log never records note or clipboard text, song titles,
notification text, network or device names, or window titles.

## Keys and gestures

| Do this | To |
|---|---|
| Mouse to the bottom edge | Show the dock |
| **Win** | Open the launcher (type to search, arrows, **Tab** for the next action, **Enter**, **Esc**) |
| **Win+A** · **Win+N** · click the tray | Open quick settings and notifications |
| Rest on the notch | Open the dashboard. The mouse wheel or the dots switch pages, **Esc** closes it |
| Gear in the open notch | Open Settings |
| Open **NotWin** from Start | Start it again; while it runs: update, restart, settings, uninstall |
| Rest on a dock app | See live previews of its windows. Red ✕ closes one |
| Right-click a widget | Change its size or what it shows, remove it, undo; **Edit widgets**: drag, **Tidy up**, **Undo**, **＋ Add** for more |
| Right-click the start button | **Settings…**, keep the dock visible, start with Windows, quit |

## Add your Google Calendar

NotWin reads your calendar (read-only) through a Google sign-in that **you** own, so no one else's app ever sees
your events. You set it up once, in about five minutes. The
[guide on the website](https://imsky1812.github.io/NotWin/calendar.html) shows every step with pictures.

<details>
<summary><b>Step by step</b></summary>

1. In NotWin, open **Settings > Google Calendar** and leave it open. Then open Google's
   [Personal mode page](https://console.cloud.google.com/auth/overview/personal) with the Google account whose calendar
   you want. Choose **Desktop app**, agree to the terms and click **Continue**. Google makes a project for you, called
   `personal-mode-app`.
2. Copy the **Client ID** and **Client secret** into the two boxes in NotWin's Settings. Do it before you close Google's
   window: the secret is shown only once.
3. Open the [Google Calendar API](https://console.cloud.google.com/apis/library/calendar-json.googleapis.com), check that
   the project at the top is `personal-mode-app`, and click **Enable**.
4. In NotWin's Settings, click **Connect**. Your browser opens. Pick the same Google account and allow read-only calendar
   access. When the page says you can close the tab, Settings shows **CONNECTED**.
5. Add the **Calendar** widget (edit widgets > **＋ Add > Calendar**) for dots under days with events, or **Up next**
   for your coming meetings and trips. The calendars switched on in Google Calendar are the ones shown.

Keep the client secret to yourself: paste it only into NotWin's Settings. It is stored encrypted for your Windows
account, never in a shared or synced file. **Disconnect** in the same place signs NotWin out.

| What you see | What to do |
|---|---|
| **ENABLE THE GOOGLE CALENDAR API** in Settings | Do step 3 (NotWin 1.5.16 and older call it step 2), wait a minute, then click **Refresh**. |
| *client_user_mismatch* | You picked another Google account. Click **Connect** again and pick the one from step 1. |
| You closed Google's window before copying the secret | Open [your clients](https://console.cloud.google.com/auth/clients), pick the one you made, click **Add secret** and copy the new one. |
| **OFFLINE** in Settings | No internet. The last events stay visible, and NotWin refreshes on its own every 15 minutes. |

Connected already, or Google doesn't offer you Personal mode? The
[guide on the website](https://imsky1812.github.io/NotWin/calendar.html#older) has the older way, which keeps working.

</details>

## Build from source

You need the .NET 10 SDK and PowerShell 7 (`pwsh`). Building never runs as admin; only the copy into Program Files
does.

```powershell
dotnet build NotWin.sln
dotnet test NotWin.sln
```

```powershell
# install your build: first from a normal PowerShell 7 (NOT as administrator)
.\build\build.ps1
```

```powershell
# then from an elevated PowerShell 7 (Run as administrator)
.\build\install.ps1
```

```powershell
# or make the one-file installer, out\NotWin-Setup.exe (normal PowerShell 7)
.\build\make-setup.ps1
```

`build.ps1` makes a non-exportable code-signing certificate (`CN=NotWin Dev`) the first time, publishes NotWin, the
watchdog and the drag helper into `out\app`, and signs them. `install.ps1` trusts that certificate, refuses to go on
unless every file is validly signed by it, copies the files to `C:\Program Files\NotWin`, registers a small package
(Windows needs it before an app can read notifications) and starts NotWin as you. `uninstall.ps1` (elevated) undoes
it and gives the taskbar back.

`dotnet run --project src\NotWin` runs a Debug build without `uiAccess`. Quit the installed copy first: only one
copy runs at a time.

## Architecture

```
  NotWin.exe (WPF, runs as you, uiAccess)
     │
     ├── Dock ─────────── appbar at the bottom · tray · window previews
     ├── Launcher ─────── app / settings / file search
     ├── Quick settings ─ radios · audio · brightness · notifications (needs the package identity)
     ├── Notch ────────── pill states · dashboard tiles
     ├── Desktop widgets ─ cards on the desktop, under your windows
     └── Theme ────────── light / dark · Lucent wallpaper from the photo frame · motion
     │
  NotWin.Watchdog.exe ─── restores the taskbar if the shell is gone
  NotWin.DragHelper.exe ─ drags shelf files out to other apps
  NotWin.Files.exe ────── the file explorer (Win+E), at normal rights
  NotWin.Calculator, .Notepad, .Tasks, .Photos ─ programs of their own, at normal rights
```

```
src/NotWin/           the WPF app: Dock, Launcher, Panel, Notch, Widgets, Settings, Theme
src/NotWin.Core/      pure logic (layouts, rules, sun maths, meters, sync, settings); unit-tested
src/NotWin.Native/    Win32 interop (CsWin32): taskbar, appbar, hooks, icons, wallpaper
src/NotWin.Watchdog/  restores the taskbar if the shell dies
src/NotWin.DragHelper/ drag-out for the shelf
src/NotWin.Files/     the file explorer; Windows does the copying, moving and deleting
src/NotWin.Apps/      Calculator, Notepad, Tasks and Photos; the four small projects beside it only start them
src/NotWin.Setup/     the one-file installer: signs NotWin on each PC, installs, uninstalls
src/NotWin.SetupCard/ the window setup shows
tests/                NotWin.Core.Tests and NotWin.Tests (xUnit), about 1,700 tests
build/                build.ps1 · install.ps1 · uninstall.ps1 · make-setup.ps1
wallpapers/           the Lucent light and dark wallpapers
docs/superpowers/     specs and plans for each part
```

## Your data: `%AppData%\NotWin`

| File | What it is |
|---|---|
| `settings.json` | Pins, notch dashboard layout, widget layout, weather city, timer length |
| `notes.txt` · `alarms.json` | The note shared by the notch and the Notes widget; your alarms |
| `clipboard.json` · `clips\` | The last 50 copies, up to 20 of them images (copies password managers mark private are skipped) |
| `frames\` | Copies of your photo frame photos |
| `shelf.json` | The files on the shelf (paths, not copies) |
| `screentime.json` | Minutes the PC was in use per day, for the Screen time widget |
| `weather.json` · `calendar.dat` | The last weather report; your calendar events, encrypted for your Windows account |
| `notepad.json` · `notepad-tabs.json` | Notepad's settings, and the text of tabs you have not saved |
| `photos.json` | Your favourite photos and where you left long videos (paths, not copies) |
| `calculator.json` · `tasks.json` · `windows.json` | Calculator history, Tasks' settings and window sizes |
| `appuse.json` | Processor time per program over the last 30 days, for Tasks' history |
| `files.json` · `rates.json` | Files' settings and folder views; the last exchange rates |
| `launcher-usage.json` | What you open from the launcher, for **Most used** |
| `log.txt` | Startup and shell events, never personal content |

Uninstalling leaves this folder in place. Delete it too if you want nothing left. If the taskbar is ever left
hidden, run:

```powershell
& 'C:\Program Files\NotWin\NotWin.Watchdog.exe' --restore-now --state "$env:APPDATA\NotWin"
```

## FAQ

**Does it change my Windows settings?** Only when you ask it to, with a toggle or the theme switch. NotWin never
changes your notification, Wi-Fi, volume or power settings on its own. It hides the taskbar while it runs and gives
it back when it quits.

**Why does SmartScreen warn me?** The installer isn't signed by a known publisher. Setup signs NotWin with a
certificate made only for your PC; see [The dock sits above every window](#the-dock-sits-above-every-window).

**Smart App Control blocks the installer. What can I do?** Smart App Control is stricter than SmartScreen: it has no
**Run anyway** button and no exception for a single app. Until NotWin's releases are signed (see the
[code signing policy](#code-signing-policy)), NotWin can't be installed on a PC where it is on.

**Does it work on Windows 10?** No, only Windows 11, 64-bit.

**Can I keep my settings on two PCs?** Yes: **Settings › Sync** with a shared folder such as OneDrive. The Google
sign-in, photo-frame photos and start-with-Windows stay on each PC.

**How do I go back to the normal taskbar?** Right-click the start button and choose **Quit NotWin**, or uninstall
it. The taskbar always comes back.

## Code signing policy

NotWin is preparing to apply for free code signing from [SignPath Foundation](https://signpath.org). Until then its
releases are not signed by a known publisher. The [code signing policy](CODE_SIGNING_POLICY.md) says what will be signed,
who approves it and how it is built.

## Status and license

NotWin is a personal project, built with care for one desktop and shared as-is, under the [MIT License](LICENSE). The
bundled fonts (DM Serif Display, DotGothic16, Geist, Geist Mono, Instrument Serif, Space Grotesk, Space Mono) are under
the SIL Open Font License, and their licence files ship next to the app. See
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for everything else in the installer.

NotWin is an independent project, not affiliated with or endorsed by Nothing Technology Limited.
