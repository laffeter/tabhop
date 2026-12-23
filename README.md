# Everytab (working name)

One shortcut to search and jump to every open window, Chrome tab (in every profile) and
File Explorer tab on Windows.

**Status: early prototype.**

## Use

Press **Alt+Q**. Chrome profiles, File Explorer and your apps each get a card with their tabs or windows.
Pick one with the mouse or arrow keys, or type to filter.

| Key | Action |
| --- | --- |
| Enter | Go to the selected tab or window |
| Arrow keys | Move |
| Tab / Shift+Tab | Next / previous card |
| Ctrl+W | Close the selected Chrome tab or window |
| Esc | Dismiss |

## Install

1. Run `./build.sh` (needs the .NET 10 SDK and Node 20+), then copy `dist/Everytab` to a permanent folder on Windows.
2. Start `Everytab.exe`. Nothing else to install: it uses the .NET Framework that comes with Windows 10 and 11.
3. For Chrome tabs, right-click the tray icon, choose **Set up Chrome...** and follow the steps once per profile.

Without step 3, Chrome windows are still listed, just not their individual tabs.

## Privacy

Everything stays on your computer: no network requests, no telemetry. The extension sees tab titles and
addresses, never page contents, and does not run in incognito.

## What it changes on Windows

- `%LOCALAPPDATA%\Everytab`: settings, a log (never tab titles or addresses) and the copy of the program that Chrome runs
- "Set up Chrome" adds `HKCU\Software\Google\Chrome\NativeMessagingHosts\com.everytab.host`
- "Start with Windows" adds an `Everytab` value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`

Delete those and the app folder to uninstall.

## Known limits

- Windows on other virtual desktops are not listed.
- If two Chrome windows show the same page title, Chrome itself is asked to focus the right one.
- File Explorer tabs cannot be closed from the pop-up yet.

## How it works

Each source feeds one list. Windows come first, so an app whose tabs cannot be read still shows its windows.

- `src/Core`: merging, search and message format; no Windows dependencies, covered by `tests/`
- `src/App`: the Windows app. Chrome also starts this exe, once per profile, to pass messages to the running app
- `extension`: the Chrome extension
