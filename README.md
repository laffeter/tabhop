<div align="center">

<img src="assets/logo/logo.svg" width="104" alt="Tabhop logo: a window with coloured tabs">

# Tabhop

**See every open Chrome tab, File Explorer tab and window on Windows in one pop-up, and jump to it.**

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/preview-dark.png">
  <img src="assets/preview-light.png" width="860" alt="The Tabhop pop-up: one card per Chrome profile, one for File Explorer and one for other apps, each listing its open tabs or windows">
</picture>

<sub>Drawn preview with made-up tabs</sub>

</div>

- All Chrome profiles at once, last used tabs first
- Search by title or by site
- No Chrome extension, no account, nothing else to install

## Install

Download `Tabhop.exe` from [Releases](../../releases), start it and press **Alt+Q**. Works on Windows 10 and 11.

It offers to install itself for your account, without administrator rights. To update, start a newer `Tabhop.exe`. To
remove it, use Installed apps in Windows Settings. The app isn't signed, so Windows may warn about an unknown publisher.

## Usage

| Key | Action |
| --- | --- |
| <kbd>Alt</kbd>+<kbd>Q</kbd> | Open or close |
| Type | Filter |
| Arrows, <kbd>Tab</kbd> | Move between rows, cards |
| <kbd>Enter</kbd> | Go to the tab or window |
| <kbd>Ctrl</kbd>+<kbd>W</kbd> | Close the selected window |

Right-click the tray icon to change the shortcut or start Tabhop with Windows.

## Privacy

Tabhop makes no network requests. It reads tabs through [UI Automation](https://learn.microsoft.com/en-us/windows/win32/winauto/entry-uiauto-win32), the Windows interface
screen readers use.

To search by site, it saves the sites you visit (`github.com`, never the full address), hashed tab titles and when you
last used them, on your computer for 30 days. Incognito windows are never saved. You can turn this off in the tray menu.

## Limitations

- Only Chrome and File Explorer tabs are listed. Other apps, including other browsers, appear as windows.
- Chrome tab groups and windows on other virtual desktops are not shown.
- It can close windows, but not single tabs.
- Last used order and site search only cover tabs you have visited since installing Tabhop.

## Build

Needs the [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0).

```sh
git clone https://github.com/laffeter/tabhop.git
cd tabhop
dotnet test tests
dotnet build src/App -c Release
```

This creates `src/App/bin/Release/net48/Tabhop.exe`.

## License

[MIT](LICENSE). A personal project, shared as is.
