<div align="center">

<img src="assets/logo/logo.svg" width="104" alt="Tabhop logo: a window with coloured tabs">

# Tabhop

**See every open Chrome tab, File Explorer tab and window on Windows in one pop-up, and jump to it.**

[Install](#install) · [Use](#use) · [Privacy](#privacy) · [Questions](#questions)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/preview-dark.png">
  <img src="assets/preview-light.png" width="860" alt="The Tabhop pop-up: one card per Chrome profile, one for File Explorer and one for other apps, each listing its open tabs or windows">
</picture>

<sub>Drawn preview with made-up tabs</sub>

</div>

## Why I made this

I keep a lot open: dozens of tabs, more than one Chrome profile, a few File Explorer windows. Chrome's own tab search
only sees one profile at a time, and Alt+Tab only sees windows. I wanted one place that shows everything.

So this is a personal project that I use myself. I'm sharing it in case it's useful to you too, and that's all there is
to it: nothing to buy, no account, no plans to make it a product. It's early, so expect a rough edge here and there.

## What it does

- **Every Chrome profile at once.** Each one gets its own card, under the name you gave it.
- **Last used first.** The tabs you were just on are at the top.
- **Finds tabs by site.** Typing `github` also finds a tab whose title never mentions GitHub, once you have visited it.
- **File Explorer tabs and all other windows** are in the same list.
- **Nothing to add to Chrome.** No extension, no account.
- **Small.** One app of about 200 KB that runs on what Windows 10 and 11 already have.

## Install

1. Download the zip from [Releases](../../releases) and unpack it to a folder you'll keep, such as
   `%LOCALAPPDATA%\Programs\Tabhop`.
2. Start `Tabhop.exe`. It sits in the tray, next to the clock.
3. Press **Alt+Q**.

Windows may warn you about an unknown publisher, because the app isn't signed. If you'd rather not trust a download,
[build it yourself](#build-it-yourself).

To start it with Windows, right-click the tray icon. The shortcut can be changed under Settings in the same menu.

## Use

Type to filter, or pick with the mouse or the keyboard:

| Key | Action |
| --- | --- |
| <kbd>Alt</kbd>+<kbd>Q</kbd> | Open or close Tabhop |
| <kbd>Enter</kbd> | Go to the selected tab or window |
| Arrow keys | Move |
| <kbd>Tab</kbd> / <kbd>Shift</kbd>+<kbd>Tab</kbd> | Next / previous card |
| <kbd>Ctrl</kbd>+<kbd>W</kbd> | Close the selected window |
| <kbd>Esc</kbd> | Dismiss |

## Privacy

Everything stays on your computer. Tabhop makes no network requests and has no telemetry, and it never reads web pages.

- **Kept in memory only:** the titles of your open tabs and windows.
- **Saved on disk:** the sites of Chrome tabs you visit, such as `github.com`, and when you last used them. Never the
  full address. Titles are saved as hashes, which can't be read back, although someone with the file could test a guess.
  Entries you haven't seen for 30 days are removed.
- **Never saved:** anything from incognito or guest windows.
- **Read from Chrome's local settings file:** your profile names and the first name on each profile's account, to label
  the cards and to tell normal windows from incognito ones.

Untick **Remember sites of visited tabs** in the tray menu to turn the saving off and delete the file.

## Questions

**How do I search open tabs across several Chrome profiles?**
Press Alt+Q and type. Tabhop lists the tabs of every profile that has a window open.

**Does it need a Chrome extension?**
No. It reads the tab bar through UI Automation, the Windows feature that screen readers use.

**Does it work with Edge, Firefox or Windows Terminal?**
Their windows are listed and you can jump to them, but not to the single tabs inside.

**Why are some tabs not sorted by last use?**
Chrome doesn't share when a tab was last used, so Tabhop learns it as you go. Tabs you haven't visited since you started
using it come last, in the order of the tab bar.

**What doesn't work yet?**
Chrome tab groups aren't shown as groups, windows on other virtual desktops aren't listed, and single tabs can't be
closed from the pop-up. A Chrome window that was already minimized when Tabhop started shows only its current tab until
you open it once.

**How do I remove it?**
Untick "Start with Windows" and exit from the tray menu, then delete the app's folder and `%LOCALAPPDATA%\Tabhop`, which
holds the settings, the remembered sites and a log without titles or addresses.

## Build it yourself

With the [.NET 10 SDK](https://dotnet.microsoft.com/download), on Linux or WSL:

```sh
./build.sh
```

It runs the tests and puts the app in `dist/Tabhop`. The code has two parts: `src/Core` holds the merging, search and
layout, without any Windows code, and `src/App` is the Windows app.

## Contributing

Bug reports and ideas are welcome in [Issues](../../issues). This is a spare-time project, so answers can take a while,
and I'll mostly add things I'd use myself. You're free to fork it and take it your own way.

## License

[MIT](LICENSE)
