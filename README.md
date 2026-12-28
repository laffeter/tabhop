<img src="assets/logo/logo.svg" width="96" alt="">

# Everytab (working name)

One shortcut to search and jump to every open window, Chrome tab (in every profile) and
File Explorer tab on Windows.

**Status: early prototype.**

## Use

Press **Alt+Q**. Chrome profiles, File Explorer and your apps each get a card with their tabs or windows.
Chrome tabs are listed by last use; tabs you have not used since Everytab started watching come after, in tab bar order.
Pick one with the mouse or arrow keys, or type to filter.

| Key | Action |
| --- | --- |
| Enter | Go to the selected tab or window |
| Arrow keys | Move |
| Tab / Shift+Tab | Next / previous card |
| Ctrl+W | Close the selected window |
| Esc | Dismiss |

## Install

1. Run `./build.sh` (needs the .NET 10 SDK), then copy `dist/Everytab` to a permanent folder on Windows.
2. Start `Everytab.exe`. Nothing else to install: it uses the .NET Framework that comes with Windows 10 and 11.

There is nothing to set up in Chrome.

## Privacy

Everything stays on your computer: no network requests, no telemetry. Tab titles are kept in memory only.
Web pages themselves are never read. Profile names come from Chrome's local settings file.

**Remember sites of visited tabs** (in the tray menu, on by default) lets "github" find a tab whose title does not
mention GitHub. While you are on a Chrome tab, Everytab reads the site from the address bar and saves the site only, not
the full address. The time of the last visit is saved with it. The tab's title is saved as a hash: it cannot be read back, although someone with the file could check
a guess. Sites not seen for 30 days are removed. Incognito and guest windows are never remembered. Turning the option off
deletes the file.

## What it changes on Windows

- `%LOCALAPPDATA%\Everytab`: settings, remembered sites (see above) and a log (never titles or addresses)
- "Start with Windows" adds an `Everytab` value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`

Delete those and the app folder to uninstall.

## Known limits

- Windows on other virtual desktops are not listed.
- A Chrome window that was already minimized when Everytab started shows only its current tab until you open it once.
- Chrome tab groups are not shown as groups yet.
- Search by site only finds tabs you have visited while Everytab was running, and whose title has not changed since.
- Single tabs cannot be closed from the pop-up yet.

## How it works

Each source feeds one list. Windows come first, so an app whose tabs cannot be read still shows its windows.

- **Windows** come from the same list the taskbar uses.
- **Chrome tabs** are read from each window's tab bar with UI Automation, the Windows feature screen readers use.
  Minimized windows have no tab bar, so Everytab remembers their tabs from when they were last open.
- **File Explorer tabs** come from the Windows Shell.

The code is in two parts: `src/Core` (merging, search, layout; no Windows dependencies, covered by `tests/`) and
`src/App` (the Windows app).
